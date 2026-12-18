import { Badge, IconButton, Tooltip } from '@mui/material';
import NotificationsOutlined from '@mui/icons-material/NotificationsOutlined';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { numericSx } from '@/shared/theme/theme';
import { useUnreadCount } from '../hooks/useNotifications';

/**
 * Navbar bell — the unread-count badge (hidden at zero) opens the
 * notifications page. The count comes from REST
 * (`GET /core/notifications/unread-count`) and is refetched whenever
 * the live hub delivers a `ReceiveNotification` (see
 * `useNotificationLiveUpdates`, started in AppShell). A failed count
 * load hides the badge instead of alarming the user — the page itself
 * still shows its own error state.
 *
 * Top-bar look: a plain 36px icon button like the other chrome controls;
 * the count is the one alarm-red element in the bar, in tabular figures.
 */
export function NotificationBell() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const unread = useUnreadCount();
  const count = unread.isSuccess ? unread.data.unreadCount : 0;
  // The accessible name carries the count, so screen readers hear it without the visual badge.
  const label = count > 0 ? t('uiPlatform.bell.unread', { count }) : t('notifications.title');

  return (
    <Tooltip title={t('notifications.title')}>
      <IconButton color="inherit" aria-label={label} onClick={() => navigate('/app/notifications')} sx={{ width: 36, height: 36 }}>
        <Badge
          badgeContent={count}
          max={99}
          color="error"
          invisible={count === 0}
          sx={{ '& .MuiBadge-badge': { ...numericSx, bgcolor: 'status.alarm', fontSize: 11, fontWeight: 600, minWidth: 18, height: 18, px: '5px' } }}
        >
          <NotificationsOutlined />
        </Badge>
      </IconButton>
    </Tooltip>
  );
}
