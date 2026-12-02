import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr';
import { useAuthStore } from '@/app/store/authStore';
import { env } from '@/shared/config/env';
import type { ChatMessageResponse } from './chatApi';

/**
 * Live half of the chat (API_CONTRACT.md §5) — a singleton service, one
 * SignalR connection per chat room.
 *
 * - Hub: `/hubs/consultation` (the `/hubs` proxy in vite.config.ts, with
 *   `ws: true`, forwards it to the backend in dev; `VITE_SIGNALR_HUB_URL`
 *   overrides it outright). The token goes as `?access_token=` via
 *   `accessTokenFactory` — never as an Authorization header.
 * - `JoinRoom` takes the **chatRoomId**, never the consultationId
 *   (contract §5.2) — the caller gets it from `GET /consultations/{id}`.
 * - Client invokes: `JoinRoom(chatRoomId)`, `LeaveRoom(chatRoomId)`,
 *   `SendMessage(chatRoomId, content, 'Text', null)`. Attachments are
 *   NEVER sent: the backend rejects any non-null `attachmentUrl`
 *   (contract §5.4 rule 7, BACKEND_FIXES.md #14), so there is no
 *   attachment UI anywhere in the chat.
 * - Server events: `JoinedRoom`, `ReceiveMessage`, `VideoCallStarted`,
 *   `IncomingVideoCall`, `VideoCallEnded`, `PrescriptionIssued`.
 * - A connection can be in at most one room at a time (contract §5.2) —
 *   the service keeps one connection per room id and disposes it
 *   (`LeaveRoom` + `stop()`) when the last listener unsubscribes.
 * - Live messages are deduped by id (the sender receives its own message
 *   back via the broadcast, and a reconnect can replay one) — the seen
 *   set is capped at 1000 so it cannot grow unboundedly.
 * - Reconnect: `withAutomaticReconnect()`; on reconnect the service
 *   re-joins the room. If the server still has the connection in the room
 *   (same connection id survives a transport reconnect), `JoinRoom`
 *   throws "already joining or joined" — that is treated as connected,
 *   not as a failure.
 */

export type ChatConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'failed' | 'disconnected';

export interface PrescriptionIssuedEvent {
  prescriptionId: string;
  prescriptionNumber: string;
  consultationId: string;
  issuedAtUtc: string;
  /** Always true — the prescription closes the chat (contract §5.3). */
  isChatClosed: boolean;
}

export type ChatEvent =
  | { type: 'message'; message: ChatMessageResponse }
  | { type: 'joined'; chatRoomId: string; isReadOnly: boolean }
  | { type: 'connection'; status: ChatConnectionStatus; error?: string }
  | { type: 'videoCallStarted'; payload: unknown }
  | { type: 'incomingVideoCall'; payload: unknown }
  | { type: 'videoCallEnded'; payload: unknown }
  | { type: 'prescriptionIssued'; payload: PrescriptionIssuedEvent };

interface RoomConnection {
  roomId: string;
  connection: HubConnection;
  listeners: Set<(event: ChatEvent) => void>;
  seenMessageIds: Set<string>;
  unsubscribeEvents: () => void;
  start: Promise<void>;
  disposed: boolean;
}

function hubUrl(): string {
  if (env.signalRHubUrl) return env.signalRHubUrl;
  const apiUrl = new URL(env.apiBaseUrl, window.location.origin);
  return `${apiUrl.origin}/hubs/consultation`;
}

function emit(record: RoomConnection, event: ChatEvent) {
  for (const listener of record.listeners) listener(event);
}

class ConsultationChatSignalRService {
  private readonly rooms = new Map<string, RoomConnection>();

