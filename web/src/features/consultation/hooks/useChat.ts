import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import {
  attachmentLimitBytes,
  chatApi,
  HISTORY_LIMIT,
  MAX_MESSAGE_LENGTH,
  newClientMessageId,
  validateAttachmentFile,
  type ChatHistoryPage,
  type ChatMessageResponse,
  type ChatMessageStatus,
} from '../api/chatApi';
import { consultationKeys } from '../api/consultantApi';
import { chatSignalR, type ChatConnectionStatus } from '../api/chatSignalR';

export type ChatVideoNotice = 'started' | 'ended';

/** Send-failure keys — the panel maps each to an i18n string. */
export type ChatSendError =
  | 'tooLong'
  | 'uploadRateLimited'
  | 'readOnly'
  | 'failed'
  | 'tooLarge'
  | 'badType'
  | 'uploadFailed';

/** A message as the panel renders it: receipts and attachment state already applied. */
export interface ChatMessageView extends ChatMessageResponse {
  /** Effective receipt state (the server's `status` plus live MessagesDelivered / MessagesRead). */
  receipt: ChatMessageStatus;
  /** Effective attachment file state (summary plus live AttachmentStatusChanged), null without an attachment summary. */
  attachmentStatus: string | null;
  attachmentRejectionCode: string | null;
}

/** The other participant is typing (UserTyping). */
export interface ChatTypingState {
  userId: string;
  senderRole: string | null;
}

export interface UseChatResult {
  /** History (oldest → newest) + live messages, deduped by id. */
  messages: ChatMessageView[];
  historyLoading: boolean;
  historyError: boolean;
  refetchHistory: () => void;
  canLoadOlder: boolean;
  loadingOlder: boolean;
  olderError: boolean;
  loadOlder: () => void;
  status: ChatConnectionStatus;
  /** True while the hub is down: sends and receipts go over REST, new replies are polled. */
  usingRestFallback: boolean;
  /** Detail's isChatReadOnly, or the room closed live (JoinedRoom / PrescriptionIssued / CHAT_CLOSED). */
  readOnly: boolean;
  videoNotice: ChatVideoNotice | null;
  /** A prescription closed the room while the chat was open. */
  prescriptionIssued: boolean;
  /** The other participant is typing right now (null otherwise). */
  typing: ChatTypingState | null;
  /** Call on every draft change — throttled StartTyping / idle StopTyping over the hub. */
  notifyTyping: (draft: string) => void;
  /** Sends one text message; false when it failed (the panel restores the draft). */
  send: (content: string) => Promise<boolean>;
  sending: boolean;
  sendError: ChatSendError | null;
  /** The size limit behind a `tooLarge` error, in bytes. */
  sendErrorLimitBytes: number | null;
  /** Uploads a file then sends it as an attachment message; false when it failed. */
  sendAttachment: (file: File) => Promise<boolean>;
  uploading: boolean;
  /** Re-subscribe to the room (retry after a failed connection). */
  reconnect: () => void;
}

/** StartTyping is re-sent at most this often while the user keeps typing. */
const TYPING_THROTTLE_MS = 3000;
/** StopTyping after this long without a keystroke. */
const TYPING_IDLE_MS = 4000;
/** A remote typing indicator expires if no new UserTyping arrives (a lost StopTyping). */
const REMOTE_TYPING_TTL_MS = 6000;
/** While the hub is down, new replies are fetched over REST this often. */
const FALLBACK_POLL_MS = 15000;

interface ReceiptMark {
  /** The participant who delivered/read — receipts apply to messages NOT sent by them. */
  byUserId: string;
  /** When the server recorded it: without `upToMessageId`, every message sent by then is covered. */
  atUtc: string;
  /** Messages up to (and including) this one's `sentAtUtc` are covered. */
  upToMessageId: string | null;
}

/** Receipt marks kept per room — older ones are folded into the server's status on the next history fetch. */
const MAX_RECEIPT_MARKS = 100;

