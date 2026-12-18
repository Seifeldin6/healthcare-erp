import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr';
import { useAuthStore } from '@/app/store/authStore';
import { env } from '@/shared/config/env';
import type { AttachmentFileStatus, ChatMessageResponse, ChatMessageType } from './chatApi';

/**
 * Live half of the chat (`ConsultationHub.cs`) — a singleton service, one
 * SignalR connection per chat room.
 *
 * - Hub: `/hubs/consultation` (the `/hubs` proxy in vite.config.ts, with
 *   `ws: true`, forwards it to the backend in dev; `VITE_SIGNALR_HUB_URL`
 *   overrides it outright). The token goes as `?access_token=` via
 *   `accessTokenFactory` — never as an Authorization header.
 * - Every hub method takes the **chatRoomId**, never the consultationId —
 *   the caller gets it from `GET /consultations/{id}`.
 * - Client invokes: `JoinRoom(chatRoomId)`, `LeaveRoom(chatRoomId)`,
 *   `SendMessage(chatRoomId, content, messageType, attachmentUrl)`,
 *   `MarkMessagesDelivered(chatRoomId)`, `MarkMessagesRead(chatRoomId)`,
 *   `StartTyping(chatRoomId)`, `StopTyping(chatRoomId)`. Typing needs a
 *   prior `JoinRoom` on the same connection (the hub refuses it
 *   otherwise) and the server drops StartTyping repeats within 800 ms.
 * - Server events: `JoinedRoom`, `ReceiveMessage`, `MessagesDelivered`,
 *   `MessagesRead`, `UserTyping` (others in the room only),
 *   `AttachmentStatusChanged`, `VideoCallStarted`, `IncomingVideoCall`,
 *   `VideoCallEnded`, `PrescriptionIssued`.
 * - REST twins exist for sending, history and receipts (`chatApi.ts`) —
 *   the hook uses them when this connection is down.
 * - The service keeps one connection per room id and disposes it
 *   (`LeaveRoom` + `stop()`) when the last listener unsubscribes.
 * - Live messages are deduped by id (the sender receives its own message
 *   back via the broadcast, and a reconnect can replay one) — the seen
 *   set is capped at 1000 so it cannot grow unboundedly.
 * - Reconnect: `withAutomaticReconnect()`; a reconnect is a NEW server
 *   connection (new connection id, empty `Context.Items`), so the service
 *   calls `JoinRoom` again — without it the hub would refuse typing and
 *   the room broadcasts would not arrive. A refused re-join is a failure.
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

/** `MessagesRead` — the reader marked the other participant's messages read. */
export interface MessagesReadEvent {
  chatRoomId: string;
  readByUserId: string;
  markedCount: number;
  readAtUtc: string;
  /** Null when every unread message was marked. */
  upToMessageId: string | null;
}

/** `MessagesDelivered` — the messages reached the other participant's client. */
export interface MessagesDeliveredEvent {
  chatRoomId: string;
  deliveredToUserId: string;
  markedCount: number;
  deliveredAtUtc: string;
  upToMessageId: string | null;
}

/** `UserTyping` — sent to the OTHER members of the room only. */
export interface UserTypingEvent {
  chatRoomId: string;
  userId: string;
  senderRole: string | null;
  isTyping: boolean;
  atUtc: string;
}

/** `AttachmentStatusChanged` — the media worker finished (or rejected) an attachment. */
export interface AttachmentStatusChangedEvent {
  consultationId: string;
  chatRoomId: string;
  fileId: string;
  status: AttachmentFileStatus | string;
  rejectionCode: string | null;
  processedAtUtc: string;
}

