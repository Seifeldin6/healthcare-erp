import { useMemo, useState } from 'react';
import { Alert, Box, Button, Stack, TextField, Typography } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useAdminTenants } from '../hooks/useAdminTenants';
import { useUpdateAdminUserStatus } from '../hooks/useAdminUsers';
import { CreateUserDialog } from '../components/CreateUserDialog';
import { CONSOLE_LIMITS, adminConsoleApi, adminConsoleKeys, type SubscriberRow } from '../api/adminConsoleApi';
import type { AdminUserResponse } from '../api/adminUserApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** The account a status change is about to be applied to. */
interface StatusTarget {
  userId: string;
  name: string | null;
  activate: boolean;
}

/**
 * SuperAdmin users: create staff accounts in a tenant (POST
 * /api/admin/users) and activate/deactivate accounts (PATCH
 * /api/admin/users/{userId}/status). SuperAdmin-only (registry:
 * SUPERADMIN_ROLES; backend policy "SuperAdmin").
 *
 * The backend has no users list or lookup for SuperAdmin (no GET
 * /api/admin/users; GET /api/tenant/staff is TenantAdmin-only and
 * scoped to the caller's own tenant; the console tenant detail only
 * returns staff counts). So accounts are reached through what the
 * backend does offer:
 * - consultant accounts, listed by GET /api/admin/console/subscribers
 *   ?type=Consultant (the row id is the consultant's user id);
 * - accounts created on this page (the 201 AdminUserResponse);
 * - any account by its ID (e.g. from the audit history).
 * Super admins have their own page (GET /api/admin/superadmins).
 */
export function UsersPage() {
  const { t } = useTranslation();
  const { profile } = useAccess();
  const [createOpen, setCreateOpen] = useState(false);
  const [created, setCreated] = useState<AdminUserResponse[]>([]);
  const [target, setTarget] = useState<StatusTarget | null>(null);
  const [lastResult, setLastResult] = useState<AdminUserResponse | null>(null);

  const tenantsQuery = useAdminTenants({ pageNumber: 1, pageSize: 50 });
  const tenants = useMemo(() => tenantsQuery.data?.items ?? [], [tenantsQuery.data]);

  const updateStatus = useUpdateAdminUserStatus((user) => {
    setTarget(null);
    setLastResult(user);
    setCreated((list) => list.map((u) => (u.id === user.id ? user : u)));
  });

  const ownId = profile?.userId ?? null;
  const askStatus = (userId: string, name: string | null, activate: boolean) => setTarget({ userId, name, activate });

  return (
    <Box>
      <PageHeader
        title={t('admin.users.title')}
        subtitle={t('admin.users.subtitle')}
        actions={
          <Button variant="contained" onClick={() => setCreateOpen(true)}>
            {t('admin.users.create')}
          </Button>
        }
      />
      <ConsoleSurface>
        <Alert severity="info">
          <Typography sx={{ fontWeight: 600 }}>{t('ownerConsole.users.noListTitle')}</Typography>
          <Typography variant="body2">{t('ownerConsole.users.noListBody')}</Typography>
        </Alert>

        <StatusById ownId={ownId} lastResult={lastResult} onAsk={askStatus} />

        {created.length > 0 && <CreatedAccounts users={created} ownId={ownId} onAsk={askStatus} />}

        <ConsultantAccounts onAsk={askStatus} />
      </ConsoleSurface>

      <CreateUserDialog
        open={createOpen}
        tenants={tenants}
        onClose={() => setCreateOpen(false)}
        onCreated={(user) => setCreated((list) => [user, ...list.filter((u) => u.id !== user.id)])}
      />
      <ReasonDialog
        key={target ? `${target.userId}-${String(target.activate)}` : 'none'}
        open={Boolean(target)}
        title={`${t(target?.activate ? 'ownerConsole.users.activateTitle' : 'ownerConsole.users.deactivateTitle')}${target?.name ? ` — ${target.name}` : ''}`}
        label={t('ownerConsole.common.reasonOptional')}
        hint={t(target?.activate ? 'ownerConsole.users.activateHint' : 'ownerConsole.users.deactivateHint')}
        required={false}
        destructive={!target?.activate}
        confirmLabel={t(target?.activate ? 'ownerConsole.users.activate' : 'ownerConsole.users.deactivate')}
        maxLength={CONSOLE_LIMITS.reasonMax}
        loading={updateStatus.isPending}
        onClose={() => !updateStatus.isPending && setTarget(null)}
        onConfirm={(reason) =>
          target && updateStatus.mutate({ userId: target.userId, request: { isActive: target.activate, reason: reason.trim() || null } })
        }
      />
    </Box>
  );
}