function hubIsDown(status: ChatConnectionStatus): boolean {
  return status === 'failed' || status === 'reconnecting' || status === 'disconnected';
}

/** The hub invoke never reached the server (so a REST retry cannot duplicate the message). */
function isNotConnectedError(message: string): boolean {
  return /not in the 'Connected' State|connection (was|is) (stopped|not)|no connection/i.test(message);
}

/**
 * The room or the consultation is closed: REST 409 CHAT_CLOSED, or the
 * hub's exact texts (`ChatService` HubMessage). Matched precisely — the
 * SignalR client's own "Invocation canceled due to the underlying
 * connection being closed." / "Connection closed." are connection drops,
 * not a closed chat, and must never lock the composer.
 */
function isClosedError(e: unknown): boolean {
  if (e instanceof ApiError) return e.code === 'CHAT_CLOSED';
  return e instanceof Error && /Chat room is closed\.|Chat is closed for this consultation\./.test(e.message);
}

function isTooLongError(e: unknown): boolean {
  return e instanceof Error && /at most \d+ characters/i.test(e.message);
}

/** Only attachment uploads are rate limited (UPLOAD_RATE_LIMITED, 429); chat messages have no limit. */
function isUploadRateLimited(e: unknown): boolean {
  return e instanceof ApiError && (e.status === 429 || e.code === 'UPLOAD_RATE_LIMITED');
}

/** The REST send's client id was already used: the message exists (an earlier attempt got through). */
function isDuplicateMessage(e: unknown): boolean {
  return e instanceof ApiError && e.code === 'DUPLICATE_RESOURCE';
}

function isVisible(): boolean {
  return typeof document === 'undefined' || document.visibilityState !== 'hidden';
}

/** Epoch ms of a server timestamp (fractional digits and offsets vary, so never compare the strings). */
function ts(iso: string | null | undefined): number {
  const value = iso ? Date.parse(iso) : Number.NaN;
  return Number.isNaN(value) ? 0 : value;
}

/**
 * Chat state for one consultation.
 *
 * History: `GET .../messages/history` (cursor, newest first). The first
 * page is the newest `HISTORY_LIMIT` messages; "load older" passes the
 * page's `nextBefore` as `before`. Pages are merged, deduped by id and
 * sorted by `sentAtUtc`.
 *
 * Live: the SignalR subscription appends `ReceiveMessage` events and
 * applies `MessagesDelivered` / `MessagesRead` (status ticks on the
 * caller's own messages), `UserTyping` (the other side's indicator) and
 * `AttachmentStatusChanged` (pending → ready / rejected). Video and
 * prescription events invalidate the detail query and update local state.
 * After a reconnect the latest history page is refetched to catch up.
 *
 * Hub down (failed / reconnecting): sending goes through
 * `POST .../messages` with a client message id that is also the
 * Idempotency-Key (the response is appended at once; the server still
 * broadcasts it). A failed REST send restores the draft; sending the same
 * text again reuses that id, so a send whose response was lost is never
 * stored twice. Receipts go through `POST .../messages/{delivered|read}`
 * up to the newest message shown, and the latest history page is polled
 * every 15 s for new replies. (The hub's SendMessage takes no client id,
 * so a hub send that may have reached the server is never re-sent.)
 *
 * Receipts: when the newest unmarked message from the other participant
 * changes, it is marked read while the page is visible, delivered while
 * it is hidden (and read once it becomes visible). Each message id is
 * marked once per kind. Receipts are silent — never an error toast.
 */
