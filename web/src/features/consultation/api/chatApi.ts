import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from './consultationApi';

/**
 * Chat messages — REST half of the chat (contract §3.5 + §6.5, live
 * swagger: `ChatMessageResponse`, `ChatMessageResponsePagedResult`,
 * `MarkMessagesReadResponse`).
 *
 * Sending is SignalR-only (there is NO REST send endpoint — contract §5.4);
 * REST does history + mark-read only. See `chatSignalR.ts` for the live half.
 *
 * The history query returns pages ordered by `SentAtUtc` ASCENDING, so the
 * LAST page (`pageNumber === totalPages`) holds the newest messages — the
 * hook fetches page 1 first only to learn `totalPages`, then the last page.
 * `items` is nullable in swagger — treat `null` as an empty list.
 */

/** The server rejects longer messages (contract §5.4 rule 6) — enforce in the UI first. */
export const MAX_MESSAGE_LENGTH = 4000;

export interface ChatMessageResponse {
  id: string;
  chatRoomId: string;
  senderUserId: string;
  /** "Patient" | "Pharmacist" | "System" — nullable in swagger, never assume a value. */
  senderRole: string | null;
  /** "Text" in practice (attachments are rejected — BACKEND_FIXES.md #14). */
  messageType: string | null;
  messageContent: string | null;
  /** Always null for hub-sent messages (contract §5.4 rule 7). */
  attachmentUrl: string | null;
  /** Always false when a message arrives live (contract §5.4) — read state comes from messages/read. */
  isRead: boolean;
  sentAtUtc: string;
}

export interface MarkMessagesReadResponse {
  consultationId: string;
  markedReadCount: number;
}

export interface MessageListQuery {
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedMessageQuery {
  pageNumber: number;
  pageSize: number;
}

/**
 * Same normalization as the consultation list (contract §4.4): pageNumber
 * >= 1, pageSize clamped 1–50. Default pageSize is 50 (not the server's 10)
 * so one page of history covers a whole conversation in most cases.
 */
export function resolveMessageQuery(query: MessageListQuery = {}): ResolvedMessageQuery {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 50))),
  };
}

const base = '/telepharmacy/consultations';

export const chatApi = {
  /**
   * GET /telepharmacy/consultations/{id}/messages — pageNumber + pageSize
   * only. 404 when the consultation or the room does not exist.
   */
  listMessages(
    consultationId: string,
    query: MessageListQuery = {},
  ): Promise<PagedResult<ChatMessageResponse>> {
    const { pageNumber, pageSize } = resolveMessageQuery(query);
    return apiFetch<PagedResult<ChatMessageResponse>>(`${base}/${consultationId}/messages`, {
      query: { pageNumber, pageSize },
    });
  },

  /**
   * POST /telepharmacy/consultations/{id}/messages/read — NO body. Marks
   * as read the unread messages NOT sent by the current user, and returns
   * how many in `markedReadCount`. 404 when the room does not exist.
   */
  markMessagesRead(consultationId: string): Promise<MarkMessagesReadResponse> {
    return apiFetch<MarkMessagesReadResponse>(`${base}/${consultationId}/messages/read`, {
      method: 'POST',
    });
  },
};
