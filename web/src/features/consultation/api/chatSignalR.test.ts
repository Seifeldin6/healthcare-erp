import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { ChatMessageResponse } from './chatApi';
import { chatSignalR, type ChatEvent } from './chatSignalR';

/**
 * The real @microsoft/signalr is replaced with a fake connection per
 * build(): spies for start/stop/invoke plus a handler registry the test
 * drives with `emit`. The service singleton keeps one record per room id,
 * so every test uses its own room id to stay isolated.
 */
type FakeConnection = {
  state: string;
  handlers: Record<string, Array<(...args: unknown[]) => void>>;
  on: ReturnType<typeof vi.fn>;
  off: ReturnType<typeof vi.fn>;
  start: ReturnType<typeof vi.fn>;
  stop: ReturnType<typeof vi.fn>;
  invoke: ReturnType<typeof vi.fn>;
  onreconnecting: ReturnType<typeof vi.fn>;
  onreconnected: ReturnType<typeof vi.fn>;
  onclose: ReturnType<typeof vi.fn>;
  emit: (event: string, ...args: unknown[]) => void;
};

const createdConnections = vi.hoisted(() => [] as FakeConnection[]);

vi.mock('@microsoft/signalr', () => {
  const makeConnection = (): FakeConnection => {
    const handlers: Record<string, Array<(...args: unknown[]) => void>> = {};
    const conn: FakeConnection = {
      state: 'Disconnected',
      handlers,
      on: vi.fn((event: string, cb: (...args: unknown[]) => void) => {
        (handlers[event] ??= []).push(cb);
      }),
      off: vi.fn(),
      start: vi.fn(async () => {
        conn.state = 'Connected';
      }),
      stop: vi.fn(async () => {
        conn.state = 'Disconnected';
      }),
      invoke: vi.fn(async () => undefined),
      onreconnecting: vi.fn(),
      onreconnected: vi.fn(),
      onclose: vi.fn(),
      emit: (event: string, ...args: unknown[]) => {
        for (const cb of handlers[event] ?? []) cb(...args);
      },
    };
    createdConnections.push(conn);
    return conn;
  };
  return {
    // A real class: the service does `new HubConnectionBuilder()`, and a
    // vi.fn wrapping an arrow function is not constructable.
    HubConnectionBuilder: class FakeHubConnectionBuilder {
      withUrl = vi.fn().mockReturnThis();
      withAutomaticReconnect = vi.fn().mockReturnThis();
      configureLogging = vi.fn().mockReturnThis();
      build = vi.fn(() => makeConnection());
    },
    LogLevel: { Warning: 3 },
  };
});

function message(overrides: Partial<ChatMessageResponse> = {}): ChatMessageResponse {
  return {
    id: 'm1',
    chatRoomId: 'room-1',
    senderUserId: 'user-1',
    senderRole: 'Patient',
    messageType: 'Text',
    messageContent: 'hello',
    attachmentUrl: null,
    isRead: false,
    sentAtUtc: '2026-11-30T12:00:00Z',
    ...overrides,
  };
}

function flush(): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, 0));
}

function getConn(): FakeConnection {
  const conn = createdConnections[0];
  if (!conn) throw new Error('no fake SignalR connection was created');
  return conn;
}

beforeEach(() => {
  vi.clearAllMocks();
  createdConnections.length = 0;
});

