import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from './consultationApi';
import {
  fetchSignedLink,
  MEDIA_LIMITS,
  putToUploadTicket,
  validateMediaFile,
  type MediaFileInfo,
  type MediaFileLinks,
  type MediaUploadTicket,
  type MediaValidation,
} from '@/shared/api/media';
import { ApiError } from '@/shared/api/errors';

/**
 * Chat messages — REST half of the chat (`ConsultationChatEndpoints.cs`,
 * `ChatService.cs`). The hub (`chatSignalR.ts`) is the live path; every
 * REST route below follows the same rules (`ChatService`) and is for the
 * two participants only (Patient / Consultant / Pharmacist / Doctor — the
 * policy refuses every admin role, SuperAdmin included):
 *
 * - `POST /consultations/{id}/messages` — send. Used when the hub is
 *   down; the server persists the message and still broadcasts
 *   `ReceiveMessage` to the room, then answers 201 with the message.
 * - `GET /consultations/{id}/messages/history?before=&limit=` — cursor
 *   history, NEWEST first, keyset on (SentAtUtc, Id) so messages that
 *   arrive while scrolling never shift a page. `limit` 1–100 (default 50);
 *   `nextBefore` is the id to pass as `before` for the next older page.
 * - `POST /consultations/{id}/messages/delivered` and `.../messages/read`
 *   — receipts for the OTHER participant's messages (all of them, or up
 *   to `upToMessageId`). The server broadcasts `MessagesDelivered` /
 *   `MessagesRead` to the room when anything changed.
 * - `GET /consultations/{id}/messages` — the older page-number list
 *   (ascending). Kept for the messages-page previews.
 */

/** The server rejects longer messages (`ChatService.MaxMessageLength`) — enforce in the UI first. */
export const MAX_MESSAGE_LENGTH = 4000;

/** History page size (`ConsultationEndpoints.DefaultHistoryLimit`); the server caps it at 100. */
export const HISTORY_LIMIT = 50;
export const MAX_HISTORY_LIMIT = 100;

/**
 * Attachments use the ticket flow (`ConsultationChatEndpoints.cs`):
 * `POST /consultations/{id}/attachments/uploads` → PUT bytes to the signed
 * URL → `POST /consultations/{id}/attachments/{fileId}/confirm`. The
 * returned `attachmentUrl` is then sent as the hub message's attachment
 * (or its `fileId` as the REST message's `attachmentFileId`).
 * This console offers images and PDFs; the server enforces its own limits.
 */
export const ALLOWED_ATTACHMENT_TYPES: readonly string[] = ['image/jpeg', 'image/png', 'image/webp', 'application/pdf'];

/** Largest file the console offers (the PDF limit; images are capped at 10 MB — `MediaOptions`). */
export const MAX_ATTACHMENT_BYTES = 15 * 1024 * 1024;

/** The server's size limit for one content type (null when the type is not offered). */
export function attachmentLimitBytes(contentType: string): number | null {
  return ALLOWED_ATTACHMENT_TYPES.includes(contentType) ? (MEDIA_LIMITS[contentType]?.maxBytes ?? null) : null;
}

export type AttachmentValidation = MediaValidation;

/** Client-side mirror of the server's file checks, for friendly errors before uploading. */
export function validateAttachmentFile(file: File): AttachmentValidation {
  return validateMediaFile(file, ALLOWED_ATTACHMENT_TYPES);
}

export interface AttachmentUploadTicketResponse {
  attachmentUrl: string;
  upload: MediaUploadTicket;
}

export interface AttachmentResponse {
  attachmentUrl: string;
  file: MediaFileInfo;
  links: MediaFileLinks | null;
}

export interface AttachmentUploadResponse {
  attachmentUrl: string;
  /** The stored file id — the REST send's `attachmentFileId`. */
  fileId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
}

/**
 * The backend's `attachmentUrl` is a same-origin API path
 * (`/api/v1/consultations/{id}/attachments/{fileId}`; the unversioned
 * `/api/...` form is the same route) — apiFetch paths are relative to the
 * API base (`/api`), so the `/api` or `/api/v1` prefix is stripped. An
 * absolute URL is reduced to its pathname first.
 */
