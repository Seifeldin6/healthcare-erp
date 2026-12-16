import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { ChatEvent } from '../api/chatSignalR';
import { VideoCallPanel } from './VideoCallPanel';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

vi.mock('@jitsi/react-sdk', () => ({
  JitsiMeeting: () => <div data-testid="jitsi-meeting">jitsi</div>,
}));

const mockApiFetch = vi.mocked(apiFetch);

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

const CONSULTATION_ID = 'c1';
const ROOM_ID = 'room-1';

const videoResponse = {
  videoSessionId: 'vs1',
  consultationId: CONSULTATION_ID,
  provider: 'Jitsi',
  serverUrl: 'https://meet.example.com',
  roomName: 'room-1',
  joinUrl: 'https://meet.example.com/room-1',
  token: 'jwt-token',
  status: 'Active',
  startedAtUtc: '2026-11-30T12:00:00Z',
  tokenExpiresAtUtc: '2099-01-01T00:00:00Z',
  isModerator: true,
};

function renderPanel(props: { status?: string | null; canManage?: boolean; role?: string | null; variant?: 'card' | 'inline' }) {
  return renderWithProviders(
    <VideoCallPanel
      consultationId={CONSULTATION_ID}
      chatRoomId={ROOM_ID}
      status={props.status ?? 'ActiveChat'}
      canManage={props.canManage ?? true}
      role={props.role ?? 'Pharmacist'}
      variant={props.variant ?? 'card'}
    />,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  chatSignalRFake.listeners.clear();
  mockApiFetch.mockImplementation((path: string) => {
    if (path.includes('/start-video') || path.includes('/join-video')) {
      return Promise.resolve(videoResponse);
    }
    if (path.includes('/end-video')) {
      return Promise.resolve({ consultationId: CONSULTATION_ID, status: 'ActiveChat' });
    }
    return Promise.reject(new Error(`unexpected call: ${path}`));
  });
});

describe('VideoCallPanel — pharmacist start', () => {
  it('a pharmacist on ActiveChat sees Start, and starting opens the Jitsi frame from the API response', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
    expect(screen.getByTestId('jitsi-meeting')).toBeTruthy();
    expect(await screen.findByText('بدأت مكالمة الفيديو')).toBeTruthy();
  });

  it('a Consultant on ActiveChat also sees Start — provisioned consultants log in with role Consultant', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'ActiveChat', role: 'Consultant', canManage: true });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
  });

  it('a pharmacist on Confirmed (paid + slot booked) also sees Start — the backend accepts start-video from Confirmed directly', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'Confirmed', role: 'Pharmacist', canManage: true });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
  });

  it('the Start button is hidden without the case.manage permission', () => {
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: false });
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByText('مكالمة الفيديو')).toBeNull();
  });
});

describe('VideoCallPanel — inline variant (chat card header)', () => {
  it('renders the Start button with no card and no title in inline mode', () => {
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true, variant: 'inline' });

    expect(screen.getByRole('button', { name: 'بدء مكالمة فيديو' })).toBeTruthy();
    // No titled card around the button — the chat card header is the frame.
    // (The Jitsi dialog is keepMounted, so its title stays in the DOM —
    // the assertion is about the Card, not the dialog.)
    expect(document.querySelector('.MuiCard-root')).toBeNull();
  });

  it('renders nothing in inline mode without the case.manage permission', () => {
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: false, variant: 'inline' });

    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(document.querySelector('.MuiCard-root')).toBeNull();
  });

  it('starting from inline mode opens the Jitsi frame exactly like the card variant', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true, variant: 'inline' });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
    expect(screen.getByTestId('jitsi-meeting')).toBeTruthy();
  });

  it('inline mode on InVideoCall shows the join button but no "call live" info alert', () => {
    renderPanel({ status: 'InVideoCall', role: 'Pharmacist', canManage: true, variant: 'inline' });

    expect(screen.getByRole('button', { name: 'الانضمام للمكالمة' })).toBeTruthy();
    // The header stays compact: the join button alone says enough.
    expect(screen.queryByText('في مكالمة فيديو جارية — اضغط انضمام للدخول.')).toBeNull();
  });
});

describe('VideoCallPanel — no patient join UI (staff-only console)', () => {
  it('an IncomingVideoCall event shows NO banner — the patient joins from Flutter', async () => {
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true });

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'incomingVideoCall',
        payload: {
          videoSessionId: 'vs1',
          consultationId: CONSULTATION_ID,
          provider: 'Jitsi',
          serverUrl: 'https://meet.example.com',
          roomName: 'room-1',
          joinUrl: 'https://meet.example.com/room-1',
          status: 'Active',
          startedAtUtc: '2026-11-30T12:00:00Z',
        },
      });
    });
    // The pharmacist's panel is unchanged: no incoming banner, no join
    // button for the patient, no video-token call.
    expect(screen.queryByText(/الصيدلي بدأ مكالمة فيديو/)).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('a non-pharmacist role sees no panel on InVideoCall', () => {
    renderPanel({ status: 'InVideoCall', role: 'Doctor', canManage: false });
    expect(screen.queryByText('مكالمة الفيديو')).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
  });

  it('a 409 from video-token shows a friendly error and opens no frame', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('/join-video')) {
        return Promise.reject(new ApiError(409, 'Video session is not active.'));
      }
      return Promise.reject(new Error(`unexpected call: ${path}`));
    });
    renderPanel({ status: 'InVideoCall', role: 'Pharmacist', canManage: true });

    await user.click(screen.getByRole('button', { name: 'الانضمام للمكالمة' }));
    expect(await screen.findByText('تعذّر الانضمام للمكالمة — ممكن تكون انتهت.')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });
});

describe('VideoCallPanel — join / end / remote end', () => {
  it('InVideoCall shows Join and End for the pharmacist; End calls end-video and closes the frame', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'InVideoCall', role: 'Pharmacist', canManage: true });

    expect(screen.getByRole('button', { name: 'الانضمام للمكالمة' })).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إنهاء المكالمة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/end-video', {
        method: 'POST',
      }),
    );
    expect(await screen.findByText('انتهت مكالمة الفيديو')).toBeTruthy();
  });

  it('a VideoCallEnded event closes an open frame', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));
    expect(await screen.findByRole('dialog')).toBeTruthy();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'videoCallEnded', payload: {} });
    });
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('minimizing keeps the call alive and Return reopens the dialog', async () => {
    const user = userEvent.setup();
    renderPanel({ status: 'ActiveChat', role: 'Pharmacist', canManage: true });

    await user.click(screen.getByRole('button', { name: 'بدء مكالمة فيديو' }));
    expect(await screen.findByRole('dialog')).toBeTruthy();

    await user.click(screen.getByLabelText('تصغير المكالمة'));
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(screen.getByRole('button', { name: 'العودة للمكالمة' })).toBeTruthy();
    // No end-video call — minimizing is not ending.
    expect(mockApiFetch.mock.calls.map(([p]) => p)).not.toContain(
      expect.stringContaining('/end-video'),
    );

    await user.click(screen.getByRole('button', { name: 'العودة للمكالمة' }));
    expect(await screen.findByRole('dialog')).toBeTruthy();
  });
});