export type ChatEvent =
  | { type: 'message'; message: ChatMessageResponse }
  | { type: 'messagesRead'; payload: MessagesReadEvent }
  | { type: 'messagesDelivered'; payload: MessagesDeliveredEvent }
  | { type: 'userTyping'; payload: UserTypingEvent }
  | { type: 'attachmentStatusChanged'; payload: AttachmentStatusChangedEvent }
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
    const onMessagesRead = (payload: MessagesReadEvent) => {
      if (payload?.chatRoomId === roomId) emit(record, { type: 'messagesRead', payload });
    };
    const onMessagesDelivered = (payload: MessagesDeliveredEvent) => {
      if (payload?.chatRoomId === roomId) emit(record, { type: 'messagesDelivered', payload });
    };
    const onUserTyping = (payload: UserTypingEvent) => {
      if (payload?.chatRoomId === roomId) emit(record, { type: 'userTyping', payload });
    };
    const onAttachmentStatusChanged = (payload: AttachmentStatusChangedEvent) => {
      if (payload?.chatRoomId === roomId) emit(record, { type: 'attachmentStatusChanged', payload });
    };
    const onVideoCallStarted = (payload: unknown) => emit(record, { type: 'videoCallStarted', payload });
    const onIncomingVideoCall = (payload: unknown) => emit(record, { type: 'incomingVideoCall', payload });
    const onVideoCallEnded = (payload: unknown) => emit(record, { type: 'videoCallEnded', payload });
    const onPrescriptionIssued = (payload: PrescriptionIssuedEvent) =>
      emit(record, { type: 'prescriptionIssued', payload });

    connection.on('ReceiveMessage', onReceiveMessage);
    connection.on('JoinedRoom', onJoinedRoom);
    connection.on('MessagesRead', onMessagesRead);
    connection.on('MessagesDelivered', onMessagesDelivered);
    connection.on('UserTyping', onUserTyping);
    connection.on('AttachmentStatusChanged', onAttachmentStatusChanged);
    connection.on('VideoCallStarted', onVideoCallStarted);
    connection.on('IncomingVideoCall', onIncomingVideoCall);
    connection.on('VideoCallEnded', onVideoCallEnded);
    connection.on('PrescriptionIssued', onPrescriptionIssued);
    record.unsubscribeEvents = () => {
      connection.off('ReceiveMessage', onReceiveMessage);
      connection.off('JoinedRoom', onJoinedRoom);
      connection.off('MessagesRead', onMessagesRead);
      connection.off('MessagesDelivered', onMessagesDelivered);
      connection.off('UserTyping', onUserTyping);
      connection.off('AttachmentStatusChanged', onAttachmentStatusChanged);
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
   * Send a message. Text is `'Text'` with a null attachment; an
   * attachment is `'Image'` (jpeg/png/webp) or `'File'` (pdf) with the
   * uploaded `attachmentUrl` and the file name as content (the hub
   * requires content OR an attachment). Throws the server's
   * HubException message on failure ("Chat room is closed." / "Chat is
   * closed for this consultation." / "A message can be at most 4000
   * characters." / "Access denied." / "Attachments must be files uploaded
   * to this consultation.") — the caller maps it to a friendly message.
   * There is no retry loop (a retry would duplicate the message — the hub
   * has no idempotency key); the caller may fall back to the REST send
   * only when the invoke never left the client (connection not live).
   */
  async sendMessage(
    roomId: string,
    messageContent: string,
    messageType: ChatMessageType = 'Text',
    attachmentUrl: string | null = null,
  ): Promise<void> {
    const record = this.getOrCreate(roomId);
    try {
      await record.start;
      await record.connection.invoke('SendMessage', roomId, messageContent, messageType, attachmentUrl);
    } finally {
      if (record.listeners.size === 0) await this.dispose(record);
    }
  }

  /**
   * Mark the other participant's unread messages as read —
   * `MarkMessagesRead(chatRoomId)`. The server broadcasts `MessagesRead`
   * to the room when anything changed (read implies delivered).
   *
   * Silent by design: if the room was never subscribed (no record), the
   * connection failed to start, or the invoke itself fails, this resolves
   * without throwing — receipts must never alarm the user. Unlike
   * sendMessage it never creates a connection and never disposes the
   * record — the subscription owns the lifecycle. The REST twin is
   * `chatApi.markRead` (used by the hook while the hub is down).
   */
  async markMessagesRead(roomId: string): Promise<void> {
    await this.invokeSilently(roomId, 'MarkMessagesRead');
  }

  /** `MarkMessagesDelivered(chatRoomId)` — same silent rules as markMessagesRead. */
  async markMessagesDelivered(roomId: string): Promise<void> {
    await this.invokeSilently(roomId, 'MarkMessagesDelivered');
  }

  /** `StartTyping(chatRoomId)` — only after JoinRoom on this connection; silent. */
  async startTyping(roomId: string): Promise<void> {
    await this.invokeSilently(roomId, 'StartTyping');
  }

  /** `StopTyping(chatRoomId)` — silent. */
  async stopTyping(roomId: string): Promise<void> {
    await this.invokeSilently(roomId, 'StopTyping');
  }

  private async invokeSilently(roomId: string, method: string): Promise<void> {
    const record = this.rooms.get(roomId);
    if (!record || record.disposed) return;
    try {
      await record.start;
      await record.connection.invoke(method, roomId);
    } catch {
      // Silent — receipts and typing are best effort.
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
