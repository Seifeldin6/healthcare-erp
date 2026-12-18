import type { ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import BusinessOutlined from '@mui/icons-material/BusinessOutlined';
import GroupsOutlined from '@mui/icons-material/GroupsOutlined';
import PeopleOutlined from '@mui/icons-material/PeopleOutlined';
import { useTranslation } from 'react-i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { Readout } from '@/shared/components/Readout';
import { StatusIndicator, type IndicatorShape } from '@/shared/components/StatusBadge';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import type { StatusTone } from '@/shared/types/common';
import { useAdminDashboard } from '../hooks/useAdminDashboard';
import type { SubscriptionMetrics } from '../api/adminDashboardApi';

/**
 * The SuperAdmin dashboard — the platform overview at
 * `/app/admin/dashboard` (GET /api/admin/dashboard, no pagination, no
 * filters). SuperAdmin-only (registry: SUPERADMIN_ROLES).
 *
 * One work surface split into three columns by hairlines (no cards):
 * Organizations and Consultants each lead with their total as a readout,
 * then the four subscription statuses (shape-coded) and the 30-day expiry
 * count; Active users leads with the total, then one row per role. The
 * snapshot time (`generatedAtUtc`) sits above the columns — the numbers
 * are a point-in-time snapshot, not live.
 */
export function AdminDashboardPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const dashboard = useAdminDashboard();
  const data = dashboard.data;

  return (
    <Box>
      <PageHeader title={t('admin.dashboard.title')} subtitle={t('admin.dashboard.subtitle')} />
      {dashboard.isPending && <LoadingState minHeight={220} />}
      {dashboard.isError && <ErrorState onRetry={() => void dashboard.refetch()} />}
      {dashboard.isSuccess && data && (
        <Stack sx={{ gap: 2 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary', ...numericSx }}>
            {t('admin.dashboard.generatedAt', { date: formatDateTime(data.generatedAtUtc, language) })}
          </Typography>
          <Box
            sx={{
              display: 'grid',
              gridTemplateColumns: { xs: 'minmax(0,1fr)', md: 'repeat(3, minmax(0,1fr))' },
              borderTop: '1px solid',
              borderBottom: '1px solid',
              borderColor: 'divider',
              '& > section': { py: 2, px: { md: 3 } },
              '& > section:first-of-type': { paddingInlineStart: { md: 0 } },
              '& > section:last-of-type': { paddingInlineEnd: { md: 0 } },
              '& > section + section': {
                borderTop: { xs: '1px solid', md: 'none' },
                borderInlineStart: { md: '1px solid' },
                borderColor: 'divider',
              },
            }}
          >
            <SubscriptionGroup icon={<BusinessOutlined />} title={t('admin.dashboard.tenants')} metrics={data.tenants} />
            <SubscriptionGroup icon={<GroupsOutlined />} title={t('admin.dashboard.consultants')} metrics={data.consultants} />
            <Group icon={<PeopleOutlined />} title={t('admin.dashboard.users')} total={data.activeUsers.totalActive}>
              <CountRow label={t('admin.dashboard.superAdmins')} value={data.activeUsers.superAdmins} />
              <CountRow label={t('admin.dashboard.tenantAdmins')} value={data.activeUsers.tenantAdmins} />
              <CountRow label={t('admin.dashboard.doctors')} value={data.activeUsers.doctors} />
              <CountRow label={t('admin.dashboard.receptionists')} value={data.activeUsers.receptionists} />
              <CountRow label={t('admin.dashboard.nurses')} value={data.activeUsers.nurses} />
              <CountRow label={t('admin.dashboard.consultants')} value={data.activeUsers.consultants} />
              <CountRow label={t('admin.dashboard.patients')} value={data.activeUsers.patients} />
            </Group>
          </Box>
        </Stack>
      )}
    </Box>
  );
}

/** One column: an h2 with its icon, the total as a readout, then hairline-ruled count rows. */
function Group({ icon, title, total, children }: { icon: ReactNode; title: string; total: number; children: ReactNode }) {
  const { t } = useTranslation();
  return (
    <Box component="section" sx={{ minWidth: 0 }}>
      <Stack direction="row" sx={{ alignItems: 'center', gap: 1, mb: 1.5 }}>
        <Box aria-hidden sx={{ display: 'inline-flex', color: 'text.secondary', '& svg': { fontSize: 19 } }}>
          {icon}
        </Box>
        <Typography component="h2" sx={{ fontSize: 16, fontWeight: 600 }}>
          {title}
        </Typography>
      </Stack>
      <Readout label={t('admin.dashboard.total')} value={total} size="lg" />
      <Box component="dl" sx={{ m: 0, mt: 1.5, borderTop: '1px solid', borderColor: 'surface.line2' }}>
        {children}
      </Box>
    </Box>
  );
}

function SubscriptionGroup({ icon, title, metrics }: { icon: ReactNode; title: string; metrics: SubscriptionMetrics }) {
  const { t } = useTranslation();
  return (
    <Group icon={icon} title={title} total={metrics.total}>
      <CountRow label={t('admin.dashboard.active')} value={metrics.active} tone="success" shape="dot" />
      <CountRow label={t('admin.dashboard.pending')} value={metrics.pending} tone="warning" shape="diamond" />
      <CountRow label={t('admin.dashboard.suspended')} value={metrics.suspended} tone="error" shape="square" />
      <CountRow label={t('admin.dashboard.expired')} value={metrics.expired} tone="neutral" shape="ring" />
      <CountRow label={t('admin.dashboard.expiringSoon')} value={metrics.expiringWithin30Days} />
    </Group>
  );
}

function CountRow({ label, value, tone, shape }: { label: string; value: number; tone?: StatusTone; shape?: IndicatorShape }) {
  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'center',
        gap: 1.25,
        minHeight: 40,
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 'none' },
      }}
    >
      <Box component="dt" sx={{ flex: 1, minWidth: 0, display: 'flex', alignItems: 'center', gap: 1, fontSize: 13.5, color: 'text.secondary' }}>
        {tone && <StatusIndicator tone={tone} shape={shape} />}
        <span>{label}</span>
      </Box>
      <Box component="dd" sx={{ m: 0, ...numericSx, fontSize: 15, fontWeight: 600, color: 'text.primary', minWidth: tokens.readoutSize.sm, textAlign: 'end' }}>
        {value}
      </Box>
    </Box>
  );
}