export function useChat(
  consultationId: string,
  chatRoomId: string | null,
  isChatReadOnly: boolean,
  myUserId?: string | null,
): UseChatResult {
  const queryClient = useQueryClient();
  const [live, setLive] = useState<ChatMessageResponse[]>([]);
  const [olderPages, setOlderPages] = useState<ChatHistoryPage[]>([]);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const [olderError, setOlderError] = useState(false);
  const [status, setStatus] = useState<ChatConnectionStatus>('connecting');
  const [joinedReadOnly, setJoinedReadOnly] = useState<boolean | null>(null);
  const [closedLive, setClosedLive] = useState(false);
  const [prescriptionIssued, setPrescriptionIssued] = useState(false);
  const [videoNotice, setVideoNotice] = useState<ChatVideoNotice | null>(null);
  const [reconnectKey, setReconnectKey] = useState(0);
  const [sending, setSending] = useState(false);
  const [uploading, setUploading] = useState(false);
  const [sendError, setSendError] = useState<ChatSendError | null>(null);
  const [sendErrorLimitBytes, setSendErrorLimitBytes] = useState<number | null>(null);
  const [readMarks, setReadMarks] = useState<ReceiptMark[]>([]);
  const [deliveredMarks, setDeliveredMarks] = useState<ReceiptMark[]>([]);
  const [attachmentStates, setAttachmentStates] = useState<Record<string, { status: string; rejectionCode: string | null }>>({});
  const [typing, setTyping] = useState<ChatTypingState | null>(null);
  const [visible, setVisible] = useState(isVisible);
  const mountedRef = useRef(true);
  const statusRef = useRef<ChatConnectionStatus>('connecting');
  /** Set while the hub is down; the next successful join refetches the newest page. */
  const catchUpRef = useRef(false);
  const markedRef = useRef<{ read: string | null; delivered: string | null }>({ read: null, delivered: null });
  const typingRef = useRef<{ active: boolean; lastStart: number; idleTimer: ReturnType<typeof setTimeout> | null }>({
    active: false,
    lastStart: 0,
    idleTimer: null,
  });
  const remoteTypingTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  /**
   * The client id of the last REST send that did not succeed, per draft:
   * re-sending the same text reuses it (Idempotency-Key + message id), so
   * a send whose response was lost is never stored twice.
   */
  const restAttemptRef = useRef<{ content: string; id: string } | null>(null);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  useEffect(() => {
    if (typeof document === 'undefined') return undefined;
    const onChange = () => setVisible(isVisible());
    document.addEventListener('visibilitychange', onChange);
    return () => document.removeEventListener('visibilitychange', onChange);
  }, []);

  const usingRestFallback = Boolean(chatRoomId) && hubIsDown(status);

  const history = useQuery({
    queryKey: [...consultationKeys.messages(consultationId), 'history'],
    queryFn: () => chatApi.history(consultationId, { limit: HISTORY_LIMIT }),
    enabled: Boolean(consultationId && chatRoomId),
    refetchInterval: usingRestFallback ? FALLBACK_POLL_MS : false,
  });
  const refetchHistory = history.refetch;

  const invalidateDetail = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: consultationKeys.detail(consultationId) });
  }, [queryClient, consultationId]);

  // Per-room state must not leak into the next consultation. The panel
  // instance is REUSED when the pharmacist switches conversations (the
  // messages page renders the same ChatPanel with new props). History is
  // safe already: its query key includes the consultation id. The
  // connection status is reset by the subscription effect below.
  useEffect(() => {
    setLive([]);
    setOlderPages([]);
    setOlderError(false);
    setVideoNotice(null);
    setPrescriptionIssued(false);
    setClosedLive(false);
    setJoinedReadOnly(null);
    setSendError(null);
    setSendErrorLimitBytes(null);
    setReadMarks([]);
    setDeliveredMarks([]);
    setAttachmentStates({});
    setTyping(null);
    markedRef.current = { read: null, delivered: null };
    restAttemptRef.current = null;
  }, [consultationId, chatRoomId]);

  const clearRemoteTyping = useCallback(() => {
    if (remoteTypingTimer.current) clearTimeout(remoteTypingTimer.current);
    remoteTypingTimer.current = null;
    setTyping(null);
  }, []);

  useEffect(() => () => {
    if (remoteTypingTimer.current) clearTimeout(remoteTypingTimer.current);
  }, []);

  // SignalR subscription — LeaveRoom on unmount / room change (the service
  // disposes the connection when the last listener unsubscribes).
  useEffect(() => {
    if (!chatRoomId) {
      statusRef.current = 'disconnected';
      setStatus('disconnected');
      return undefined;
    }
    // A manual retry after a failure must catch up too.
    if (statusRef.current === 'failed' || statusRef.current === 'reconnecting') catchUpRef.current = true;
    statusRef.current = 'connecting';
    setStatus('connecting');
    // Back from an outage: fetch the newest page to catch up on anything
    // broadcast while this client was away (dedupe keeps it idempotent).
    const catchUp = () => {
      if (!catchUpRef.current) return;
      catchUpRef.current = false;
      void refetchHistory();
    };
    const markFor = (list: ReceiptMark[], mark: ReceiptMark): ReceiptMark[] =>
      [...list, mark].slice(-MAX_RECEIPT_MARKS);
    const unsubscribe = chatSignalR.subscribe(chatRoomId, (event) => {
      switch (event.type) {
        case 'connection': {
          statusRef.current = event.status;
          setStatus(event.status);
          if (event.status === 'reconnecting' || event.status === 'failed') catchUpRef.current = true;
          if (event.status === 'connected') catchUp();
          else clearRemoteTyping();
          break;
        }
        case 'joined':
          statusRef.current = 'connected';
          setStatus('connected');
          setJoinedReadOnly(event.isReadOnly);
          catchUp();
          break;
        case 'message':
          setLive((prev) =>
            prev.some((m) => m.id === event.message.id) ? prev : [...prev, event.message],
          );
          // A message from the typist ends their indicator.
          setTyping((current) => (current && current.userId === event.message.senderUserId ? null : current));
          break;
        case 'messagesRead': {
          const { readByUserId, readAtUtc, upToMessageId } = event.payload;
          const mark: ReceiptMark = { byUserId: readByUserId, atUtc: readAtUtc, upToMessageId: upToMessageId ?? null };
          setReadMarks((prev) => markFor(prev, mark));
          // Read implies delivered.
          setDeliveredMarks((prev) => markFor(prev, mark));
          if (myUserId && readByUserId === myUserId) {
            // The messages-page unread dot reads the preview query.
            void queryClient.invalidateQueries({
              queryKey: [...consultationKeys.messages(consultationId), 'preview'],
            });
          }
          break;
        }
        case 'messagesDelivered': {
          const { deliveredToUserId, deliveredAtUtc, upToMessageId } = event.payload;
          setDeliveredMarks((prev) =>
            markFor(prev, { byUserId: deliveredToUserId, atUtc: deliveredAtUtc, upToMessageId: upToMessageId ?? null }),
          );
          break;
        }
        case 'userTyping': {
          const { userId, senderRole, isTyping } = event.payload;
          if (myUserId && userId === myUserId) break;
          if (remoteTypingTimer.current) clearTimeout(remoteTypingTimer.current);
          remoteTypingTimer.current = null;
          if (isTyping) {
            setTyping({ userId, senderRole });
            remoteTypingTimer.current = setTimeout(() => {
              remoteTypingTimer.current = null;
              if (mountedRef.current) setTyping(null);
            }, REMOTE_TYPING_TTL_MS);
          } else {
            setTyping(null);
          }
          break;
        }
        case 'attachmentStatusChanged': {
          const { fileId, status: fileStatus, rejectionCode } = event.payload;
          setAttachmentStates((prev) => ({ ...prev, [fileId]: { status: fileStatus, rejectionCode } }));
          break;
        }
        case 'videoCallStarted':
          setVideoNotice('started');
          invalidateDetail();
          break;
        // NOTE: `incomingVideoCall` is deliberately NOT handled here —
        // the call notice for this console comes from useVideoCallSignal.
        case 'videoCallEnded':
          setVideoNotice('ended');
          invalidateDetail();
          break;
        case 'prescriptionIssued':
          setPrescriptionIssued(true);
          setVideoNotice(null);
          invalidateDetail();
          break;
      }
    });
    return () => {
      unsubscribe();
    };
  }, [chatRoomId, reconnectKey, invalidateDetail, refetchHistory, clearRemoteTyping, myUserId, queryClient, consultationId]);

  const messages = useMemo<ChatMessageView[]>(() => {
    const seen = new Set<string>();
    const merged: ChatMessageResponse[] = [];
    const push = (m: ChatMessageResponse) => {
      if (!seen.has(m.id)) {
        seen.add(m.id);
        merged.push(m);
      }
    };
    for (const page of olderPages) for (const m of page.items ?? []) push(m);
    for (const m of history.data?.items ?? []) push(m);
    for (const m of live) push(m);
    // Oldest → newest; ties by id (the server's keyset order). The sort is stable.
    merged.sort((a, b) => ts(a.sentAtUtc) - ts(b.sentAtUtc) || a.id.localeCompare(b.id));

    const sentAtById = new Map(merged.map((m) => [m.id, ts(m.sentAtUtc)]));
    const boundary = (mark: ReceiptMark) =>
      mark.upToMessageId ? (sentAtById.get(mark.upToMessageId) ?? Number.NEGATIVE_INFINITY) : ts(mark.atUtc);
    const covered = (marks: ReceiptMark[], m: ChatMessageResponse) =>
      marks.some((mark) => mark.byUserId !== m.senderUserId && ts(m.sentAtUtc) <= boundary(mark));

    return merged.map((m) => {
      const base: ChatMessageStatus =
        m.status === 'Read' || m.isRead ? 'Read' : m.status === 'Delivered' ? 'Delivered' : 'Sent';
      const receipt: ChatMessageStatus =
        base === 'Read' || covered(readMarks, m)
          ? 'Read'
          : base === 'Delivered' || covered(deliveredMarks, m)
            ? 'Delivered'
            : 'Sent';
      const fileId = m.attachment?.fileId ?? m.attachmentFileId ?? null;
      const liveState = fileId ? attachmentStates[fileId] : undefined;
      return {
        ...m,
        receipt,
        attachmentStatus: liveState?.status ?? m.attachment?.status ?? null,
        attachmentRejectionCode: liveState ? liveState.rejectionCode : (m.attachment?.rejectionCode ?? null),
      };
    });
  }, [olderPages, history.data, live, readMarks, deliveredMarks, attachmentStates]);

  const oldestPage = olderPages.length > 0 ? olderPages[0] : history.data;
  const canLoadOlder = Boolean(oldestPage?.hasMore && oldestPage.nextBefore);

  const loadOlder = useCallback(async () => {
    const before = oldestPage?.nextBefore;
    if (!oldestPage?.hasMore || !before || loadingOlder) return;
    setLoadingOlder(true);
    setOlderError(false);
    try {
      const page = await chatApi.history(consultationId, { before, limit: HISTORY_LIMIT });
      if (mountedRef.current) setOlderPages((prev) => [page, ...prev]);
    } catch {
      if (mountedRef.current) setOlderError(true);
    } finally {
      if (mountedRef.current) setLoadingOlder(false);
    }
  }, [oldestPage, loadingOlder, consultationId]);

  // ---- Receipts ---------------------------------------------------------
  // The newest message from the other participant that is not read yet
  // (and, separately, not delivered yet).
  let newestUnread: string | null = null;
  let newestUndelivered: string | null = null;
  if (myUserId) {
    for (let i = messages.length - 1; i >= 0; i -= 1) {
      const m = messages[i];
      if (!m || m.senderUserId === myUserId) continue;
      if (newestUnread === null && m.receipt !== 'Read') newestUnread = m.id;
      if (newestUndelivered === null && m.receipt === 'Sent') newestUndelivered = m.id;
      if (newestUnread !== null && newestUndelivered !== null) break;
    }
  }

  useEffect(() => {
    if (!chatRoomId || !history.isSuccess) return;
    if (status === 'connecting') return; // wait for JoinRoom (or the failure → REST)
    const viaHub = status === 'connected';
    // Over REST the receipt names the newest message this client has
    // actually shown (`upToMessageId`): while polling, the server may
    // already hold newer replies that were never on screen. (The hub
    // methods take no boundary; live messages arrive at once there.)
    if (visible && newestUnread && markedRef.current.read !== newestUnread) {
      markedRef.current.read = newestUnread;
      if (viaHub) {
        void chatSignalR.markMessagesRead(chatRoomId);
      } else {
        // No MessagesRead broadcast reaches this client while the hub is
        // down, so refresh the messages-page unread dot here.
        void chatApi
          .markRead(consultationId, newestUnread)
          .then(() =>
            queryClient.invalidateQueries({ queryKey: [...consultationKeys.messages(consultationId), 'preview'] }),
          )
          .catch(() => undefined);
      }
      return;
    }
    if (!visible && newestUndelivered && markedRef.current.delivered !== newestUndelivered) {
      markedRef.current.delivered = newestUndelivered;
      if (viaHub) void chatSignalR.markMessagesDelivered(chatRoomId);
      else void chatApi.markDelivered(consultationId, newestUndelivered).catch(() => undefined);
    }
  }, [chatRoomId, consultationId, history.isSuccess, status, visible, newestUnread, newestUndelivered, queryClient]);

  const readOnly = isChatReadOnly || prescriptionIssued || closedLive || joinedReadOnly === true;

  // ---- Typing -------------------------------------------------------------
  const stopTyping = useCallback(() => {
    const state = typingRef.current;
    if (state.idleTimer) clearTimeout(state.idleTimer);
    state.idleTimer = null;
    if (state.active && chatRoomId) {
      state.active = false;
      state.lastStart = 0;
      void chatSignalR.stopTyping(chatRoomId);
    }
  }, [chatRoomId]);

  const notifyTyping = useCallback(
    (draft: string) => {
      if (!chatRoomId || readOnly || status !== 'connected') return;
      if (draft.trim().length === 0) {
        stopTyping();
        return;
      }
      const state = typingRef.current;
      const now = Date.now();
      if (!state.active || now - state.lastStart >= TYPING_THROTTLE_MS) {
        state.active = true;
        state.lastStart = now;
        void chatSignalR.startTyping(chatRoomId);
      }
      if (state.idleTimer) clearTimeout(state.idleTimer);
      state.idleTimer = setTimeout(stopTyping, TYPING_IDLE_MS);
    },
    [chatRoomId, readOnly, status, stopTyping],
  );

  // Leaving the room (or it closing / the hub dropping) ends our indicator.
  useEffect(() => {
    if (readOnly || status !== 'connected') stopTyping();
  }, [readOnly, status, stopTyping]);
  useEffect(() => () => stopTyping(), [stopTyping]);

  // ---- Sending -------------------------------------------------------------
  const appendSent = useCallback((message: ChatMessageResponse) => {
    if (!mountedRef.current) return;
    setLive((prev) => (prev.some((m) => m.id === message.id) ? prev : [...prev, message]));
  }, []);

  const handleClosed = useCallback(() => {
    // The room closed server-side — the detail refetch confirms why; lock
    // the composer now.
    setClosedLive(true);
    setSendError('readOnly');
    invalidateDetail();
  }, [invalidateDetail]);

  const send = useCallback(
    async (content: string): Promise<boolean> => {
      const trimmed = content.trim();
      if (!chatRoomId || readOnly || trimmed.length === 0) return false;
      if (trimmed.length > MAX_MESSAGE_LENGTH) {
        setSendError('tooLong');
        return false;
      }
      setSending(true);
      setSendError(null);
      stopTyping();
      const viaRest = async () => {
        const previous = restAttemptRef.current;
        const id = previous && previous.content === trimmed ? previous.id : newClientMessageId();
        restAttemptRef.current = { content: trimmed, id };
        try {
          appendSent(await chatApi.sendMessage(consultationId, { messageContent: trimmed, messageType: 'Text', id }));
        } catch (e) {
          // An earlier attempt with this id was stored after all: it is
          // sent — fetch it instead of reporting a failure.
          if (!isDuplicateMessage(e)) throw e;
          void refetchHistory();
        }
        restAttemptRef.current = null;
      };
      try {
        if (status === 'connected') {
          try {
            await chatSignalR.sendMessage(chatRoomId, trimmed);
          } catch (e) {
            // Only when the invoke never left this client is the REST
            // send safe (otherwise it could duplicate the message).
            if (e instanceof Error && isNotConnectedError(e.message)) await viaRest();
            else throw e;
          }
        } else {
          await viaRest();
        }
        return true;
      } catch (e) {
        if (isClosedError(e)) handleClosed();
        else if (isTooLongError(e)) setSendError('tooLong');
        else setSendError('failed');
        return false;
      } finally {
        if (mountedRef.current) setSending(false);
      }
    },
    [chatRoomId, readOnly, status, consultationId, appendSent, handleClosed, stopTyping, refetchHistory],
  );

  /**
   * Send a file: validate client-side (size + type, the server's limits),
   * upload via the REST ticket flow, then send it — over the hub as an
   * Image / File message with the file name as content, or (hub down)
   * over REST with its `attachmentFileId`. The upload alone creates no
   * chat message; if the send fails the file stays unattached and
   * `uploadFailed` is reported so the user can retry. No retry loop.
   */
  const sendAttachment = useCallback(
    async (file: File): Promise<boolean> => {
      if (!chatRoomId || readOnly) return false;
      const validation = validateAttachmentFile(file);
      if (validation !== 'ok') {
        setSendError(validation);
        setSendErrorLimitBytes(validation === 'tooLarge' ? attachmentLimitBytes(file.type) : null);
        return false;
      }
      setUploading(true);
      setSendError(null);
      setSendErrorLimitBytes(null);
      try {
        const uploaded = await chatApi.uploadAttachment(consultationId, file);
        const viaRest = async () => {
          appendSent(
            await chatApi.sendMessage(consultationId, {
              messageContent: uploaded.fileName,
              attachmentFileId: uploaded.fileId,
            }),
          );
        };
        if (status === 'connected') {
          try {
            await chatSignalR.sendMessage(
              chatRoomId,
              uploaded.fileName,
              uploaded.contentType.startsWith('image/') ? 'Image' : 'File',
              uploaded.attachmentUrl,
            );
          } catch (e) {
            if (e instanceof Error && isNotConnectedError(e.message)) await viaRest();
            else throw e;
          }
        } else {
          await viaRest();
        }
        return true;
      } catch (e) {
        if (isClosedError(e)) {
          handleClosed();
        } else if (isUploadRateLimited(e)) {
          setSendError('uploadRateLimited');
        } else if (e instanceof ApiError && e.code === 'FILE_TOO_LARGE') {
          setSendError('tooLarge');
          setSendErrorLimitBytes(attachmentLimitBytes(file.type));
        } else if (e instanceof ApiError && e.code === 'INVALID_FILE_TYPE') {
          setSendError('badType');
        } else {
          setSendError('uploadFailed');
        }
        return false;
      } finally {
        if (mountedRef.current) setUploading(false);
      }
    },
    [chatRoomId, readOnly, status, consultationId, appendSent, handleClosed],
  );

  return {
    messages,
    historyLoading: history.isLoading,
    historyError: history.isError,
    refetchHistory: () => void refetchHistory(),
    canLoadOlder,
    loadingOlder,
    olderError,
    loadOlder: () => void loadOlder(),
    status,
    usingRestFallback,
    readOnly,
    videoNotice,
    prescriptionIssued,
    typing,
    notifyTyping,
    send,
    sending,
    sendError,
    sendErrorLimitBytes,
    sendAttachment,
    uploading,
    reconnect: () => setReconnectKey((k) => k + 1),
  };
}
