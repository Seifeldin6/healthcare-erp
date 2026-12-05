import { act, renderHook } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { ChatEvent } from '../api/chatSignalR';
import { useVideoCallSignal } from './useVideoCallSignal';

const chatSignalRFake = vi.hoisted(() => {
  const listeners = new Map<string, Set<(event: ChatEvent) => void>>();
  return {
    listeners,
    subscribe: vi.fn((roomId: string, listener: (event: ChatEvent) => void) => {
      if (!listeners.has(roomId)) listeners.set(roomId, new Set());
      listeners.get(roomId)!.add(listener);
      return () => {
        listeners.get(roomId)?.delete(listener);
      };
    }),
    sendMessage: vi.fn(async () => undefined),
    emit: (roomId: string, event: ChatEvent) => {
      for (const l of listeners.get(roomId) ?? []) l(event);
    },
  };
});

vi.mock('../api/chatSignalR', () => ({ chatSignalR: chatSignalRFake }));

const ROOM_ID = 'room-1';

const incomingPayload = {
  videoSessionId: 'vs1',
  consultationId: 'c1',
  provider: 'Jitsi',
  serverUrl: 'https://meet.example.com',
  roomName: 'room-1',
  joinUrl: 'https://meet.example.com/room-1',
  status: 'Active',
  startedAtUtc: '2026-11-30T12:00:00Z',
};

beforeEach(() => {
  vi.clearAllMocks();
  chatSignalRFake.listeners.clear();
});

describe('useVideoCallSignal', () => {
  it('counts VideoCallEnded events and nothing else', () => {
    const { result } = renderHook(() => useVideoCallSignal(ROOM_ID));
    expect(result.current.endedCount).toBe(0);

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'videoCallEnded', payload: {} });
    });
    expect(result.current.endedCount).toBe(1);

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'videoCallEnded', payload: {} });
    });
    expect(result.current.endedCount).toBe(2);
  });

  it('ignores an IncomingVideoCall event — the patient joins from Flutter, this console has no incoming state', () => {
    const { result } = renderHook(() => useVideoCallSignal(ROOM_ID));
    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'incomingVideoCall', payload: incomingPayload });
    });
    expect(result.current).toEqual({ endedCount: 0 });
  });

  it('ignores a PrescriptionIssued event (it only ever cleared the old incoming state)', () => {
    const { result } = renderHook(() => useVideoCallSignal(ROOM_ID));
    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'prescriptionIssued',
        payload: {
          prescriptionId: 'rx1',
          prescriptionNumber: 'RX-1',
          consultationId: 'c1',
          issuedAtUtc: '2026-11-30T12:00:00Z',
          isChatClosed: true,
        },
      });
    });
    expect(result.current).toEqual({ endedCount: 0 });
  });

  it('does not subscribe without a room id', () => {
    renderHook(() => useVideoCallSignal(null));
    expect(chatSignalRFake.subscribe).not.toHaveBeenCalled();
  });
});
