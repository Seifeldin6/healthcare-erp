import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { useState } from 'react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import i18n from '@/shared/i18n';
import { chatExtraLocale } from '@/shared/i18n/locales/modules/chatExtra';
import type { ChatHistoryPage, ChatMessageResponse } from '../api/chatApi';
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
    // Receipts and typing go over the hub while it is connected; the REST
    // POST .../messages/read|delivered is the fallback while it is down.
    markMessagesRead: vi.fn(async (_roomId: string) => undefined),
    markMessagesDelivered: vi.fn(async (_roomId: string) => undefined),
    startTyping: vi.fn(async (_roomId: string) => undefined),
    stopTyping: vi.fn(async (_roomId: string) => undefined),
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
const HISTORY_PATH = '/consultations/c1/messages/history';
const EMPTY = 'مفيش رسائل لسه — ابدأ المحادثة.';
const CLOSED = 'المحادثة مقفولة — ممكن تقرأ الرسائل بس.';

const patientSession: Session = {
  user: { id: PATIENT_USER_ID, role: 'Patient', tenantId: null, patientId: '44444444-4444-4444-4444-444444444444' },
  accessToken: 'token',
  refreshToken: null,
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

/** One cursor-history page (`GET .../messages/history`), given oldest → newest; the server sends newest first. */
function hist(items: ChatMessageResponse[], hasMore = false, nextBefore: string | null = null): ChatHistoryPage {
  return { items: [...items].reverse(), hasMore, nextBefore };
}

function markReadCalls(): Array<readonly unknown[]> {
  return chatSignalRFake.markMessagesRead.mock.calls;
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

function hubDown() {
  act(() => {
    chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'failed', error: 'boom' });
  });
}

// The chatExtra module is registered by the app's locale files; register
// it here too so these tests do not depend on that wiring.
beforeAll(() => {
  i18n.addResourceBundle('ar', 'translation', { chatExtra: chatExtraLocale.ar }, true, true);
  i18n.addResourceBundle('en', 'translation', { chatExtra: chatExtraLocale.en }, true, true);
});

beforeEach(() => {
  vi.clearAllMocks();
  chatSignalRFake.listeners.clear();
  chatSignalRFake.sendMessage.mockResolvedValue(undefined);
  chatSignalRFake.markMessagesRead.mockResolvedValue(undefined);
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(patientSession);
});

