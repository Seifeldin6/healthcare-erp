import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { useState } from 'react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import type { ChatMessageResponse } from '../api/chatApi';
import type { PagedResult } from '../api/consultationApi';
import type { ChatEvent } from '../api/chatSignalR';
import { ChatPanel } from './ChatPanel';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

/**
 * Fake SignalR service: `subscribe` records listeners per room, `emit`
 * drives events into the hook from the test. The real service is never
 * touched (it would open a WebSocket in jsdom).
 */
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
    sendMessage: vi.fn(async (_roomId: string, _content: string) => undefined),
    emit: (roomId: string, event: ChatEvent) => {
      for (const l of listeners.get(roomId) ?? []) l(event);
    },
  };
});

vi.mock('../api/chatSignalR', () => ({ chatSignalR: chatSignalRFake }));

const CONSULTATION_ID = 'c1';
const ROOM_ID = 'room-1';
const PATIENT_USER_ID = 'patient-1';
const PHARMACIST_USER_ID = 'pharm-1';

const patientSession: Session = {
  user: { id: PATIENT_USER_ID, role: 'Patient', tenantId: null, patientId: '44444444-4444-4444-4444-444444444444' },
  accessToken: 'token',
  expiresAt: Date.now() + 3600_000,
};

function msg(overrides: Partial<ChatMessageResponse> = {}): ChatMessageResponse {
  return {
    id: 'm1',
    chatRoomId: ROOM_ID,
    senderUserId: PHARMACIST_USER_ID,
    senderRole: 'Pharmacist',
    messageType: 'Text',
    messageContent: 'أهلاً بك',
    attachmentUrl: null,
    isRead: false,
    sentAtUtc: '2026-11-30T12:00:00Z',
    ...overrides,
  };
}

function page(pageNumber: number, items: ChatMessageResponse[], totalPages = 1): PagedResult<ChatMessageResponse> {
  return { items, totalCount: items.length, pageNumber, pageSize: 50, totalPages };
}

function readCalls(): Array<readonly unknown[]> {
  return mockApiFetch.mock.calls.filter(([p]) => p.includes('/messages/read'));
}

function renderPanel(isChatReadOnly = false) {
  return renderWithProviders(
    <ChatPanel consultationId={CONSULTATION_ID} chatRoomId={ROOM_ID} isChatReadOnly={isChatReadOnly} />,
  );
}

function joinRoom() {
  act(() => {
    chatSignalRFake.emit(ROOM_ID, { type: 'joined', chatRoomId: ROOM_ID, isReadOnly: false });
  });
}

beforeEach(() => {
  vi.clearAllMocks();
  chatSignalRFake.listeners.clear();
  chatSignalRFake.sendMessage.mockResolvedValue(undefined);
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(patientSession);
});

describe('ChatPanel — history', () => {
  it('loads the latest page and renders messages with role labels', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 1 })
        : Promise.resolve(
            page(1, [
              msg({ id: 'm1', senderUserId: PHARMACIST_USER_ID, messageContent: 'أهلاً بك' }),
              msg({ id: 'm2', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'عندي صداع' }),
            ]),
          ),
    );
    renderPanel();

    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    expect(screen.getByText('عندي صداع')).toBeTruthy();
    expect(screen.getByText(/الصيدلي/)).toBeTruthy();
    // The patient's own message is labelled "you", never a fabricated name.
    expect(screen.getByText(/أنت/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages', {
      query: { pageNumber: 1, pageSize: 50 },
    });
    // Not joined yet: the composer waits for the live connection.
    expect(screen.getByText('جارٍ الاتصال بالمحادثة…')).toBeTruthy();
  });

  it('with several pages it loads the last page, then older pages on demand', async () => {
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path.includes('/messages/read'))
        return Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 });
      const pageNumber = (options?.query?.pageNumber as number) ?? 1;
      if (pageNumber === 1)
        return Promise.resolve(page(1, [msg({ id: 'm-old', messageContent: 'رسالة قديمة' })], 3));
      if (pageNumber === 2)
        return Promise.resolve(page(2, [msg({ id: 'm-mid', messageContent: 'رسالة في النص' })], 3));
      return Promise.resolve(page(3, [msg({ id: 'm-new', messageContent: 'رسالة جديدة' })], 3));
    });
    renderPanel();

    expect(await screen.findByText('رسالة جديدة')).toBeTruthy();
    expect(screen.queryByText('رسالة قديمة')).toBeNull();
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages', {
      query: { pageNumber: 3, pageSize: 50 },
    });

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'تحميل رسائل أقدم' }));
    expect(await screen.findByText('رسالة في النص')).toBeTruthy();
    expect(screen.getByText('رسالة جديدة')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'تحميل رسائل أقدم' })).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'تحميل رسائل أقدم' }));
    expect(await screen.findByText('رسالة قديمة')).toBeTruthy();
    // Page 1 reached — no more older pages.
    expect(screen.queryByRole('button', { name: 'تحميل رسائل أقدم' })).toBeNull();
  });

  it('empty history shows the empty state', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();

    expect(await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.')).toBeTruthy();
  });

  it('a history error shows retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Server error'));
    renderPanel();

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
    mockApiFetch.mockResolvedValue(page(1, [msg()]));
    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
  });
});

