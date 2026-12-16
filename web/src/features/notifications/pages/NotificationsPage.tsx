import { useState } from 'react';
import { Box, Button, IconButton, Stack, Tooltip, Typography } from '@mui/material';
import CheckOutlined from '@mui/icons-material/CheckOutlined';
import DeleteOutlineRounded from '@mui/icons-material/DeleteOutlineRounded';
import DoneAllOutlined from '@mui/icons-material/DoneAllOutlined';
import NotificationsNoneOutlined from '@mui/icons-material/NotificationsNoneOutlined';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { Pager } from '@/shared/components/Pager';
import { StatusIndicator } from '@/shared/components/StatusBadge';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { formatDateTime } from '@/shared/utils/format';
import type { NotificationResponse } from '../api/notificationsApi';
import {
  useDeleteNotification,
  useMarkAllNotificationsRead,
  useMarkNotificationRead,
  useNotifications,
} from '../hooks/useNotifications';

const PAGE_SIZE = 20;

/**
 * Notifications list — newest first, with an All / Unread filter (kept in
 * the URL), mark-one-read, mark-all-read and delete (confirmed: a deleted
 * notification cannot be restored). Live `ReceiveNotification` events
 * refetch the list (see `useNotificationLiveUpdates` in AppShell), so a
 * notification that arrives while the page is open appears without a
 * manual refresh.
 *
 * One ruled list on the work surface, not a stack of cards: an unread
 * row carries a blue dot and a heavier title.
 */