describe('ChatPanel — history', () => {
  it('loads the newest page and renders messages with role labels', async () => {
    mockApiFetch.mockResolvedValue(
      hist([
        msg({ id: 'm1', senderUserId: PHARMACIST_USER_ID, messageContent: 'أهلاً بك' }),
        msg({ id: 'm2', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'عندي صداع', sentAtUtc: '2026-11-30T12:01:00Z' }),
      ]),
    );
    renderPanel();

    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    expect(screen.getByText('عندي صداع')).toBeTruthy();
    expect(screen.getByText(/الاستشاري\/صيدلي/)).toBeTruthy();
    // The patient's own message is labelled "you", never a fabricated name.
    expect(screen.getByText(/أنت/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(HISTORY_PATH, { query: { limit: 50 } });
    // Not joined yet: the live connection is still being set up.
    expect(screen.getByText('جارٍ الاتصال بالمحادثة…')).toBeTruthy();
  });

  it('loads the newest page, then older pages on demand through the history cursor', async () => {
    mockApiFetch.mockImplementation((_path: string, options?: { query?: Record<string, unknown> }) => {
      const before = options?.query?.before;
      if (before === 'm-new')
        return Promise.resolve(
          hist([msg({ id: 'm-mid', messageContent: 'رسالة في النص', sentAtUtc: '2026-11-30T11:00:00Z' })], true, 'm-mid'),
        );
      if (before === 'm-mid')
        return Promise.resolve(hist([msg({ id: 'm-old', messageContent: 'رسالة قديمة', sentAtUtc: '2026-11-30T10:00:00Z' })]));
      return Promise.resolve(
        hist([msg({ id: 'm-new', messageContent: 'رسالة جديدة', sentAtUtc: '2026-11-30T12:00:00Z' })], true, 'm-new'),
      );
    });
    renderPanel();

    expect(await screen.findByText('رسالة جديدة')).toBeTruthy();
    expect(screen.queryByText('رسالة قديمة')).toBeNull();
    expect(mockApiFetch).toHaveBeenCalledWith(HISTORY_PATH, { query: { limit: 50 } });

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'تحميل رسائل أقدم' }));
    expect(await screen.findByText('رسالة في النص')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(HISTORY_PATH, { query: { before: 'm-new', limit: 50 } });
    expect(screen.getByText('رسالة جديدة')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'تحميل رسائل أقدم' })).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'تحميل رسائل أقدم' }));
    expect(await screen.findByText('رسالة قديمة')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(HISTORY_PATH, { query: { before: 'm-mid', limit: 50 } });
    // The server said hasMore=false — no more older pages.
    expect(screen.queryByRole('button', { name: 'تحميل رسائل أقدم' })).toBeNull();
    // Oldest first on screen.
    const texts = screen.getAllByText(/^رسالة /).map((el) => el.textContent);
    expect(texts).toEqual(['رسالة قديمة', 'رسالة في النص', 'رسالة جديدة']);
  });

  it('a failed older page shows an error and keeps what is loaded', async () => {
    mockApiFetch.mockImplementation((_path: string, options?: { query?: Record<string, unknown> }) =>
      options?.query?.before
        ? Promise.reject(new ApiError(500, 'Server error'))
        : Promise.resolve(hist([msg({ id: 'm-new', messageContent: 'رسالة جديدة' })], true, 'm-new')),
    );
    renderPanel();
    expect(await screen.findByText('رسالة جديدة')).toBeTruthy();

    await userEvent.setup().click(screen.getByRole('button', { name: 'تحميل رسائل أقدم' }));
    expect(await screen.findByText('تعذّر تحميل الرسائل الأقدم.')).toBeTruthy();
    expect(screen.getByText('رسالة جديدة')).toBeTruthy();
  });

  it('empty history shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();

    expect(await screen.findByText(EMPTY)).toBeTruthy();
  });

  it('a history error shows retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Server error'));
    renderPanel();

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
    mockApiFetch.mockResolvedValue(hist([msg()]));
    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
  });
});

describe('ChatPanel — read marking', () => {
  it('marks read via SignalR when the history loaded and the room is joined', async () => {
    mockApiFetch.mockResolvedValue(hist([msg()]));
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    expect(markReadCalls()).toHaveLength(0);

    joinRoom();
    await waitFor(() =>
      expect(chatSignalRFake.markMessagesRead).toHaveBeenCalledWith(ROOM_ID),
    );
  });

  it('a live message is appended once, deduped against history, and marked read', async () => {
    mockApiFetch.mockResolvedValue(hist([msg({ id: 'm1', messageContent: 'أهلاً بك' })]));
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    joinRoom();
    await waitFor(() => expect(markReadCalls().length).toBeGreaterThan(0));
    const callsBefore = markReadCalls().length;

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
    await waitFor(() => expect(markReadCalls().length).toBeGreaterThan(callsBefore));
  });

  it('while the page is hidden the other side\'s messages are marked delivered, then read once visible', async () => {
    let state: DocumentVisibilityState = 'hidden';
    Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => state });
    try {
      mockApiFetch.mockResolvedValue(hist([msg()]));
      renderPanel();
      expect(await screen.findByText('أهلاً بك')).toBeTruthy();
      joinRoom();

      await waitFor(() => expect(chatSignalRFake.markMessagesDelivered).toHaveBeenCalledWith(ROOM_ID));
      expect(chatSignalRFake.markMessagesRead).not.toHaveBeenCalled();

      state = 'visible';
      act(() => {
        document.dispatchEvent(new Event('visibilitychange'));
      });
      await waitFor(() => expect(chatSignalRFake.markMessagesRead).toHaveBeenCalledWith(ROOM_ID));
    } finally {
      // Drop the instance override so the prototype getter applies again.
      delete (document as unknown as Record<string, unknown>).visibilityState;
    }
  });

  it('with the hub down, read marking falls back to REST, up to the newest message shown', async () => {
    mockApiFetch.mockResolvedValue(hist([msg()]));
    renderPanel();
    expect(await screen.findByText('أهلاً بك')).toBeTruthy();

    hubDown();
    // upToMessageId: replies the server holds but this client has not
    // polled yet must not be marked read.
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages/read', {
        method: 'POST',
        body: { upToMessageId: 'm1' },
      }),
    );
    expect(chatSignalRFake.markMessagesRead).not.toHaveBeenCalled();
  });
});