describe('ChatPanel — read marking', () => {
  it('marks read when the history loaded and the room is joined', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 2 })
        : Promise.resolve(page(1, [msg()])),
    );
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    expect(readCalls()).toHaveLength(0);

    joinRoom();
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages/read', {
        method: 'POST',
      }),
    );
  });

  it('a live message is appended once, deduped against history, and marked read', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 1 })
        : Promise.resolve(page(1, [msg({ id: 'm1', messageContent: 'أهلاً بك' })])),
    );
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    joinRoom();
    await waitFor(() => expect(readCalls().length).toBeGreaterThan(0));
    const callsBefore = readCalls().length;

    // Same id as a history message — rendered once, not twice.
    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'message', message: msg({ id: 'm1', messageContent: 'أهلاً بك' }) });
    });
    expect(screen.getAllByText('أهلاً بك')).toHaveLength(1);

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'message',
        message: msg({ id: 'm2', messageContent: 'رد جديد من الصيدلي', sentAtUtc: '2026-11-30T12:01:00Z' }),
      });
    });
    expect(await screen.findByText('رد جديد من الصيدلي')).toBeTruthy();
    await waitFor(() => expect(readCalls().length).toBeGreaterThan(callsBefore));
  });
});

describe('ChatPanel — composer', () => {
  it('sends via SignalR and clears the draft once connected', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    expect(await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.')).toBeTruthy();
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    await waitFor(() => expect(chatSignalRFake.sendMessage).toHaveBeenCalledWith(ROOM_ID, 'شكرًا'));
    expect(box.value).toBe('');
  });

  it('blocks messages over 4000 chars and shows the counter', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    fireEvent.change(box, { target: { value: 'x'.repeat(4001) } });
    // Over the limit the caption below the row is the error, not the counter.
    expect(screen.getByText('الرسالة مش ممكن تتعدى 4000 حرف.')).toBeTruthy();
    expect(screen.queryByText('4001 / 4000 حرف')).toBeNull();
    expect((screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement).disabled).toBe(true);
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();

    fireEvent.change(box, { target: { value: 'x'.repeat(4000) } });
    expect(screen.queryByText('الرسالة مش ممكن تتعدى 4000 حرف.')).toBeNull();
    expect(screen.getByText('4000 / 4000 حرف')).toBeTruthy();
    expect((screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('the char counter lives below the composer row, not inside the field as helper text', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرحبا');
    // The counter text still shows…
    const counter = screen.getByText('5 / 4000 حرف');
    expect(counter).toBeTruthy();
    // …but it is a plain caption below the row, not the field's helper
    // text: MUI renders no helper-text element at all anymore. (The
    // helper text used to stretch the field taller than the input box,
    // which pushed the send button below the input's true center.)
    expect(document.querySelector('.MuiFormHelperText-root')).toBeNull();
    // And the caption sits after the composer row in the DOM.
    const row = box.closest('.MuiStack-root');
    expect(row).not.toBeNull();
    expect(row!.compareDocumentPosition(counter)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });

  it('a rate-limit failure shows a friendly message and restores the draft — no retry loop', async () => {
    const user = userEvent.setup();
    chatSignalRFake.sendMessage.mockRejectedValueOnce(
      new Error('Message rate limit exceeded. Try again later.'),
    );
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    expect(await screen.findByText('بعت رسائل كتير بسرعة — استنى شوية وحاول تاني.')).toBeTruthy();
    expect(box.value).toBe('شكرًا');
    expect(chatSignalRFake.sendMessage).toHaveBeenCalledTimes(1);
  });

  it('read-only rooms disable the composer and show the note', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [msg()])),
    );
    renderPanel(true);

    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    expect(screen.getByText('المحادثة مقفلة بعد إصدار الوصفة — ممكن تقرأ الرسائل بس.')).toBeTruthy();
    expect((screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('a prescription issued live closes the chat immediately', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [msg()])),
    );
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'prescriptionIssued',
        payload: {
          prescriptionId: 'rx1',
          prescriptionNumber: 'RX-1',
          consultationId: CONSULTATION_ID,
          issuedAtUtc: '2026-11-30T12:05:00Z',
          isChatClosed: true,
        },
      });
    });
    expect(await screen.findByText('تم إصدار وصفة — المحادثة اتقفلت.')).toBeTruthy();
    expect((screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement).disabled).toBe(true);
  });
});