describe('chatSignalR', () => {
  it('subscribe starts the connection and joins the room by chatRoomId', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-1', (e) => events.push(e));
    await flush();

    const conn = getConn();
    expect(conn).toBeDefined();
    expect(conn.start).toHaveBeenCalledTimes(1);
    expect(conn.invoke).toHaveBeenCalledWith('JoinRoom', 'room-1');
    // JoinedRoom from the server reports the room + its read-only state.
    conn.emit('JoinedRoom', { chatRoomId: 'room-1', isReadOnly: false });
    expect(events).toContainEqual({ type: 'joined', chatRoomId: 'room-1', isReadOnly: false });
    unsubscribe();
  });

  it('ReceiveMessage is delivered once per id — duplicates are dropped', async () => {
    const seen: ChatMessageResponse[] = [];
    const unsubscribe = chatSignalR.subscribe('room-2', (e) => {
      if (e.type === 'message') seen.push(e.message);
    });
    await flush();

    const conn = getConn();
    conn.emit('ReceiveMessage', { ...message(), chatRoomId: 'room-2' });
    conn.emit('ReceiveMessage', { ...message(), chatRoomId: 'room-2' });
    conn.emit('ReceiveMessage', { ...message(), id: 'm2', chatRoomId: 'room-2' });
    // A message for another room never leaks in.
    conn.emit('ReceiveMessage', { ...message(), id: 'm3', chatRoomId: 'room-other' });

    expect(seen.map((m) => m.id)).toEqual(['m1', 'm2']);
    unsubscribe();
  });

  it('sendMessage invokes SendMessage with Text + null attachment for plain text', async () => {
    const unsubscribe = chatSignalR.subscribe('room-3', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    await chatSignalR.sendMessage('room-3', 'hello');
    expect(conn.invoke).toHaveBeenCalledWith('SendMessage', 'room-3', 'hello', 'Text', null);
    expect(conn.invoke).toHaveBeenCalledTimes(1);
    unsubscribe();
  });

  it('sendMessage invokes SendMessage with the type + attachmentUrl for a file', async () => {
    const unsubscribe = chatSignalR.subscribe('room-3', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    await chatSignalR.sendMessage('room-3', 'lab.png', 'Image', '/api/consultations/c1/attachments/stored.png');
    expect(conn.invoke).toHaveBeenCalledWith(
      'SendMessage',
      'room-3',
      'lab.png',
      'Image',
      '/api/consultations/c1/attachments/stored.png',
    );
    expect(conn.invoke).toHaveBeenCalledTimes(1);
    unsubscribe();
  });

  it('sendMessage surfaces the server HubException (closed room) without retrying', async () => {
    const unsubscribe = chatSignalR.subscribe('room-4', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();
    // The hub's text for a closed room (ChatService ChatError.HubMessage).
    conn.invoke.mockRejectedValueOnce(new Error('Chat room is closed.'));

    await expect(chatSignalR.sendMessage('room-4', 'hello')).rejects.toThrow('Chat room is closed.');
    // One attempt only — no retry loop (the hub has no idempotency key).
    expect(conn.invoke).toHaveBeenCalledTimes(1);
    unsubscribe();
  });

  it('unsubscribe leaves the room and stops the connection', async () => {
    const unsubscribe = chatSignalR.subscribe('room-5', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    unsubscribe();
    await flush();
    expect(conn.invoke).toHaveBeenCalledWith('LeaveRoom', 'room-5');
    expect(conn.stop).toHaveBeenCalledTimes(1);
  });

  it('on reconnect the room is re-joined', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-6', (e) => events.push(e));
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    const reconnected = conn.onreconnected.mock.calls[0]?.[0] as (() => Promise<void>) | undefined;
    expect(reconnected).toBeDefined();
    await reconnected?.();
    expect(conn.invoke).toHaveBeenCalledWith('JoinRoom', 'room-6');
    expect(events).toContainEqual({ type: 'connection', status: 'connected' });
    unsubscribe();
  });

  it('a re-join the hub refuses is reported as failed (ConsultationHub.JoinRoom never answers "already joined")', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-7', (e) => events.push(e));
    await flush();
    const conn = getConn();
    events.length = 0;
    // JoinRoom's own refusals: FindRoomAsync / AuthorizeAsync HubExceptions.
    conn.invoke.mockRejectedValueOnce(new Error('Access denied.'));

    const reconnected = conn.onreconnected.mock.calls[0]?.[0] as (() => Promise<void>) | undefined;
    await reconnected?.();
    expect(events).toContainEqual({ type: 'connection', status: 'failed', error: 'Access denied.' });
    expect(events.filter((e) => e.type === 'connection' && e.status === 'connected')).toHaveLength(0);
    unsubscribe();
  });

  it('video + prescription server events are forwarded to listeners', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-8', (e) => events.push(e));
    await flush();
    const conn = getConn();

    conn.emit('VideoCallStarted', { videoSessionId: 'vs1' });
    conn.emit('IncomingVideoCall', { videoSessionId: 'vs1' });
    conn.emit('VideoCallEnded', { consultationId: 'c1' });
    conn.emit('PrescriptionIssued', {
      prescriptionId: 'rx1',
      prescriptionNumber: 'RX-1',
      consultationId: 'c1',
      issuedAtUtc: '2026-11-30T12:00:00Z',
      isChatClosed: true,
    });

    expect(events).toContainEqual({ type: 'videoCallStarted', payload: { videoSessionId: 'vs1' } });
    expect(events).toContainEqual({ type: 'incomingVideoCall', payload: { videoSessionId: 'vs1' } });
    expect(events).toContainEqual({ type: 'videoCallEnded', payload: { consultationId: 'c1' } });
    expect(events).toContainEqual({
      type: 'prescriptionIssued',
      payload: {
        prescriptionId: 'rx1',
        prescriptionNumber: 'RX-1',
        consultationId: 'c1',
        issuedAtUtc: '2026-11-30T12:00:00Z',
        isChatClosed: true,
      },
    });
    unsubscribe();
  });

  it('markMessagesRead invokes MarkMessagesRead with the chatRoomId on the subscribed room', async () => {
    const unsubscribe = chatSignalR.subscribe('room-5', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    await chatSignalR.markMessagesRead('room-5');
    expect(conn.invoke).toHaveBeenCalledWith('MarkMessagesRead', 'room-5');
    expect(conn.invoke).toHaveBeenCalledTimes(1);
    unsubscribe();
  });

  it('markMessagesRead on a room that was never subscribed resolves silently and creates no connection', async () => {
    await expect(chatSignalR.markMessagesRead('room-never-subscribed')).resolves.toBeUndefined();
    expect(createdConnections).toHaveLength(0);
  });

  it('markMessagesRead swallows a hub failure (not joined / room gone) instead of throwing', async () => {
    const unsubscribe = chatSignalR.subscribe('room-6', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockRejectedValueOnce(new Error('Chat room not found.'));

    await expect(chatSignalR.markMessagesRead('room-6')).resolves.toBeUndefined();
    unsubscribe();
  });

  it('MarkMessagesDelivered, StartTyping and StopTyping are invoked with the chatRoomId', async () => {
    const unsubscribe = chatSignalR.subscribe('room-9', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    await chatSignalR.markMessagesDelivered('room-9');
    await chatSignalR.startTyping('room-9');
    await chatSignalR.stopTyping('room-9');
    expect(conn.invoke.mock.calls).toEqual([
      ['MarkMessagesDelivered', 'room-9'],
      ['StartTyping', 'room-9'],
      ['StopTyping', 'room-9'],
    ]);
    unsubscribe();
  });

  it('typing on a room that was never subscribed creates no connection, and a hub refusal is swallowed', async () => {
    await expect(chatSignalR.startTyping('room-none')).resolves.toBeUndefined();
    expect(createdConnections).toHaveLength(0);

    const unsubscribe = chatSignalR.subscribe('room-10', () => undefined);
    await flush();
    getConn().invoke.mockRejectedValueOnce(new Error('Access denied.'));
    await expect(chatSignalR.startTyping('room-10')).resolves.toBeUndefined();
    unsubscribe();
  });

  it('receipt, typing and attachment events are forwarded for this room only', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-11', (e) => events.push(e));
    await flush();
    const conn = getConn();

    const read = { chatRoomId: 'room-11', readByUserId: 'u2', markedCount: 3, readAtUtc: '2026-12-01T10:00:00Z', upToMessageId: null };
    const delivered = { chatRoomId: 'room-11', deliveredToUserId: 'u2', markedCount: 1, deliveredAtUtc: '2026-12-01T09:59:00Z', upToMessageId: null };
    const typing = { chatRoomId: 'room-11', userId: 'u2', senderRole: 'Patient', isTyping: true, atUtc: '2026-12-01T10:00:01Z' };
    const attachment = {
      consultationId: 'c1',
      chatRoomId: 'room-11',
      fileId: 'f1',
      status: 'Ready',
      rejectionCode: null,
      processedAtUtc: '2026-12-01T10:00:02Z',
    };
    conn.emit('MessagesRead', read);
    conn.emit('MessagesDelivered', delivered);
    conn.emit('UserTyping', typing);
    conn.emit('AttachmentStatusChanged', attachment);
    conn.emit('UserTyping', { ...typing, chatRoomId: 'room-other' });

    expect(events.filter((e) => e.type !== 'connection')).toEqual([
      { type: 'messagesRead', payload: read },
      { type: 'messagesDelivered', payload: delivered },
      { type: 'userTyping', payload: typing },
      { type: 'attachmentStatusChanged', payload: attachment },
    ]);
    unsubscribe();
  });
});
