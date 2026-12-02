import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { chatApi, MAX_MESSAGE_LENGTH, type ChatMessageResponse } from '../api/chatApi';
import type { PagedResult } from '../api/consultationApi';
import { consultationKeys } from '../api/pharmacistApi';
import { chatSignalR, type ChatConnectionStatus } from '../api/chatSignalR';

export type ChatVideoNotice = 'started' | 'ended';

/** Send-failure keys — the panel maps each to an i18n string. */
export type ChatSendError = 'tooLong' | 'rateLimited' | 'readOnly' | 'failed';

export interface UseChatResult {
  /** History (oldest → newest) + live messages, deduped by id. */
  messages: ChatMessageResponse[];
  historyLoading: boolean;
  historyError: boolean;
  refetchHistory: () => void;
  canLoadOlder: boolean;
  loadingOlder: boolean;
  olderError: string | null;
  loadOlder: () => void;
  status: ChatConnectionStatus;
  /** Detail's isChatReadOnly, or the room closed live (JoinedRoom / PrescriptionIssued). */
  readOnly: boolean;
  videoNotice: ChatVideoNotice | null;
  /** A prescription closed the room while the chat was open (Step 7 issues it). */
  prescriptionIssued: boolean;
  /** Sends one text message; false when it failed (the panel restores the draft). */
  send: (content: string) => Promise<boolean>;
  sending: boolean;
  sendError: ChatSendError | null;
  /** Re-subscribe to the room (retry after a failed connection). */
  reconnect: () => void;
}

const HISTORY_PAGE_SIZE = 50;

/**
 * Chat state for one consultation.
 *
 * History: the messages endpoint returns pages ordered by `SentAtUtc`
 * ASCENDING, so the LAST page holds the newest messages. The query fetches
 * page 1 first only to learn `totalPages`, then the last page. "Load older"
 * fetches the page before the oldest loaded one and prepends it.
 *
 * Live: the SignalR subscription appends `ReceiveMessage` events (deduped
 * by id at render time — the sender gets its own message back via the
 * broadcast). Video/prescription events invalidate the detail query (the
 * consultation status changed server-side) and update local state.
 *
 * Read marking: `POST .../messages/read` fires when the history loaded AND
 * the room is joined, and again on every live message received while
 * viewing. Failures are silent — marking read must never alarm the user.
 */