describe('ChatPanel — receipts', () => {
  const MINE_SENT = msg({ id: 'mine-1', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'رسالتي', status: 'Sent' });

  it('own messages show the receipt tick, updated live by MessagesDelivered then MessagesRead', async () => {
    mockApiFetch.mockResolvedValue(hist([MINE_SENT]));
    renderPanel();
    expect(await screen.findByText('رسالتي')).toBeTruthy();
    expect(screen.getByRole('img', { name: 'تم الإرسال' })).toBeTruthy();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'messagesDelivered',
        payload: { chatRoomId: ROOM_ID, deliveredToUserId: PHARMACIST_USER_ID, markedCount: 1, deliveredAtUtc: '2026-11-30T12:00:05Z', upToMessageId: null },
      });
    });
    expect(await screen.findByRole('img', { name: 'تم التوصيل' })).toBeTruthy();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'messagesRead',
        payload: { chatRoomId: ROOM_ID, readByUserId: PHARMACIST_USER_ID, markedCount: 1, readAtUtc: '2026-11-30T12:00:09Z', upToMessageId: null },
      });
    });
    expect(await screen.findByRole('img', { name: 'تمت القراءة' })).toBeTruthy();
  });

  it('a read receipt by the caller never marks the caller\'s own messages read', async () => {
    mockApiFetch.mockResolvedValue(hist([MINE_SENT]));
    renderPanel();
    expect(await screen.findByText('رسالتي')).toBeTruthy();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'messagesRead',
        payload: { chatRoomId: ROOM_ID, readByUserId: PATIENT_USER_ID, markedCount: 1, readAtUtc: '2026-11-30T12:00:09Z', upToMessageId: null },
      });
    });
    expect(screen.getByRole('img', { name: 'تم الإرسال' })).toBeTruthy();
  });

  it('a receipt with upToMessageId covers only messages up to that one', async () => {
    mockApiFetch.mockResolvedValue(
      hist([
        msg({ id: 'mine-1', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'الأولى', sentAtUtc: '2026-11-30T12:00:00Z' }),
        msg({ id: 'mine-2', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'التانية', sentAtUtc: '2026-11-30T12:01:00Z' }),
      ]),
    );
    renderPanel();
    expect(await screen.findByText('التانية')).toBeTruthy();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'messagesRead',
        payload: { chatRoomId: ROOM_ID, readByUserId: PHARMACIST_USER_ID, markedCount: 1, readAtUtc: '2026-11-30T12:05:00Z', upToMessageId: 'mine-1' },
      });
    });
    await waitFor(() => expect(screen.getAllByRole('img', { name: 'تمت القراءة' })).toHaveLength(1));
    expect(screen.getAllByRole('img', { name: 'تم الإرسال' })).toHaveLength(1);
  });
});

describe('ChatPanel — typing', () => {
  it('shows the other participant typing, and hides it on StopTyping', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'userTyping',
        payload: { chatRoomId: ROOM_ID, userId: PHARMACIST_USER_ID, senderRole: 'Pharmacist', isTyping: true, atUtc: '2026-11-30T12:00:00Z' },
      });
    });
    expect(await screen.findByText('الاستشاري بيكتب…')).toBeTruthy();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'userTyping',
        payload: { chatRoomId: ROOM_ID, userId: PHARMACIST_USER_ID, senderRole: 'Pharmacist', isTyping: false, atUtc: '2026-11-30T12:00:02Z' },
      });
    });
    await waitFor(() => expect(screen.queryByText('الاستشاري بيكتب…')).toBeNull());
  });

  it('typing sends one throttled StartTyping, and sending ends it with StopTyping', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرحبا');
    expect(chatSignalRFake.startTyping).toHaveBeenCalledTimes(1);
    expect(chatSignalRFake.startTyping).toHaveBeenCalledWith(ROOM_ID);

    await user.click(screen.getByRole('button', { name: 'إرسال' }));
    await waitFor(() => expect(chatSignalRFake.stopTyping).toHaveBeenCalledWith(ROOM_ID));
  });

  it('no typing is sent before the room is joined', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);

    await user.type(screen.getByLabelText(/اكتب رسالتك/), 'مرحبا');
    expect(chatSignalRFake.startTyping).not.toHaveBeenCalled();
  });
});

