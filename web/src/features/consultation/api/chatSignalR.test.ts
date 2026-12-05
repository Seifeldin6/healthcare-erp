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

  it('sendMessage invokes SendMessage with Text + null attachment — never a file', async () => {
    const unsubscribe = chatSignalR.subscribe('room-3', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();

    await chatSignalR.sendMessage('room-3', 'hello');
    expect(conn.invoke).toHaveBeenCalledWith('SendMessage', 'room-3', 'hello', 'Text', null);
    expect(conn.invoke).toHaveBeenCalledTimes(1);
    unsubscribe();
  });

  it('sendMessage surfaces the server HubException (rate limit / read-only) without retrying', async () => {
    const unsubscribe = chatSignalR.subscribe('room-4', () => undefined);
    await flush();
    const conn = getConn();
    conn.invoke.mockClear();
    conn.invoke.mockRejectedValueOnce(new Error('Message rate limit exceeded. Try again later.'));

    await expect(chatSignalR.sendMessage('room-4', 'hello')).rejects.toThrow(
      'Message rate limit exceeded. Try again later.',
    );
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

  it('a re-join that fails with "already joining or joined" counts as connected', async () => {
    const events: ChatEvent[] = [];
    const unsubscribe = chatSignalR.subscribe('room-7', (e) => events.push(e));
    await flush();
    const conn = getConn();
    conn.invoke.mockRejectedValueOnce(new Error('The connection is already joining or joined to this room.'));

    const reconnected = conn.onreconnected.mock.calls[0]?.[0] as (() => Promise<void>) | undefined;
    await reconnected?.();
    expect(events).toContainEqual({ type: 'connection', status: 'connected' });
    expect(events.filter((e) => e.type === 'connection' && e.status === 'failed')).toHaveLength(0);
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
});