export function useChat(
  consultationId: string,
  chatRoomId: string | null,
  isChatReadOnly: boolean,
): UseChatResult {
  const queryClient = useQueryClient();
  const [live, setLive] = useState<ChatMessageResponse[]>([]);
  const [olderPages, setOlderPages] = useState<Array<PagedResult<ChatMessageResponse>>>([]);
  const [loadingOlder, setLoadingOlder] = useState(false);
  const [olderError, setOlderError] = useState<string | null>(null);
  const [status, setStatus] = useState<ChatConnectionStatus>('connecting');
  const [joinedReadOnly, setJoinedReadOnly] = useState<boolean | null>(null);
  const [prescriptionIssued, setPrescriptionIssued] = useState(false);
  const [videoNotice, setVideoNotice] = useState<ChatVideoNotice | null>(null);
  const [reconnectKey, setReconnectKey] = useState(0);
  const [sending, setSending] = useState(false);
  const [sendError, setSendError] = useState<ChatSendError | null>(null);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const history = useQuery({
    queryKey: consultationKeys.messages(consultationId),
    queryFn: async () => {
      const first = await chatApi.listMessages(consultationId, { pageNumber: 1, pageSize: HISTORY_PAGE_SIZE });
      if (first.totalPages > 1) {
        return chatApi.listMessages(consultationId, { pageNumber: first.totalPages, pageSize: HISTORY_PAGE_SIZE });
      }
      return first;
    },
    enabled: Boolean(consultationId && chatRoomId),
  });

  const markRead = useMutation({
    mutationFn: () => chatApi.markMessagesRead(consultationId),
    retry: false,
  });
  // `mutate` is stable across renders (TanStack Query v5), so it is safe
  // to close over it in the subscription effect below.
  const markReadMutate = markRead.mutate;

  const invalidateDetail = useCallback(() => {
    void queryClient.invalidateQueries({ queryKey: consultationKeys.detail(consultationId) });
  }, [queryClient, consultationId]);

  // Per-room state must not leak into the next consultation. The panel
  // instance is REUSED when the pharmacist switches conversations (the
  // messages page renders the same ChatPanel with new props), so without
  // this a "video call ended" notice — or live messages, or a
  // prescription-closed composer — from the previous room would show on
  // a fresh room where none of it happened. History is safe already: its
  // query key includes the consultation id. The connection status is
  // reset by the subscription effect below.
  useEffect(() => {
    setLive([]);
    setOlderPages([]);
    setVideoNotice(null);
    setPrescriptionIssued(false);
    setJoinedReadOnly(null);
    setSendError(null);
  }, [consultationId, chatRoomId]);

  // SignalR subscription — LeaveRoom on unmount / room change (the service
  // disposes the connection when the last listener unsubscribes).
  useEffect(() => {
    if (!chatRoomId) {
      setStatus('disconnected');
      return;
    }
    setStatus('connecting');
    const unsubscribe = chatSignalR.subscribe(chatRoomId, (event) => {
      switch (event.type) {
        case 'connection':
          setStatus(event.status);
          break;
        case 'joined':
          setStatus('connected');
          setJoinedReadOnly(event.isReadOnly);
          break;
        case 'message':
          setLive((prev) =>
            prev.some((m) => m.id === event.message.id) ? prev : [...prev, event.message],
          );
          void markReadMutate();
          break;
        case 'videoCallStarted':
          setVideoNotice('started');
          invalidateDetail();
          break;
        // NOTE: `incomingVideoCall` is deliberately NOT handled here —
        // it is a patient-only event (the patient joins from Flutter),
        // and this staff-only console shows no incoming-call notice.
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
  }, [chatRoomId, reconnectKey, invalidateDetail, markReadMutate]);

  // Mark read once the history is loaded and the room is joined.
  useEffect(() => {
    if (history.isSuccess && status === 'connected') {
      void markReadMutate();
    }
  }, [history.isSuccess, status, markReadMutate]);

  const messages = useMemo(() => {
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
    // ISO 8601 UTC strings sort lexicographically; the sort is stable, so
    // equal timestamps keep insertion order.
    merged.sort((a, b) => a.sentAtUtc.localeCompare(b.sentAtUtc));
    return merged;
  }, [olderPages, history.data, live]);

  const oldestPageNumber =
    olderPages.length > 0 ? olderPages[0]?.pageNumber : history.data?.pageNumber;
  const canLoadOlder = Boolean(history.data && oldestPageNumber !== undefined && oldestPageNumber > 1);

  const loadOlder = useCallback(async () => {
    if (!canLoadOlder || loadingOlder || oldestPageNumber === undefined) return;
    setLoadingOlder(true);
    setOlderError(null);
    try {
      const page = await chatApi.listMessages(consultationId, {
        pageNumber: oldestPageNumber - 1,
        pageSize: HISTORY_PAGE_SIZE,
      });
      if (mountedRef.current) setOlderPages((prev) => [page, ...prev]);
    } catch (e) {
      if (mountedRef.current) setOlderError(e instanceof Error ? e.message : 'errors.generic');
    } finally {
      if (mountedRef.current) setLoadingOlder(false);
    }
  }, [canLoadOlder, loadingOlder, oldestPageNumber, consultationId]);

  const readOnly = isChatReadOnly || prescriptionIssued || joinedReadOnly === true;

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
      try {
        await chatSignalR.sendMessage(chatRoomId, trimmed);
        return true;
      } catch (e) {
        const message = e instanceof Error ? e.message : '';
        if (/rate limit/i.test(message)) {
          setSendError('rateLimited');
        } else if (/read-only/i.test(message)) {
          // The room closed server-side (a prescription was issued) — the
          // detail refetch will confirm it; lock the composer now.
          setPrescriptionIssued(true);
          setSendError('readOnly');
        } else {
          setSendError('failed');
        }
        return false;
      } finally {
        if (mountedRef.current) setSending(false);
      }
    },
    [chatRoomId, readOnly],
  );

  return {
    messages,
    historyLoading: history.isLoading,
    historyError: history.isError,
    refetchHistory: () => void history.refetch(),
    canLoadOlder,
    loadingOlder,
    olderError,
    loadOlder: () => void loadOlder(),
    status,
    readOnly,
    videoNotice,
    prescriptionIssued,
    send,
    sending,
    sendError,
    reconnect: () => setReconnectKey((k) => k + 1),
  };
}