const sameId = (a: string, b: string | null) => b !== null && a.toLowerCase() === b.toLowerCase();

type AskStatus = (userId: string, name: string | null, activate: boolean) => void;

/** Any account by its ID — the only way to reach organization staff, since the backend cannot list them for SuperAdmin. */
function StatusById({ ownId, lastResult, onAsk }: { ownId: string | null; lastResult: AdminUserResponse | null; onAsk: AskStatus }) {
  const { t } = useTranslation();
  const [userId, setUserId] = useState('');
  const id = userId.trim();
  const valid = GUID.test(id);
  const isSelf = valid && sameId(id, ownId);
  return (
    <ConsoleSection title={t('ownerConsole.users.statusTitle')} hint={t('ownerConsole.users.statusHint')} testId="users-status-by-id">
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ alignItems: { sm: 'flex-start' } }}>
          <TextField
            size="small"
            label={t('ownerConsole.users.userId')}
            value={userId}
            onChange={(e) => setUserId(e.target.value.slice(0, 64))}
            error={id.length > 0 && !valid}
            helperText={id.length > 0 && !valid ? t('ownerConsole.users.invalidId') : isSelf ? t('ownerConsole.users.selfBlocked') : ' '}
            slotProps={{ htmlInput: { dir: 'ltr', spellCheck: false, autoComplete: 'off' } }}
            sx={{ minWidth: { sm: 380 } }}
          />
          <Button variant="outlined" disabled={!valid} onClick={() => onAsk(id, null, true)} sx={{ mt: { sm: '24px !important' }, height: 40 }}>{t('ownerConsole.users.activate')}</Button>
          <Button variant="outlined" color="error" disabled={!valid || isSelf} onClick={() => onAsk(id, null, false)} sx={{ mt: { sm: '24px !important' }, height: 40 }}>
            {t('ownerConsole.users.deactivate')}
          </Button>
        </Stack>
        {lastResult && <AccountSummary user={lastResult} />}
    </ConsoleSection>
  );
}

function AccountSummary({ user }: { user: AdminUserResponse }) {
  const { t } = useTranslation();
  const hidden = user.role === 'Patient' && user.fullName === null;
  return (
    <Box sx={{ mt: 1.5, pt: 1.5, borderTop: '1px solid', borderColor: 'surface.line2' }}>
      <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('ownerConsole.users.lastResult')}</Typography>
      <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', mt: 0.5 }}>
        <Typography variant="body2" sx={{ fontWeight: 600 }} dir="auto">
          {hidden ? t('ownerConsole.users.patientHidden') : (user.fullName ?? '—')}
        </Typography>
        <StatusBadge tone="neutral" indicator="none" label={t(`tenantAdmin.roles.${user.role}`, { defaultValue: user.role })} />
        <StatusBadge
          tone={user.isActive ? 'success' : 'neutral'}
          indicator={toneIndicator[user.isActive ? 'success' : 'neutral']}
          label={user.isActive ? t('ownerConsole.users.enabled') : t('ownerConsole.users.disabled')}
        />
      </Stack>
      {!hidden && user.email && <Typography variant="body2" dir="ltr" sx={{ textAlign: 'start' }}>{user.email}</Typography>}
      <Typography variant="caption" dir="ltr" sx={{ color: 'text.secondary', display: 'block', textAlign: 'start', fontVariantNumeric: 'tabular-nums' }}>{user.id}</Typography>
    </Box>
  );
}