  private createRoom(roomId: string): RoomConnection {
    const connection = new HubConnectionBuilder()
      .withUrl(hubUrl(), {
        accessTokenFactory: () => useAuthStore.getState().accessToken ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    const record: RoomConnection = {
      roomId,
      connection,
      listeners: new Set(),
      seenMessageIds: new Set(),
      unsubscribeEvents: () => undefined,
      start: Promise.resolve(),
      disposed: false,
    };

    const onReceiveMessage = (dto: ChatMessageResponse) => {
      if (dto.chatRoomId !== roomId || record.seenMessageIds.has(dto.id)) return;
      record.seenMessageIds.add(dto.id);
      if (record.seenMessageIds.size > 1000) {
        const oldestId = record.seenMessageIds.values().next().value;
        if (oldestId) record.seenMessageIds.delete(oldestId);
      }
      emit(record, { type: 'message', message: dto });
    };

    const onJoinedRoom = (payload: { chatRoomId: string; isReadOnly: boolean }) => {
      if (payload.chatRoomId === roomId) {
        emit(record, { type: 'joined', chatRoomId: payload.chatRoomId, isReadOnly: payload.isReadOnly });
      }
    };
    const onVideoCallStarted = (payload: unknown) => emit(record, { type: 'videoCallStarted', payload });
    const onIncomingVideoCall = (payload: unknown) => emit(record, { type: 'incomingVideoCall', payload });
    const onVideoCallEnded = (payload: unknown) => emit(record, { type: 'videoCallEnded', payload });
    const onPrescriptionIssued = (payload: PrescriptionIssuedEvent) =>
      emit(record, { type: 'prescriptionIssued', payload });

    connection.on('ReceiveMessage', onReceiveMessage);
    connection.on('JoinedRoom', onJoinedRoom);
    connection.on('VideoCallStarted', onVideoCallStarted);
    connection.on('IncomingVideoCall', onIncomingVideoCall);
    connection.on('VideoCallEnded', onVideoCallEnded);
    connection.on('PrescriptionIssued', onPrescriptionIssued);
    record.unsubscribeEvents = () => {
      connection.off('ReceiveMessage', onReceiveMessage);
      connection.off('JoinedRoom', onJoinedRoom);
      connection.off('VideoCallStarted', onVideoCallStarted);
      connection.off('IncomingVideoCall', onIncomingVideoCall);
      connection.off('VideoCallEnded', onVideoCallEnded);
      connection.off('PrescriptionIssued', onPrescriptionIssued);
    };

    connection.onreconnecting((error) => {
      emit(record, {
        type: 'connection',
        status: 'reconnecting',
        error: error?.message,
      });
    });
    connection.onreconnected(async () => {
      if (record.disposed) return;
      try {
        await connection.invoke('JoinRoom', roomId);
        emit(record, { type: 'connection', status: 'connected' });
      } catch (error) {
        // The server keeps the connection in the room across a transport
        // reconnect (same connection id), so a re-join can fail with
        // "already joining or joined" — that means we ARE in the room.
        if (error instanceof Error && error.message.includes('already joining or joined')) {
          emit(record, { type: 'connection', status: 'connected' });
          return;
        }
        emit(record, {
          type: 'connection',
          status: 'failed',
          error: error instanceof Error ? error.message : 'SignalR room rejoin failed.',
        });
      }
    });
    connection.onclose((error) => {
      emit(record, {
        type: 'connection',
        status: record.disposed ? 'disconnected' : 'failed',
        error: error?.message,
      });
    });

    emit(record, { type: 'connection', status: 'connecting' });
    record.start = connection
      .start()
      .then(() => connection.invoke('JoinRoom', roomId))
      .then(() => emit(record, { type: 'connection', status: 'connected' }))
      .catch((error: unknown) => {
        emit(record, {
          type: 'connection',
          status: 'failed',
          error: error instanceof Error ? error.message : 'SignalR connection failed.',
        });
        throw error;
      });

    this.rooms.set(roomId, record);
    return record;
  }

  private getOrCreate(roomId: string): RoomConnection {
    return this.rooms.get(roomId) ?? this.createRoom(roomId);
  }

  /**
   * Subscribe to a room's events. Starts the connection + JoinRoom on
   * first subscribe; LeaveRoom + stop when the last listener unsubscribes
   * (e.g. navigating away from the chat). A start failure is reported
   * through the `connection` event — it does not throw here.
   */
  subscribe(roomId: string, listener: (event: ChatEvent) => void): () => void {
    const record = this.getOrCreate(roomId);
    record.listeners.add(listener);
    void record.start.catch((error: unknown) => {
      console.error('Unable to connect to the consultation SignalR room.', error);
    });

    return () => {
      record.listeners.delete(listener);
      if (record.listeners.size === 0) void this.dispose(record);
    };
  }

  /**
   * Send a text message. Always `'Text'` with a null attachment — the
   * backend rejects anything else (contract §5.4 rules 7–8). Throws the
   * server's HubException message on failure (empty / > 4000 chars /
   * read-only room / rate limit / not joined) — the caller maps it to a
   * friendly message; there is no retry loop (a retry would duplicate
   * the message — the hub has no idempotency key).
   */
  async sendMessage(roomId: string, messageContent: string): Promise<void> {
    const record = this.getOrCreate(roomId);
    try {
      await record.start;
      await record.connection.invoke('SendMessage', roomId, messageContent, 'Text', null);
    } finally {
      if (record.listeners.size === 0) await this.dispose(record);
    }
  }

  private async dispose(record: RoomConnection) {
    if (record.disposed) return;
    record.disposed = true;
    if (this.rooms.get(record.roomId) === record) this.rooms.delete(record.roomId);
    record.unsubscribeEvents();

    try {
      if (record.connection.state === 'Connected') {
        await record.connection.invoke('LeaveRoom', record.roomId);
      }
    } catch (error) {
      console.error('Unable to leave the consultation SignalR room cleanly.', error);
    } finally {
      await record.connection.stop();
    }
  }
}

export const chatSignalR = new ConsultationChatSignalRService();
