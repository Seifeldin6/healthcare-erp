import { useMemo, useState } from 'react';
import { Alert, Box, Button, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate } from '@/shared/utils/format';
import { Pager } from '@/shared/components/Pager';
import type { AdminUserResponse } from '../api/adminSuperadminApi';
import {
  superadminStatusErrorKey,
  useAdminSuperadmins,
  useUpdateSuperadminStatus,
} from '../hooks/useAdminSuperadmins';
import { CreateSuperadminDialog } from '../components/CreateSuperadminDialog';
import { PersonCell } from '@/shared/components/PersonCell';
import { toneIndicator } from '../components/toneIndicator';

const PAGE_SIZE = 20;

interface PendingStatusChange {
  user: AdminUserResponse;
  isActive: boolean;
}

/**
 * Account status label. The `admin.superadmins.*` keys carry no
 * status label, so the active label reuses `admin.dashboard.active`
 * ('نشط' / 'Active') and the inactive label reuses the profile
 * subscription's `inactive` ('غير فعّال' / 'Inactive') — both existing
 * keys, no new locale key. If a dedicated
 * `admin.superadmins.status.inactive` key is ever added, this is the
 * one line to change.
 */
function superadminStatusLabel(isActive: boolean, t: TFunction): string {
  return isActive ? t('admin.dashboard.active') : t('consultation.profile.subscription.inactive');
}

/**
 * SuperAdmin accounts — the platform's SuperAdmins (GET
 * /api/admin/superadmins, newest first). SuperAdmin-only (registry:
 * SUPERADMIN_ROLES). Mirrors AdminHistoryPage's list pattern
 * (PageHeader, shared DataTable, LoadingState / ErrorState, prev/next
 * pagination with the `consultation.list.*` keys, mobile renderCard).
 *
 * Per-row activate / deactivate goes through the shared ConfirmDialog
 * and PATCHes `/api/admin/superadmins/{userId}/status`. The backend
 * guards deactivation only: 409 CANNOT_DEACTIVATE_SELF (own account)
 * and 409 LAST_SUPERADMIN_PROTECTED (the last active one) map to
 * friendly messages; 404 USER_NOT_FOUND means the account is gone
 * (the list refreshes and drops the stale row).
 */
