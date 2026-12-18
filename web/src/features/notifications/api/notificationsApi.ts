import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Notifications — REST half (repo backend 679a664,
 * `NotificationEndpoints.cs`, `GET /api/core/notifications`).
 *
 * The server pushes new notifications live on the `/hubs/notifications`
 * hub (`ReceiveNotification`, per-user group `user:{userId}`) — see
 * `notificationSignalR.ts`. REST is the list + the read/delete actions;
 * the hub only ever triggers a refetch, never carries list state.
 *
 * `NotificationResponse` field names are the backend record's (PascalCase
 * in C#, camelCase over the wire): `id, recipientUserId, type, title,
 * message, metadataJson, isRead, readAtUtc, createdAtUtc`.
 */
export interface NotificationResponse {
  id: string;
  recipientUserId: string;
  /** Server-side trigger, e.g. 'ConsultationConfirmed' — shown as-is, never mapped. */
  type: string;
  title: string;
  message: string;
  metadataJson: string | null;
  isRead: boolean;
  readAtUtc: string | null;
  createdAtUtc: string;
}

export interface UnreadCountResponse {
  unreadCount: number;
}

export interface MarkAllReadResponse {
  updatedCount: number;
}

export interface DeleteNotificationResponse {
  id: string;
  deleted: boolean;
}

export interface NotificationListQuery {
  pageNumber?: number;
  pageSize?: number;
  unreadOnly?: boolean;
}

export interface ResolvedNotificationQuery {
  pageNumber: number;
  pageSize: number;
  unreadOnly: boolean;
}

/**
 * Same normalization as the consultation list: pageNumber >= 1, pageSize
 * clamped 1–50. Default pageSize is 20 (the list pages' PAGE_SIZE).
 */
export function resolveNotificationQuery(query: NotificationListQuery = {}): ResolvedNotificationQuery {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
    unreadOnly: query.unreadOnly ?? false,
  };
}

/** Notification query keys — the live hub invalidates the `all` prefix. */
export const notificationKeys = {
  all: ['notifications'],
  list: (query: ResolvedNotificationQuery) => ['notifications', 'list', query],
  unreadCount: ['notifications', 'unread-count'],
} as const;

const base = '/core/notifications';

export const notificationsApi = {
  /**
   * GET /core/notifications — newest first (`CreatedAtUtc` DESC).
   * `unreadOnly` filters server-side; `items` is nullable — treat null
   * as an empty list (same rule as the chat history).
   */
  listNotifications(
    query: NotificationListQuery = {},
  ): Promise<PagedResult<NotificationResponse>> {
    const { pageNumber, pageSize, unreadOnly } = resolveNotificationQuery(query);
    return apiFetch<PagedResult<NotificationResponse>>(base, {
      query: { pageNumber, pageSize, unreadOnly },
    });
  },

  /** GET /core/notifications/unread-count — `{ unreadCount }`. */
  getUnreadCount(): Promise<UnreadCountResponse> {
    return apiFetch<UnreadCountResponse>(`${base}/unread-count`);
  },

  /**
   * PATCH /core/notifications/{id}/read — returns the updated
   * notification. 404 `NOTIFICATION_NOT_FOUND` when the id is gone
   * (deleted from another device, or never yours).
   */
  markRead(id: string): Promise<NotificationResponse> {
    return apiFetch<NotificationResponse>(`${base}/${id}/read`, { method: 'PATCH' });
  },

  /** PATCH /core/notifications/read-all — returns `{ updatedCount }`. */
  markAllRead(): Promise<MarkAllReadResponse> {
    return apiFetch<MarkAllReadResponse>(`${base}/read-all`, { method: 'PATCH' });
  },

  /**
   * DELETE /core/notifications/{id} — returns `{ id, deleted }`.
   * 404 `NOTIFICATION_NOT_FOUND` when already deleted.
   */
  deleteNotification(id: string): Promise<DeleteNotificationResponse> {
    return apiFetch<DeleteNotificationResponse>(`${base}/${id}`, { method: 'DELETE' });
  },
};