function CreatedAccounts({ users, ownId, onAsk }: { users: AdminUserResponse[]; ownId: string | null; onAsk: AskStatus }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const cols: Column<AdminUserResponse>[] = [
    { id: 'name', header: t('ownerConsole.common.name'), render: (u) => <Typography variant="body2" sx={{ fontWeight: 600 }} dir="auto">{u.fullName ?? '—'}</Typography> },
    { id: 'email', header: t('ownerConsole.common.email'), render: (u) => <span dir="ltr">{u.email ?? '—'}</span> },
    { id: 'role', header: t('ownerConsole.users.role'), render: (u) => t(`tenantAdmin.roles.${u.role}`, { defaultValue: u.role }) },
    { id: 'created', header: t('ownerConsole.common.created'), nowrap: true, numeric: true, render: (u) => formatDateTime(u.createdAtUtc, language) },
    { id: 'signIn', header: t('ownerConsole.users.signIn'), render: (u) => <AccountBadge active={u.isActive} /> },
    {
      id: 'act', header: '', align: 'end',
      // Deactivating your own account is refused by the backend (409 CANNOT_DEACTIVATE_SELF).
      render: (u) => <StatusAction active={u.isActive} disabled={u.isActive && sameId(u.id, ownId)} onClick={() => onAsk(u.id, u.fullName, !u.isActive)} />,
    },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.users.createdTitle')} hint={t('ownerConsole.users.createdHint')}>
      <DataTable columns={cols} rows={users} getRowId={(u) => u.id} />
    </ConsoleSection>
  );
}

/** Consultant sign-in accounts from the owner console's subscriber list (the row id is the consultant's user id). */
function ConsultantAccounts({ onAsk }: { onAsk: AskStatus }) {
  const { t } = useTranslation();
  const urlFilters = useUrlFilters({ q: '' });
  const search = urlFilters.filters.q;
  const [page, setPage] = useState(1);
  const query = { type: 'Consultant' as const, search: search.trim() || undefined, sort: '-createdAt', pageNumber: page, pageSize: 20 };
  const q = useQuery({
    queryKey: adminConsoleKeys.subscribers(query),
    queryFn: () => adminConsoleApi.subscribers(query),
    placeholderData: keepPreviousData,
  });
  const cols: Column<SubscriberRow>[] = [
    { id: 'name', header: t('ownerConsole.common.name'), render: (r) => <Typography variant="body2" sx={{ fontWeight: 600 }} dir="auto">{r.name || '—'}</Typography> },
    { id: 'email', header: t('ownerConsole.common.email'), render: (r) => <span dir="ltr">{r.contactEmail ?? '—'}</span> },
    { id: 'phone', header: t('ownerConsole.common.phone'), nowrap: true, render: (r) => <span dir="ltr">{r.contactPhone ?? '—'}</span> },
    { id: 'signIn', header: t('ownerConsole.users.signIn'), render: (r) => <AccountBadge active={r.isActive} /> },
    { id: 'act', header: '', align: 'end', render: (r) => <StatusAction active={r.isActive} onClick={() => onAsk(r.id, r.name || null, !r.isActive)} /> },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.users.consultantsTitle')} hint={t('ownerConsole.users.consultantsHint')}>
      <FilterBar direction="row" onClear={() => { urlFilters.clear(); setPage(1); }} canClear={urlFilters.activeCount > 0}>
        <TextField
          size="small"
          label={t('ownerConsole.users.search')}
          value={search}
          onChange={(e) => { urlFilters.setFilter('q', e.target.value.slice(0, CONSOLE_LIMITS.searchMax)); setPage(1); }}
          sx={{ minWidth: 260 }}
          slotProps={{ htmlInput: { dir: 'auto', type: 'search', autoComplete: 'off' } }}
        />
      </FilterBar>
      <DataTable
        columns={cols}
        rows={q.data?.items ?? undefined}
        getRowId={(r) => r.id}
        loading={q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
        emptyTitle={t('ownerConsole.users.emptyConsultants')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined}
      />
    </ConsoleSection>
  );
}

function AccountBadge({ active }: { active: boolean }) {
  const { t } = useTranslation();
  return <StatusBadge tone={active ? 'success' : 'neutral'} indicator={active ? 'dot' : 'ring'} label={active ? t('ownerConsole.users.enabled') : t('ownerConsole.users.disabled')} />;
}

function StatusAction({ active, disabled, onClick }: { active: boolean; disabled?: boolean; onClick: () => void }) {
  const { t } = useTranslation();
  return (
    <Button size="small" color={active ? 'error' : 'primary'} disabled={disabled} onClick={onClick}>
      {active ? t('ownerConsole.users.deactivate') : t('ownerConsole.users.activate')}
    </Button>
  );
}