export function toAttachmentApiPath(attachmentUrl: string): string {
  const pathname = /^https?:\/\//i.test(attachmentUrl) ? new URL(attachmentUrl).pathname : attachmentUrl;
  return pathname.replace(/^\/api(?:\/v1)?\//, '/');
}

/** `ChatMessageType` enum: Text, Image, File, SystemNotice, Video, VoiceNote. */
export type ChatMessageType = 'Text' | 'Image' | 'File' | 'SystemNotice' | 'Video' | 'VoiceNote';

/** Receipt state of a message (`ChatMessage.Status`): set by the OTHER participant. */
export type ChatMessageStatus = 'Sent' | 'Delivered' | 'Read';

/** `MediaFileStatus` of an attachment, as the summary and `AttachmentStatusChanged` carry it. */
export type AttachmentFileStatus =
  | 'PendingUpload'
  | 'Queued'
  | 'Processing'
  | 'Ready'
  | 'Rejected'
  | 'Failed'
  | 'Expired'
  | 'Purged';

/** `ChatAttachmentSummary` — the file state only; signed links come from GET .../attachments/{fileId}. */
export interface ChatAttachmentSummary {
  fileId: string;
  kind: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  status: AttachmentFileStatus | string;
  rejectionCode: string | null;
  durationSeconds: number | null;
  hasThumbnail: boolean;
  hasPreview: boolean;
}

export interface ChatMessageResponse {
  id: string;
  chatRoomId: string;
  senderUserId: string;
  /** "Patient" | "Consultant" | "Pharmacist" | "Doctor" | "System". */
  senderRole: string | null;
  messageType: ChatMessageType | null;
  messageContent: string | null;
  /** Set on attachment messages: `/api/v1/consultations/{id}/attachments/{fileId}`. */
  attachmentUrl: string | null;
  isRead: boolean;
  sentAtUtc: string;
  /** Sent | Delivered | Read (receipts of the other participant). */
  status?: ChatMessageStatus | string;
  deliveredAtUtc?: string | null;
  readAtUtc?: string | null;
  attachmentFileId?: string | null;
  attachment?: ChatAttachmentSummary | null;
}

/** `ChatHistoryPage` — newest first. */
export interface ChatHistoryPage {
  items: ChatMessageResponse[] | null;
  hasMore: boolean;
  nextBefore: string | null;
}

export interface ChatHistoryQuery {
  /** Id of the oldest message already loaded (the previous page's `nextBefore`). */
  before?: string | null;
  limit?: number;
}

/** `SendChatMessageRequest` — content or an attachment (the server picks the type from the file). */
export interface SendChatMessageRequest {
  messageContent: string | null;
  attachmentFileId?: string | null;
  messageType?: ChatMessageType | null;
  /**
   * Client-chosen message id (`SendChatMessageRequest.Id`). The server
   * refuses a second message with the same id (409 DUPLICATE_RESOURCE),
   * so re-sending the same draft after a lost response never duplicates.
   */
  id?: string | null;
}

/** `MessagesMarkedResponse`. */
export interface MessagesMarkedResponse {
  chatRoomId: string;
  markedCount: number;
  atUtc: string;
}

/**
 * A new client message id. It must be a GUID — the server binds
 * `SendChatMessageRequest.Id` as `Guid?`, so any other string is a 400.
 */
export function newClientMessageId(): string {
  const c = globalThis.crypto as Crypto | undefined;
  if (c && typeof c.randomUUID === 'function') return c.randomUUID();
  const bytes = new Uint8Array(16);
  if (c && typeof c.getRandomValues === 'function') c.getRandomValues(bytes);
  else for (let i = 0; i < bytes.length; i += 1) bytes[i] = Math.floor(Math.random() * 256);
  bytes[6] = ((bytes[6] ?? 0) & 0x0f) | 0x40; // version 4
  bytes[8] = ((bytes[8] ?? 0) & 0x3f) | 0x80; // RFC 4122 variant
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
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
 * Same normalization as the consultation list: pageNumber >= 1, pageSize
 * clamped 1–50. Default pageSize is 50 so one page covers a whole
 * conversation in most cases.
 */
export function resolveMessageQuery(query: MessageListQuery = {}): ResolvedMessageQuery {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 50))),
  };
}

