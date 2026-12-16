import { useEffect } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { notificationKeys } from '../api/notificationsApi';
import { notificationSignalR } from '../api/notificationSignalR';

/**
 * Live notifications for the whole console session (called once, from
 * AppShell).
 *
 * A `ReceiveNotification` event invalidates every notifications query —
 * the list page and the unread-count badge refetch from REST, so the
 * live event can never desync them. The connection starts on mount
 * (the shell only renders for a logged-in user) and stops when the
 * shell unmounts, i.e. on logout.
 */
export function useNotificationLiveUpdates() {
  const queryClient = useQueryClient();

  useEffect(() => {
    const unsubscribe = notificationSignalR.subscribe((event) => {
      if (event.type === 'notification') {
        void queryClient.invalidateQueries({ queryKey: notificationKeys.all });
      }
    });
    return () => {
      unsubscribe();
    };
  }, [queryClient]);
}