describe('ChatPanel — composer', () => {
  it('sends via SignalR and clears the draft once connected', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    expect(await screen.findByText(EMPTY)).toBeTruthy();
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    await waitFor(() => expect(chatSignalRFake.sendMessage).toHaveBeenCalledWith(ROOM_ID, 'شكرًا'));
    expect(box.value).toBe('');
  });

  it('blocks messages over 4000 chars and shows the counter', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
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
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرحبا');
    // The counter text still shows…
    const counter = screen.getByText('5 / 4000 حرف');
    expect(counter).toBeTruthy();
    // …but it is a plain caption below the row, not the field's helper
    // text: MUI renders no helper-text element at all.
    expect(document.querySelector('.MuiFormHelperText-root')).toBeNull();
    // And the caption sits after the composer row in the DOM.
    const row = box.closest('.MuiStack-root');
    expect(row).not.toBeNull();
    expect(row!.compareDocumentPosition(counter)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
  });

  it('a hub refusal shows the failure message and restores the draft — no retry loop', async () => {
    const user = userEvent.setup();
    chatSignalRFake.sendMessage.mockRejectedValueOnce(new Error('Access denied.'));
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    expect(await screen.findByText('تعذّر إرسال الرسالة. حاول مرة أخرى.')).toBeTruthy();
    expect(box.value).toBe('شكرًا');
    expect(chatSignalRFake.sendMessage).toHaveBeenCalledTimes(1);
    // The refusal came from the server — never re-sent over REST (it could duplicate).
    expect(mockApiFetch).not.toHaveBeenCalledWith('/consultations/c1/messages', expect.objectContaining({ method: 'POST' }));
  });

  it('a "chat closed" refusal from the hub locks the composer', async () => {
    const user = userEvent.setup();
    chatSignalRFake.sendMessage.mockRejectedValueOnce(new Error('Chat is closed for this consultation.'));
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    // Said once (the read-only note), not again as a send error.
    expect(await screen.findAllByText(CLOSED)).toHaveLength(1);
    expect(box.disabled).toBe(true);
  });

  it('with the hub down, a message is sent over REST and shown at once', async () => {
    const user = userEvent.setup();
    const sent = msg({ id: 'm-rest', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'عبر REST', sentAtUtc: '2026-11-30T12:10:00Z' });
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) =>
      path === '/consultations/c1/messages' && options?.method === 'POST' ? Promise.resolve(sent) : Promise.resolve(hist([])),
    );
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();
    expect(await screen.findByText(/الاتصال المباشر مقطوع/)).toBeTruthy();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'عبر REST');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
        method: 'POST',
        body: { messageContent: 'عبر REST', attachmentFileId: null, messageType: 'Text', id: expect.any(String) },
        idempotencyKey: expect.any(String),
      }),
    );
    // The client message id doubles as the Idempotency-Key.
    const [, sendOptions] = mockApiFetch.mock.calls.find(([p, o]) => p === '/consultations/c1/messages' && o?.method === 'POST')!;
    const sendBody = sendOptions?.body as { id: string };
    expect(sendOptions?.idempotencyKey).toBe(sendBody.id);
    expect(await screen.findByText('عبر REST')).toBeTruthy();
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();
    expect(box.value).toBe('');
  });

  it('a REST send that failed is re-sent with the same client id, so it can never be stored twice', async () => {
    const user = userEvent.setup();
    let attempts = 0;
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/consultations/c1/messages' && options?.method === 'POST') {
        attempts += 1;
        return attempts === 1
          ? Promise.reject(new ApiError(0, 'Network error'))
          : Promise.resolve(msg({ id: 'm-rest', senderUserId: PATIENT_USER_ID, senderRole: 'Patient', messageContent: 'مرة واحدة' }));
      }
      return Promise.resolve(hist([]));
    });
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرة واحدة');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));
    expect(await screen.findByText('تعذّر إرسال الرسالة. حاول مرة أخرى.')).toBeTruthy();
    expect(box.value).toBe('مرة واحدة');

    await user.click(screen.getByRole('button', { name: 'إرسال' }));
    await waitFor(() => expect(box.value).toBe(''));
    expect(screen.getByText('مرة واحدة')).toBeTruthy();
    const ids = mockApiFetch.mock.calls
      .filter(([p, o]) => p === '/consultations/c1/messages' && o?.method === 'POST')
      .map(([, o]) => (o as { body: { id: string } }).body.id);
    expect(ids).toHaveLength(2);
    expect(ids[1]).toBe(ids[0]);
  });

  it('a REST re-send answered DUPLICATE_RESOURCE counts as sent and fetches the stored message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) =>
      path === '/consultations/c1/messages' && options?.method === 'POST'
        ? Promise.reject(new ApiError(409, 'A message with this id already exists.', { code: 'DUPLICATE_RESOURCE' }))
        : Promise.resolve(hist([])),
    );
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();
    const historyCalls = () => mockApiFetch.mock.calls.filter(([p]) => p === HISTORY_PATH).length;
    const before = historyCalls();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));
    await waitFor(() => expect(historyCalls()).toBeGreaterThan(before));
    expect(box.value).toBe('');
    expect(screen.queryByText('تعذّر إرسال الرسالة. حاول مرة أخرى.')).toBeNull();
  });

  it('a connection drop during a hub send is a failed send, not a closed chat', async () => {
    const user = userEvent.setup();
    // The SignalR client's own text — it contains "closed" but the chat is not.
    chatSignalRFake.sendMessage.mockRejectedValueOnce(
      new Error('Invocation canceled due to the underlying connection being closed.'),
    );
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));

    expect(await screen.findByText('تعذّر إرسال الرسالة. حاول مرة أخرى.')).toBeTruthy();
    expect(screen.queryByText(CLOSED)).toBeNull();
    expect(box.disabled).toBe(false);
    expect(box.value).toBe('شكرًا');
    // It may have reached the server — never re-sent over REST.
    expect(mockApiFetch).not.toHaveBeenCalledWith('/consultations/c1/messages', expect.objectContaining({ method: 'POST' }));
  });

  it('a REST send refused with CHAT_CLOSED locks the composer', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) =>
      path === '/consultations/c1/messages' && options?.method === 'POST'
        ? Promise.reject(new ApiError(409, 'Chat is open only while the consultation is in progress.', { code: 'CHAT_CLOSED' }))
        : Promise.resolve(hist([])),
    );
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'شكرًا');
    await user.click(screen.getByRole('button', { name: 'إرسال' }));
    await waitFor(() => expect(box.disabled).toBe(true));
  });

  it('a role the chat endpoints refuse gets a disabled composer', async () => {
    useAuthStore.getState().setSession({
      ...patientSession,
      user: { id: 'admin-1', role: 'SuperAdmin', tenantId: null, patientId: null },
    });
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    expect((screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'إرفاق ملف' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('read-only rooms disable the composer and show the note', async () => {
    mockApiFetch.mockResolvedValue(hist([msg()]));
    renderPanel(true);

    expect(await screen.findByText('أهلاً بك')).toBeTruthy();
    // The room also closes on completion or cancellation, so the note does not claim a prescription.
    expect(screen.getByText(CLOSED)).toBeTruthy();
    expect((screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('a prescription issued live closes the chat immediately', async () => {
    mockApiFetch.mockResolvedValue(hist([msg()]));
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
  it('is disabled with an empty draft and enables as soon as there is text', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const button = screen.getByRole('button', { name: 'إرسال' }) as HTMLButtonElement;
    expect(button.disabled).toBe(true);

    const box = screen.getByLabelText(/اكتب رسالتك/) as HTMLTextAreaElement;
    await user.type(box, 'مرحبا');
    expect(button.disabled).toBe(false);
  });

  it('in Arabic the send arrow points left (RTL), via an inline style the RTL cache cannot flip back', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);

    const button = screen.getByRole('button', { name: 'إرسال' });
    const icon = button.querySelector('svg') as SVGSVGElement | null;
    expect(icon).not.toBeNull();
    expect(icon?.style.transform).toBe('scaleX(-1)');
  });

  it('in English the send arrow is not flipped', async () => {
    useUiStore.getState().setLanguage('en');
    try {
      mockApiFetch.mockResolvedValue(hist([]));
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
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'reconnecting' });
    });
    expect(await screen.findByText('انقطع الاتصال — جارٍ إعادة الاتصال…')).toBeTruthy();

    hubDown();
    expect(await screen.findByText('تعذّر الاتصال بالمحادثة. تأكد من إن الباك اند شغال وحاول مرة أخرى.')).toBeTruthy();

    const subscribesBefore = chatSignalRFake.subscribe.mock.calls.length;
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(chatSignalRFake.subscribe.mock.calls.length).toBeGreaterThan(subscribesBefore);
  });

  it('after a reconnect the newest history page is fetched again to catch up', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();
    const historyCalls = () => mockApiFetch.mock.calls.filter(([p]) => p === HISTORY_PATH).length;
    const before = historyCalls();

    mockApiFetch.mockResolvedValue(hist([msg({ id: 'm-missed', messageContent: 'رسالة فاتتني' })]));
    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'reconnecting' });
    });
    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'connection', status: 'connected' });
    });
    await waitFor(() => expect(historyCalls()).toBeGreaterThan(before));
    expect(await screen.findByText('رسالة فاتتني')).toBeTruthy();
  });

  it('a manual retry after a failure also catches up once the room is joined again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();
    const historyCalls = () => mockApiFetch.mock.calls.filter(([p]) => p === HISTORY_PATH).length;

    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    const before = historyCalls();
    mockApiFetch.mockResolvedValue(hist([msg({ id: 'm-missed', messageContent: 'رسالة فاتتني' })]));
    joinRoom();
    await waitFor(() => expect(historyCalls()).toBeGreaterThan(before));
    expect(await screen.findByText('رسالة فاتتني')).toBeTruthy();
  });

  it('leaves the room on unmount', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    const { unmount } = renderPanel();
    await screen.findByText(EMPTY);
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
  // another conversation.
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
    mockApiFetch.mockResolvedValue(hist([]));
    const user = userEvent.setup();
    renderWithProviders(<SwitchingPanel />);
    joinRoom();

    act(() => {
      chatSignalRFake.emit('room-1', { type: 'videoCallEnded', payload: {} });
    });
    expect(await screen.findByText('مكالمة الفيديو انتهت.')).toBeTruthy();

    // Switch to a fresh room (same panel instance): the notice must NOT
    // follow — video never started in the new room.
    await user.click(screen.getByRole('button', { name: 'switch room' }));
    await waitFor(() => expect(screen.queryByText('مكالمة الفيديو انتهت.')).toBeNull());
  });

  it('a video-started notice shows only while its own room is open', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    joinRoom();

    act(() => {
      chatSignalRFake.emit(ROOM_ID, { type: 'videoCallStarted', payload: {} });
    });
    expect(await screen.findByText('مكالمة الفيديو بدأت.')).toBeTruthy();
  });
});