describe('ChatPanel — send button (RTL arrow + disabled state)', () => {
  // The screenshot that reported this bug showed a washed-out grey
  // "إرسال" with the arrow pointing right while the draft was empty.
  // The button IS disabled then (empty draft) — that part is correct —
  // but the arrow direction and the dead look were the bugs.
  it('is disabled with an empty draft and enables as soon as there is text', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');
    joinRoom();

    const button = screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرحبا');
    expect(button.disabled).toBe(false);
  });

  it('in Arabic the send arrow points left (RTL), via an inline style the RTL cache cannot flip back', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');

    const button = screen.getByRole('button', { name: 'إرسال' });
    const icon = button.querySelector('svg') as SVGSVGElement | null;
    expect(icon).not.toBeNull();
    expect(icon?.style.transform).toBe('scaleX(-1)');
  });

  it('in English the send arrow is not flipped', async () => {
    useUiStore.getState().setLanguage('en');
    try {
      mockApiFetch.mockImplementation((path: string) =>
        path.includes('/messages/read')
          ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
          : Promise.resolve(page(1, [])),
      );
      renderPanel();
      await screen.findByText('No messages yet — start the conversation.');

      const button = screen.getByRole('button', { name: 'Send' });
      const icon = button.querySelector('svg') as SVGSVGElement | null;
      expect(icon).not.toBeNull();
      expect(icon?.style.transform).toBe('');
    } finally {
      useUiStore.getState().setLanguage('ar');
    }
  });
});

describe('ChatPanel — connection states', () => {
  it('shows reconnecting, then failed with a retry that re-subscribes', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'reconnecting' });
    });
    expect(await screen.findByText('انقطع الاتصال — جارٍ إعادة الاتصال…')).toBeTruthy();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'failed', error: 'boom' });
    });
    expect(await screen.findByText('تعذّر الاتصال بالمحادثة. تأكد من إن الباك اند شغال وحاول مرة أخرى.')).toBeTruthy();

    const subscribesBefore = chatSignalRFake.subscribe.mock.calls.length;
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(chatSignalRFake.subscribe.mock.calls.length).toBeGreaterThan(subscribesBefore);
  });

  it('leaves the room on unmount', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    const { unmount } = renderPanel();
    await screen.findByText('مفيش رسائل لسه — ابدأ المحادثة.');
    expect(chatSignalRFake.subscribe).toHaveBeenCalledWith(ROOM_ID, expect.any(Function));
    expect(chatSignalRFake.listeners.get(ROOM_ID)?.size).toBe(1);

    // The effect cleanup calls the unsubscribe returned by subscribe,
    // which drops the listener — the service then LeaveRooms + stops.
    unmount();
    expect(chatSignalRFake.listeners.get(ROOM_ID)?.size).toBe(0);
  });
});

describe('ChatPanel — video notices', () => {
  // Harness: one ChatPanel instance whose room changes on a button click
  // — exactly what the messages page does when the pharmacist opens
  // another conversation. (RTL `rerender` cannot be used here: this
  // repo's renderWithProviders inlines the providers around the element
  // instead of passing them as `wrapper`, so a bare rerender would drop
  // the QueryClientProvider.)
  function SwitchingPanel() {
    const [room, setRoom] = useState({ consultationId: 'c1', chatRoomId: 'room-1' });
    return (
      <>
        <button onClick={() => setRoom({ consultationId: 'c2', chatRoomId: 'room-2' })}>
          switch room
        </button>
        <ChatPanel consultationId={room.consultationId} chatRoomId={room.chatRoomId} isChatReadOnly={false} />
      </>
    );
  }

  it('a video-ended notice from one room never shows on the next room', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    const user = userEvent.setup();
    renderWithProviders(<SwitchingPanel />);
    joinRoom();

    // A video session ends in room-1: the notice shows.
    act(() => {
      chatSignalRFake.emit('room-1', { type: 'videoCallEnded', payload: {} });
    });
    expect(await screen.findByText('مكالمة الفيديو انتهت.')).toBeTruthy();

    // Switch to a fresh room (same panel instance): the notice must NOT
    // follow — video never started in the new room. The same reset also
    // clears the "started" notice, live messages, and a
    // prescription-closed composer from the previous room.
    await user.click(screen.getByRole('button', { name: 'switch room' }));
    await waitFor(() => expect(screen.queryByText('مكالمة الفيديو انتهت.')).toBeNull());
  });

  it('a video-started notice shows only while its own room is open', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/messages/read')
        ? Promise.resolve({ consultationId: CONSULTATION_ID, markedReadCount: 0 })
        : Promise.resolve(page(1, [])),
    );
    renderPanel();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'videoCallStarted', payload: {} });
    });
    expect(await screen.findByText('مكالمة الفيديو بدأت.')).toBeTruthy();
  });
});
