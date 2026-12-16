import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import {
  notificationKeys,
  notificationsApi,
  resolveNotificationQuery,
  type NotificationListQuery,
} from '../api/notificationsApi';

/** Unread-count badge — one tiny query, refetched on live events (see useNotificationLiveUpdates). */
export function useUnreadCount() {
  return useQuery({
    queryKey: notificationKeys.unreadCount,
    queryFn: () => notificationsApi.getUnreadCount(),
  });
}

/** One page of the notifications list (newest first). */
export function useNotifications(query: NotificationListQuery) {
  const resolved = resolveNotificationQuery(query);
  return useQuery({
    queryKey: notificationKeys.list(resolved),
    queryFn: () => notificationsApi.listNotifications(resolved),
  });
}

function useInvalidateNotifications() {
  const queryClient = useQueryClient();
  return () => {
    void queryClient.invalidateQueries({ queryKey: notificationKeys.all });
  };
}

/**
 * Mark one notification read. A 404 means it was already deleted
 * (another device) — still invalidate, so the list drops the stale row.
 */
export function useMarkNotificationRead() {
  const invalidate = useInvalidateNotifications();
  return useMutation({
    mutationFn: (id: string) => notificationsApi.markRead(id),
    onSuccess: () => invalidate(),
    onError: (e) => {
      if (e instanceof ApiError && e.status === 404) invalidate();
    },
  });
}

/** Mark all read — the toast shows only on success; the list refreshes either way. */
export function useMarkAllNotificationsRead() {
  const invalidate = useInvalidateNotifications();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: () => notificationsApi.markAllRead(),
    onSuccess: () => {
      invalidate();
      notify(t('notifications.markedAllRead'));
    },
    onError: (e) => notify(e instanceof Error ? e.message : t('errors.generic'), 'error'),
  });
}

/** Delete one notification — the row disappears on success, with a toast. */
export function useDeleteNotification() {
  const invalidate = useInvalidateNotifications();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (id: string) => notificationsApi.deleteNotification(id),
    onSuccess: () => {
      invalidate();
      notify(t('notifications.deleted'));
    },
    onError: (e) => {
      if (e instanceof ApiError && e.status === 404) {
        // Already gone (another device) — drop the stale row silently.
        invalidate();
        return;
      }
      notify(e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