const base = '/consultations';

export const chatApi = {
  /**
   * GET /consultations/{id}/messages — page-number list, ascending.
   * 404 when the consultation or the room does not exist.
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

  /** GET /consultations/{id}/messages/history — cursor history, newest first. */
  history(consultationId: string, query: ChatHistoryQuery = {}): Promise<ChatHistoryPage> {
    const limit = Math.min(MAX_HISTORY_LIMIT, Math.max(1, Math.floor(query.limit ?? HISTORY_LIMIT)));
    return apiFetch<ChatHistoryPage>(`${base}/${consultationId}/messages/history`, {
      query: query.before ? { before: query.before, limit } : { limit },
    });
  },

  /**
   * POST /consultations/{id}/messages — the REST send (hub down).
   * With a client `id`, that id is also the Idempotency-Key: a retry of
   * the same message replays the stored 201 (or, past the idempotency
   * window, is refused with 409 DUPLICATE_RESOURCE) — never a second
   * message. 409 CHAT_CLOSED when the room or the consultation is closed.
   */
  sendMessage(consultationId: string, request: SendChatMessageRequest): Promise<ChatMessageResponse> {
    const body = {
      messageContent: request.messageContent,
      attachmentFileId: request.attachmentFileId ?? null,
      messageType: request.messageType ?? null,
    };
    return apiFetch<ChatMessageResponse>(
      `${base}/${consultationId}/messages`,
      request.id
        ? { method: 'POST', body: { ...body, id: request.id }, idempotencyKey: request.id }
        : { method: 'POST', body },
    );
  },

  /** POST /consultations/{id}/messages/delivered — the other participant's messages reached this client. */
  markDelivered(consultationId: string, upToMessageId?: string | null): Promise<MessagesMarkedResponse> {
    return apiFetch<MessagesMarkedResponse>(`${base}/${consultationId}/messages/delivered`, {
      method: 'POST',
      body: { upToMessageId: upToMessageId ?? null },
    });
  },

  /** POST /consultations/{id}/messages/read — the other participant's messages were seen. */
  markRead(consultationId: string, upToMessageId?: string | null): Promise<MessagesMarkedResponse> {
    return apiFetch<MessagesMarkedResponse>(`${base}/${consultationId}/messages/read`, {
      method: 'POST',
      body: { upToMessageId: upToMessageId ?? null },
    });
  },

  /**
   * Ticket flow: request → PUT bytes → confirm. Returns the reference the
   * message carries. The upload alone creates no chat message.
   */
  async uploadAttachment(consultationId: string, file: File): Promise<AttachmentUploadResponse> {
    const ticket = await apiFetch<AttachmentUploadTicketResponse>(`${base}/${consultationId}/attachments/uploads`, {
      method: 'POST',
      body: { fileName: file.name, contentType: file.type, sizeBytes: file.size },
    });
    await putToUploadTicket(ticket.upload, file);
    const confirmed = await apiFetch<AttachmentResponse>(
      `${base}/${consultationId}/attachments/${ticket.upload.fileId}/confirm`,
      { method: 'POST' },
    );
    return {
      attachmentUrl: confirmed.attachmentUrl ?? ticket.attachmentUrl,
      fileId: ticket.upload.fileId,
      fileName: file.name,
      contentType: file.type,
      sizeBytes: file.size,
    };
  },

  /**
   * GET /consultations/{id}/attachments/{fileId} answers JSON with a
   * short-lived signed `links.url` once the file is `Ready`; the bytes
   * are then fetched from that link (no Authorization header).
   */
  async downloadAttachment(attachmentUrl: string): Promise<Blob> {
    const info = await apiFetch<AttachmentResponse>(toAttachmentApiPath(attachmentUrl));
    if (!info.links?.url) {
      throw new ApiError(409, 'Attachment is not ready yet.', { code: 'ATTACHMENT_NOT_READY' });
    }
    return fetchSignedLink(info.links.url);
  },
};