export function NotificationsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const f = useUrlFilters({ unread: false as boolean });
  const unreadOnly = f.filters.unread;
  const [deleting, setDeleting] = useState<NotificationResponse | null>(null);

  const list = useNotifications({ pageNumber: page, pageSize: PAGE_SIZE, unreadOnly });
  const markRead = useMarkNotificationRead();
  const markAllRead = useMarkAllNotificationsRead();
  const deleteNotification = useDeleteNotification();

  const items = list.data?.items ?? [];
  const hasUnread = items.some((n) => !n.isRead);

  const showUnread = (next: boolean) => {
    f.setFilter('unread', next);
    setPage(1);
  };

  return (
    <>
      <PageHeader
        title={t('notifications.title')}
        subtitle={t('notifications.subtitle')}
        actions={
          <Button
            variant="outlined"
            startIcon={<DoneAllOutlined />}
            disabled={!hasUnread || markAllRead.isPending}
            onClick={() => markAllRead.mutate()}
          >
            {t('notifications.markAllRead')}
          </Button>
        }
      />
      <FilterBar direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
        <Stack direction="row" role="group" aria-label={t('uiTenant.notifications.show')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('notifications.all')} selected={!unreadOnly} onClick={() => showUnread(false)} />
          <FilterChip label={t('notifications.unreadOnly')} selected={unreadOnly} onClick={() => showUnread(true)} />
        </Stack>
      </FilterBar>

      {list.isLoading && <LoadingState minHeight={220} />}
      {list.isError && <ErrorState onRetry={() => void list.refetch()} />}
      {list.data && items.length === 0 && (
        <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
          <EmptyState
            icon={<NotificationsNoneOutlined />}
            title={t(unreadOnly ? 'notifications.emptyUnread' : 'notifications.empty')}
            description={t(unreadOnly ? 'uiTenant.notifications.emptyUnreadHint' : 'uiTenant.notifications.emptyHint')}
            action={unreadOnly ? <Button variant="outlined" onClick={() => showUnread(false)}>{t('uiTenant.notifications.showAll')}</Button> : undefined}
            minHeight={220}
          />
        </Box>
      )}
      {list.data && items.length > 0 && (
        <>
          <Box
            component="ul"
            aria-label={t('notifications.title')}
            sx={{
              m: 0, p: 0, listStyle: 'none', borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider',
              opacity: list.isFetching && !list.isLoading ? 0.7 : 1, transition: 'opacity .15s',
              '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
            }}
          >
            {items.map((n) => (
              <Box
                component="li"
                key={n.id}
                sx={{
                  display: 'flex', gap: 1.5, alignItems: 'flex-start', px: { xs: 0.5, sm: 1.5 }, py: 1.5,
                  '& + &': { borderTop: '1px solid', borderColor: 'surface.line2' },
                }}
              >
                <Box sx={{ width: 10, pt: '6px', flexShrink: 0, display: 'flex', justifyContent: 'center' }}>
                  {!n.isRead && <StatusIndicator tone="info" shape="dot" size={10} />}
                </Box>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
                    <Typography component="h2" dir="auto" sx={{ fontSize: 14, lineHeight: 1.45, fontWeight: n.isRead ? 500 : 600, color: 'text.primary' }}>
                      {n.title}
                    </Typography>
                    {!n.isRead && (
                      <Box component="span" sx={{ position: 'absolute', width: 1, height: 1, overflow: 'hidden', clip: 'rect(0 0 0 0)', whiteSpace: 'nowrap' }}>
                        {t('uiTenant.notifications.unread')}
                      </Box>
                    )}
                    <Box
                      component="span"
                      dir="ltr"
                      sx={{
                        display: 'inline-flex', alignItems: 'center', height: 20, px: '6px', borderRadius: tokens.radiusSm,
                        border: '1px solid', borderColor: 'divider', bgcolor: 'status.neutralTint', color: 'text.secondary',
                        fontSize: 11.5, whiteSpace: 'nowrap',
                      }}
                    >
                      {n.type}
                    </Box>
                  </Box>
                  <Typography variant="body2" dir="auto" sx={{ color: 'text.secondary', whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', mt: '2px' }}>
                    {n.message}
                  </Typography>
                  <Box sx={{ display: 'flex', columnGap: 2, rowGap: 0.25, flexWrap: 'wrap', mt: 0.5, fontSize: 12, color: 'text.secondary' }}>
                    <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(n.createdAtUtc, language)}</Box>
                    {n.isRead && n.readAtUtc && (
                      <span>
                        {t('uiTenant.notifications.readAt', { time: formatDateTime(n.readAtUtc, language) })}
                      </span>
                    )}
                  </Box>
                </Box>
                <Stack direction="row" sx={{ flexShrink: 0 }}>
                  {!n.isRead && (
                    <Tooltip title={t('notifications.markRead')}>
                      <span>
                        <IconButton
                          size="small"
                          aria-label={t('notifications.markRead')}
                          disabled={markRead.isPending}
                          onClick={() => markRead.mutate(n.id)}
                        >
                          <CheckOutlined fontSize="small" />
                        </IconButton>
                      </span>
                    </Tooltip>
                  )}
                  <Tooltip title={t('notifications.delete')}>
                    <span>
                      <IconButton
                        size="small"
                        aria-label={t('notifications.delete')}
                        disabled={deleteNotification.isPending}
                        onClick={() => setDeleting(n)}
                      >
                        <DeleteOutlineRounded fontSize="small" />
                      </IconButton>
                    </span>
                  </Tooltip>
                </Stack>
              </Box>
            ))}
          </Box>
          {list.data.totalPages > 1 && (
            <Box sx={{ mt: 1.5 }}>
              <Pager
                pageNumber={list.data.pageNumber}
                totalPages={list.data.totalPages}
                totalCount={list.data.totalCount}
                disabled={list.isFetching}
                onChange={setPage}
              />
            </Box>
          )}
        </>
      )}
      <ConfirmDialog
        open={deleting !== null}
        title={t('notifications.delete')}
        message={deleting ? t('uiTenant.notifications.deleteConfirm', { title: deleting.title }) : ''}
        confirmLabel={t('notifications.delete')}
        destructive
        loading={deleteNotification.isPending}
        onClose={() => !deleteNotification.isPending && setDeleting(null)}
        onConfirm={() => {
          if (!deleting) return;
          deleteNotification.mutate(deleting.id, { onSuccess: () => setDeleting(null) });
        }}
      />
    </>
  );
}