export function SuperadminsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [pageNumber, setPageNumber] = useState(1);
  const [createOpen, setCreateOpen] = useState(false);
  const [createdName, setCreatedName] = useState<string | null>(null);
  const [pendingChange, setPendingChange] = useState<PendingStatusChange | null>(null);

  const query = useAdminSuperadmins({ pageNumber, pageSize: PAGE_SIZE });
  const statusChange = useUpdateSuperadminStatus();

  const items = useMemo(() => query.data?.items ?? [], [query.data]);
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;

  const statusErrorText = statusChange.isError
    ? (() => {
        const key = superadminStatusErrorKey(statusChange.error);
        return key ? t(key) : statusChange.error.message;
      })()
    : null;

  const openCreate = () => {
    setCreatedName(null);
    setCreateOpen(true);
  };

  const openStatusChange = (user: AdminUserResponse) => {
    statusChange.reset();
    setPendingChange({ user, isActive: !user.isActive });
  };

  const confirmStatusChange = () => {
    if (!pendingChange) return;
    const { user, isActive } = pendingChange;
    // Close first (AvailabilityPage pattern): the success / error alert
    // lives on the page, and must be visible — not hidden behind the modal.
    setPendingChange(null);
    statusChange.mutate({ userId: user.id, request: { isActive, reason: null } });
  };

  const statusButton = (user: AdminUserResponse) => (
    <Button
      variant="outlined"
      size="small"
      color={user.isActive ? 'error' : 'primary'}
      disabled={statusChange.isPending && statusChange.variables?.userId === user.id}
      onClick={() => openStatusChange(user)}
    >
      {user.isActive ? t('admin.superadmins.deactivate') : t('admin.superadmins.activate')}
    </Button>
  );

  const columns: Column<AdminUserResponse>[] = [
    {
      id: 'name',
      header: t('admin.superadmins.columns.name'),
      render: (u) => (
        <PersonCell name={u.fullName}>
          <Stack spacing={0.25}>
            <Typography sx={{ fontWeight: 600 }}>{u.fullName ?? '—'}</Typography>
            <Typography variant="body2" dir="ltr" sx={{ fontSize: 12.5, color: 'text.secondary', textAlign: 'start', overflowWrap: 'anywhere' }}>
              {u.email}
            </Typography>
          </Stack>
        </PersonCell>
      ),
      sortValue: (u) => u.fullName ?? '',
    },
    {
      id: 'phone',
      header: t('admin.superadmins.columns.phone'),
      render: (u) => (
        <Box component="span" dir="ltr" sx={{ fontVariantNumeric: 'tabular-nums' }}>
          {u.phoneNumber}
        </Box>
      ),
      nowrap: true,
    },
    {
      id: 'status',
      header: t('admin.superadmins.columns.status'),
      render: (u) => (
        <StatusBadge
          tone={u.isActive ? 'success' : 'neutral'}
          indicator={toneIndicator[u.isActive ? 'success' : 'neutral']}
          label={superadminStatusLabel(u.isActive, t)}
        />
      ),
    },
    {
      id: 'created',
      header: t('admin.superadmins.columns.created'),
      render: (u) => formatDate(u.createdAtUtc, language),
      sortValue: (u) => u.createdAtUtc,
      nowrap: true,
      numeric: true,
    },
    {
      id: 'actions',
      header: '',
      render: (u) => statusButton(u),
      align: 'end',
    },
  ];

  const pagination = query.isSuccess && totalPages > 0 && (
    <Pager pageNumber={pageNumber} totalPages={totalPages} totalCount={totalCount} disabled={query.isFetching} onChange={setPageNumber} />
  );

  return (
    <Box>
      <PageHeader
        title={t('admin.superadmins.title')}
        subtitle={t('admin.superadmins.subtitle')}
        actions={
          <Button variant="contained" startIcon={<PersonAddOutlined />} onClick={openCreate}>
            {t('admin.superadmins.create')}
          </Button>
        }
      />
      {createdName && (
        <Alert severity="success" sx={{ mb: 2 }}>
          {t('admin.superadmins.success', { name: createdName })}
        </Alert>
      )}
      {statusChange.isSuccess && (
        <Alert severity="success" sx={{ mb: 2 }}>
          {t('admin.superadmins.statusChanged')}
        </Alert>
      )}
      {statusErrorText && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {statusErrorText}
        </Alert>
      )}
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && <ErrorState onRetry={() => void query.refetch()} />}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(u) => u.id}
            fetching={query.isFetching}
            caption={t('admin.superadmins.title')}
            emptyTitle={t('admin.superadmins.emptyTitle')}
            emptyDescription={t('admin.superadmins.emptyBody')}
            renderCard={(u) => (
              <Stack spacing={0.5}>
                <Typography sx={{ fontWeight: 600 }}>{u.fullName ?? '—'}</Typography>
                <Typography variant="body2" dir="ltr" sx={{ color: 'text.secondary', textAlign: 'start', overflowWrap: 'anywhere' }}>
                  {u.email}
                </Typography>
                <Typography variant="body2" dir="ltr" sx={{ color: 'text.secondary', textAlign: 'start', fontVariantNumeric: 'tabular-nums' }}>
                  {u.phoneNumber}
                </Typography>
                <Box>
                  <StatusBadge
                    tone={u.isActive ? 'success' : 'neutral'}
                    indicator={toneIndicator[u.isActive ? 'success' : 'neutral']}
                    label={superadminStatusLabel(u.isActive, t)}
                  />
                </Box>
                <Typography variant="body2" sx={{ color: 'text.secondary', fontVariantNumeric: 'tabular-nums' }}>
                  {formatDate(u.createdAtUtc, language)}
                </Typography>
                <Box sx={{ pt: 0.5 }}>{statusButton(u)}</Box>
              </Stack>
            )}
          />
          {items.length > 0 && pagination}
        </>
      )}
      <CreateSuperadminDialog
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        onCreated={(user) => {
          setCreateOpen(false);
          setCreatedName(user.fullName ?? user.email);
        }}
      />
      <ConfirmDialog
        open={pendingChange !== null}
        title={t(
          pendingChange?.isActive ? 'admin.superadmins.activate' : 'admin.superadmins.deactivate',
        )}
        message={pendingChange ? `${pendingChange.user.fullName} — ${pendingChange.user.email}` : ''}
        confirmLabel={t(
          pendingChange?.isActive ? 'admin.superadmins.activate' : 'admin.superadmins.deactivate',
        )}
        destructive={pendingChange?.isActive === false}
        loading={statusChange.isPending}
        onClose={() => setPendingChange(null)}
        onConfirm={confirmStatusChange}
      />
    </Box>
  );
}