describe('ChatPanel — attachments', () => {
  const BLOB_URL = 'blob:http://localhost/fake-preview';
  const REF = '/api/v1/consultations/c1/attachments/f1';
  const SIGNED = 'https://storage.test/f1?sig=x';
  let createObjectURLSpy: ReturnType<typeof vi.fn>;
  let revokeObjectURLSpy: ReturnType<typeof vi.fn>;
  let fetchSpy: ReturnType<typeof vi.fn>;
  let originalCreateObjectURL: typeof URL.createObjectURL | undefined;
  let originalRevokeObjectURL: typeof URL.revokeObjectURL | undefined;

  // jsdom has no working URL.createObjectURL — the component renders
  // previews from object URLs, so stub both sides here. `fetch` serves the
  // signed download link and the signed upload PUT (no Authorization header).
  beforeEach(() => {
    originalCreateObjectURL = URL.createObjectURL;
    originalRevokeObjectURL = URL.revokeObjectURL;
    createObjectURLSpy = vi.fn(() => BLOB_URL);
    revokeObjectURLSpy = vi.fn();
    Object.defineProperty(URL, 'createObjectURL', { value: createObjectURLSpy, configurable: true });
    Object.defineProperty(URL, 'revokeObjectURL', { value: revokeObjectURLSpy, configurable: true });
    fetchSpy = vi.fn(async () => new Response(new Blob(['bytes']), { status: 200 }));
    vi.stubGlobal('fetch', fetchSpy);
  });

  afterEach(() => {
    Object.defineProperty(URL, 'createObjectURL', { value: originalCreateObjectURL, configurable: true });
    Object.defineProperty(URL, 'revokeObjectURL', { value: originalRevokeObjectURL, configurable: true });
    vi.unstubAllGlobals();
  });

  function attachmentMessage(type: 'Image' | 'File', fileName: string, status = 'Ready'): ChatMessageResponse {
    return msg({
      id: 'm1',
      messageType: type,
      messageContent: fileName,
      attachmentUrl: REF,
      attachmentFileId: 'f1',
      attachment: {
        fileId: 'f1',
        kind: type === 'Image' ? 'Image' : 'Pdf',
        fileName,
        contentType: type === 'Image' ? 'image/png' : 'application/pdf',
        sizeBytes: 5,
        status,
        rejectionCode: null,
        durationSeconds: null,
        hasThumbnail: false,
        hasPreview: false,
      },
    });
  }

  const readyInfo = () =>
    Promise.resolve({
      attachmentUrl: REF,
      file: { status: 'Ready' },
      links: { url: SIGNED, thumbnailUrl: null, previewUrl: null, expiresAtUtc: '2026-11-30T12:05:00Z' },
    });

  /** History with one attachment; GET .../attachments/f1 answers with `info`. */
  function mockAttachment(message: ChatMessageResponse, info: () => Promise<unknown> = readyInfo) {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/c1/attachments/f1' ? info() : Promise.resolve(hist([message])),
    );
  }

  function attachmentStatus(status: string, rejectionCode: string | null = null) {
    act(() => {
      chatSignalRFake.emit(ROOM_ID, {
        type: 'attachmentStatusChanged',
        payload: { consultationId: CONSULTATION_ID, chatRoomId: ROOM_ID, fileId: 'f1', status, rejectionCode, processedAtUtc: '2026-11-30T12:00:30Z' },
      });
    });
  }

  it('renders an image attachment as a preview with its file name', async () => {
    mockAttachment(attachmentMessage('Image', 'lab.png'));
    const { unmount } = renderPanel();

    const img = await screen.findByAltText('صورة مرفقة');
    // The preview comes from the signed link, rendered as an object URL —
    // never the raw backend path (a plain <img> would 401 there).
    expect(img.getAttribute('src')).toBe(BLOB_URL);
    expect(screen.getByText('lab.png')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/f1');
    expect(fetchSpy).toHaveBeenCalledWith(SIGNED);
    expect(createObjectURLSpy).toHaveBeenCalledWith(expect.any(Blob));

    unmount();
    expect(revokeObjectURLSpy).toHaveBeenCalledWith(BLOB_URL);
  });

  it('renders a PDF attachment as a download link', async () => {
    mockAttachment(attachmentMessage('File', 'report.pdf'));
    renderPanel();

    const link = await screen.findByRole('link', { name: /report\.pdf/ });
    expect(link.getAttribute('href')).toBe(BLOB_URL);
    expect(link.getAttribute('download')).toBe('report.pdf');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/f1');
  });

  it('a file still being checked fetches nothing until AttachmentStatusChanged says Ready', async () => {
    mockAttachment(attachmentMessage('Image', 'lab.png', 'Processing'));
    renderPanel();

    expect(await screen.findByText('جارٍ فحص الملف…')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith('/consultations/c1/attachments/f1');
    joinRoom();

    attachmentStatus('Ready');
    expect(await screen.findByAltText('صورة مرفقة')).toBeTruthy();
    expect(screen.queryByText('جارٍ فحص الملف…')).toBeNull();
  });

  it('a file rejected by the scan says so instead of loading', async () => {
    mockAttachment(attachmentMessage('Image', 'lab.png', 'Processing'));
    renderPanel();
    expect(await screen.findByText('جارٍ فحص الملف…')).toBeTruthy();
    joinRoom();

    attachmentStatus('Rejected', 'MALWARE_DETECTED');
    expect(await screen.findByText('الملف اترفض في فحص الأمان ومش ممكن يتفتح.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith('/consultations/c1/attachments/f1');
  });

  it('shows a friendly error when the attachment cannot be loaded', async () => {
    mockAttachment(attachmentMessage('Image', 'lab.png'), () => Promise.reject(new ApiError(401, 'Unauthorized')));
    renderPanel();

    expect(await screen.findByText('تعذّر تحميل المرفق.')).toBeTruthy();
    expect(screen.getByText('lab.png')).toBeTruthy();
    expect(screen.queryByAltText('صورة مرفقة')).toBeNull();
  });

  const ticket = {
    attachmentUrl: REF,
    upload: {
      fileId: 'f1',
      uploadUrl: 'https://storage.test/upload/f1?sig=y',
      uploadMethod: 'PUT',
      uploadHeaders: null,
      uploadExpiresAtUtc: '2026-11-30T12:05:00Z',
      maxSizeBytes: 10 * 1024 * 1024,
      file: {},
    },
  };

  type Handler = (path: string, options?: { method?: string }) => Promise<unknown> | undefined;

  function mockUpload(extra?: Handler) {
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      const handled = extra?.(path, options);
      if (handled) return handled;
      if (path === '/consultations/c1/attachments/uploads') return Promise.resolve(ticket);
      if (path === '/consultations/c1/attachments/f1/confirm')
        return Promise.resolve({ attachmentUrl: REF, file: { status: 'Queued' }, links: null });
      return Promise.resolve(hist([]));
    });
  }

  function pickFile(file: File) {
    const input = screen.getByLabelText('إرفاق صورة أو ملف PDF') as HTMLInputElement;
    fireEvent.change(input, { target: { files: [file] } });
  }

  it('uploads a valid image through the ticket flow and sends it as an Image hub message', async () => {
    mockUpload();
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    const file = new File(['bytes'], 'lab.png', { type: 'image/png' });
    pickFile(file);

    await waitFor(() => {
      expect(chatSignalRFake.sendMessage).toHaveBeenCalledWith(ROOM_ID, 'lab.png', 'Image', REF);
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/uploads', {
      method: 'POST',
      body: { fileName: 'lab.png', contentType: 'image/png', sizeBytes: file.size },
    });
    expect(fetchSpy).toHaveBeenCalledWith(
      'https://storage.test/upload/f1?sig=y',
      expect.objectContaining({ method: 'PUT', body: file }),
    );
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/f1/confirm', { method: 'POST' });
  });

  it('with the hub down, the uploaded file is sent over REST by its file id', async () => {
    mockUpload((path, options) =>
      path === '/consultations/c1/messages' && options?.method === 'POST'
        ? Promise.resolve(attachmentMessage('Image', 'lab.png', 'Queued'))
        : undefined,
    );
    renderPanel();
    await screen.findByText(EMPTY);
    hubDown();

    pickFile(new File(['bytes'], 'lab.png', { type: 'image/png' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/messages', {
        method: 'POST',
        body: { messageContent: 'lab.png', attachmentFileId: 'f1', messageType: null },
      }),
    );
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();
    // The sent message shows at once, still being checked.
    expect(await screen.findByText('جارٍ فحص الملف…')).toBeTruthy();
  });

  it('an upload refused with UPLOAD_RATE_LIMITED shows the upload rate-limit message', async () => {
    mockUpload((path) =>
      path === '/consultations/c1/attachments/uploads'
        ? Promise.reject(new ApiError(429, 'Too many uploads.', { code: 'UPLOAD_RATE_LIMITED' }))
        : undefined,
    );
    renderPanel();
    await screen.findByText(EMPTY);
    joinRoom();

    pickFile(new File(['bytes'], 'lab.png', { type: 'image/png' }));

    // Uploads are rate limited, chat messages are not: the text says files.
    expect(await screen.findByText('اترفع ملفات كتير في وقت قصير — استنى شوية وحاول تاني.')).toBeTruthy();
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();
  });

  it('rejects an oversize image (over 10 MB) without uploading, naming the limit', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);

    pickFile(new File([new ArrayBuffer(10 * 1024 * 1024 + 1)], 'big.png', { type: 'image/png' }));

    expect(await screen.findByText('الملف أكبر من الحد المسموح (10 ميجابايت).')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      '/consultations/c1/attachments/uploads',
      expect.objectContaining({ method: 'POST' }),
    );
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();
  });

  it('rejects an unsupported file type without uploading', async () => {
    mockApiFetch.mockResolvedValue(hist([]));
    renderPanel();
    await screen.findByText(EMPTY);

    pickFile(new File(['x'], 'notes.txt', { type: 'text/plain' }));

    expect(await screen.findByText('نوع الملف مش مدعوم — صور (JPEG أو PNG أو WEBP) أو PDF بس.')).toBeTruthy();
    expect(chatSignalRFake.sendMessage).not.toHaveBeenCalled();
  });
});
