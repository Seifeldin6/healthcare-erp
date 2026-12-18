import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Stack, Switch, Tab, Tabs, TextField,
  Typography, useMediaQuery,
} from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { ErrorState } from '@/shared/components/ErrorState';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useBranches } from '@/features/session/hooks/useBranches';
import type { SessionResponse } from '@/features/session/api/sessionApi';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import { tenantAdminApi, tenantAdminKeys, type BranchActivityItem, type StaffLegalStatusResponse } from '../api/tenantAdminApi';

/** SessionEndpoints.MaxReportDays: the backend refuses a longer range with INVALID_DATE_RANGE. */
const MAX_REPORT_DAYS = 366;
const DAY_MS = 86_400_000;
const PAGE_SIZE = 20;

type StaffTab = 'activity' | 'legal';

const pad = (n: number) => String(n).padStart(2, '0');
const toInputDate = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;

/** 'yyyy-mm-dd' → local midnight of that day (offsetDays moves it), or null when the value is not a full date. */
function localDay(value: string, offsetDays = 0): Date | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!m) return null;
  const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]) + offsetDays);
  return Number.isNaN(d.getTime()) ? null : d;
}

/** Signed-in seconds as h:mm. */
function formatDuration(seconds: number): string {
  const total = Math.max(0, Math.floor(seconds / 60));
  return `${Math.floor(total / 60)}:${pad(total % 60)}`;
}

/**
 * Staff sign-ins & compliance (TenantAdmin): per-branch activity from
 * GET /tenant/reports/branch-activity with a per-user sessions dialog
 * (remote sign-out), and the staff legal-acceptance status from
 * GET /tenant/staff/legal-status. The tab and the activity filters
 * (from, to, branchId) live in the URL.
 */
export function StaffActivityPage() {
  const { t } = useTranslation();
  const { role } = useAccess();
  const isAdmin = role === 'TenantAdmin';
  const f = useUrlFilters({ tab: 'activity' });
  const tab: StaffTab = f.filters.tab === 'legal' ? 'legal' : 'activity';

  const tabs = isAdmin ? (
    <Tabs value={tab} onChange={(_, v: StaffTab) => f.setFilter('tab', v)} variant="scrollable" allowScrollButtonsMobile aria-label={t('tenantAdmin.staff.title')}>
      <Tab value="activity" id="staff-tab-activity" aria-controls="staff-panel" label={t('tenantAdmin.staff.activity')} />
      <Tab value="legal" id="staff-tab-legal" aria-controls="staff-panel" label={t('tenantAdmin.staff.legal')} />
    </Tabs>
  ) : undefined;

  return (
    <Box>
      <PageHeader title={t('tenantAdmin.staff.title')} subtitle={t('tenantAdmin.staff.subtitle')} tabs={tabs} />
      {!isAdmin ? (
        <Alert severity="warning">{t('ui.errors.forbidden')}</Alert>
      ) : (
        <Box id="staff-panel" role="tabpanel" aria-labelledby={`staff-tab-${tab}`}>
          {tab === 'activity' ? <BranchActivityTab /> : <LegalStatusTab />}
        </Box>
      )}
    </Box>
  );
}

const defaultFrom = () => { const d = new Date(); d.setDate(d.getDate() - 6); return toInputDate(d); };

function BranchActivityTab() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const branches = useBranches();
  // Calendar arithmetic (not "now minus 6×24h") so a DST change never shifts the default by a day.
  const [defaults] = useState(() => ({ from: defaultFrom(), to: toInputDate(new Date()), branchId: '' }));
  const f = useUrlFilters(defaults);
  const { from, to, branchId } = f.filters;
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<BranchActivityItem | null>(null);

  const setFilter = (patch: Partial<typeof defaults>) => {
    f.setFilters(patch);
    setPage(1);
  };
  const clearFilters = () => {
    f.clear();
    setPage(1);
  };

  // The range covers whole local days: from the start of "from" to the end of "to".
  const start = localDay(from);
  const end = localDay(to, 1);
  const rangeValid = Boolean(start && end && end.getTime() > start.getTime() && end.getTime() - start.getTime() <= MAX_REPORT_DAYS * DAY_MS);
  const query = {
    from: start?.toISOString() ?? '', to: end?.toISOString() ?? '', branchId: branchId || undefined, pageNumber: page, pageSize: PAGE_SIZE,
  };
  const q = useQuery({
    queryKey: tenantAdminKeys.branchActivity(query), queryFn: () => tenantAdminApi.branchActivity(query),
    enabled: rangeValid, placeholderData: keepPreviousData,
  });
  const rows = q.data?.rows;

  const roleLabel = (r: string) => t(`tenantAdmin.roles.${r}`, { defaultValue: r });
  const dateTime = (v: string | null) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(v, language)}</Box>;
  const openCount = (r: BranchActivityItem) => (r.openSessions > 0 ? (
    <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: '6px', color: 'status.ok', fontWeight: 600 }}>
      <StatusIndicator tone="success" size={8} />
      {r.openSessions}
    </Box>
  ) : <Box component="span" sx={{ color: 'text.secondary' }}>0</Box>);

  const cols: Column<BranchActivityItem>[] = [
    {
      id: 'name', header: t('tenantAdmin.common.name'),
      render: (r) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{r.fullName}</Typography>,
    },
    { id: 'role', header: t('tenantAdmin.common.role'), render: (r) => roleLabel(r.role) },
    { id: 'sessions', header: t('tenantAdmin.staff.sessions'), numeric: true, render: (r) => r.sessions },
    { id: 'open', header: t('tenantAdmin.staff.openSessions'), numeric: true, render: openCount },
    { id: 'first', header: t('tenantAdmin.staff.firstSignIn'), nowrap: true, render: (r) => dateTime(r.firstSignInAtUtc) },
    { id: 'last', header: t('tenantAdmin.staff.lastSignOut'), nowrap: true, render: (r) => dateTime(r.lastSignOutAtUtc) },
    {
      id: 'time', header: t('tenantAdmin.staff.timeSignedIn'), numeric: true, nowrap: true,
      render: (r) => <Box component="span" dir="ltr" sx={{ fontWeight: 600 }}>{formatDuration(r.signedInSeconds)}</Box>,
    },
    {
      id: 'act', header: '', align: 'end',
      render: (r) => <Button size="small" onClick={() => setSelected(r)}>{t('tenantAdmin.staff.viewSessions')}</Button>,
    },
  ];

  const renderCard = (r: BranchActivityItem) => (
    <Stack spacing={1}>
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', gap: 1 }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{r.fullName}</Typography>
          <Typography variant="caption" sx={{ color: 'text.secondary' }}>{roleLabel(r.role)}</Typography>
        </Box>
        <Button size="small" variant="outlined" onClick={() => setSelected(r)}>{t('tenantAdmin.staff.viewSessions')}</Button>
      </Stack>
      <Box sx={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 1 }}>
        <Field label={t('tenantAdmin.staff.sessions')} value={<Box component="span" sx={numericSx}>{r.sessions}</Box>} />
        <Field label={t('tenantAdmin.staff.openSessions')} value={<Box component="span" sx={numericSx}>{openCount(r)}</Box>} />
        <Field label={t('tenantAdmin.staff.timeSignedIn')} value={<Box component="span" dir="ltr" sx={numericSx}>{formatDuration(r.signedInSeconds)}</Box>} />
        <Field label={t('tenantAdmin.staff.firstSignIn')} value={dateTime(r.firstSignInAtUtc)} />
        <Field label={t('tenantAdmin.staff.lastSignOut')} value={dateTime(r.lastSignOutAtUtc)} />
      </Box>
    </Stack>
  );

  const filtered = !f.isDefault;
  const footer = rows && (rows.items?.length || page > 1) ? (
    <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
      {q.data && (rows.items?.length ?? 0) > 0 && (
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
          {t('tenantAdmin.ui.staffRange', {
            from: formatDateTime(q.data.fromUtc, language),
            to: formatDateTime(q.data.toUtc, language),
          })}
        </Typography>
      )}
      {/* A page past the end (the data shrank since it was opened) still gets a pager to go back. */}
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <Pager pageNumber={rows.pageNumber} totalPages={rows.totalPages} totalCount={rows.totalCount} disabled={q.isFetching} onChange={setPage} />
      </Box>
    </Stack>
  ) : undefined;

  return (
    <>
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clearFilters} canClear={filtered}>
        <TextField type="date" size="small" label={t('tenantAdmin.common.from')} value={from}
          onChange={(e) => setFilter({ from: e.target.value })}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: to || undefined, dir: 'ltr' } }} sx={{ minWidth: 170 }} />
        <TextField type="date" size="small" label={t('tenantAdmin.common.to')} value={to}
          onChange={(e) => setFilter({ to: e.target.value })}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: from || undefined, dir: 'ltr' } }} sx={{ minWidth: 170 }} />
        <TextField select size="small" label={t('tenantAdmin.common.branch')} value={branchId}
          onChange={(e) => setFilter({ branchId: e.target.value })} sx={{ minWidth: 200 }}>
          <MenuItem value="">{t('tenantAdmin.common.all')}</MenuItem>
          {(branches.data ?? []).map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
        </TextField>
      </FilterBar>

      {!rangeValid ? (
        <Alert severity="warning">{t('tenantAdmin.staff.invalidRange')}</Alert>
      ) : q.isError && !q.data ? (
        <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
          <ErrorState description={apiErrorMessage(q.error, t, TENANT_ADMIN_ERRORS)} onRetry={() => void q.refetch()} minHeight={200} />
        </Box>
      ) : (
        // Rows come ordered by branch, then name: a group row opens each branch.
        <DataTable columns={cols} rows={rows?.items ?? undefined} getRowId={(r) => `${r.branchId ?? ''}:${r.userId}`}
          loading={q.isPending} fetching={q.isFetching} caption={t('tenantAdmin.staff.activity')} renderCard={renderCard}
          groupRows={(r) => r.branchId ?? ''}
          renderGroupLabel={(key, r) => (key ? <span dir="auto">{r.branchName ?? '—'}</span> : t('tenantAdmin.staff.noBranch'))}
          emptyTitle={t('tenantAdmin.staff.empty')} emptyDescription={t('tenantAdmin.ui.staffEmptyHint')}
          emptyAction={filtered ? <Button variant="outlined" onClick={clearFilters}>{t('uiCommon.clearFilters')}</Button> : undefined}
          footer={footer} />
      )}

      {selected && <SessionsDialog user={selected} onClose={() => setSelected(null)} />}
    </>
  );
}

function Field({ label, value }: { label: string; value: ReactNode }) {
  return (
    <Box sx={{ minWidth: 0 }}>
      <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{label}</Typography>
      <Typography variant="body2" component="div">{value}</Typography>
    </Box>
  );
}

function SessionsDialog({ user, onClose }: { user: BranchActivityItem; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const fullScreen = useMediaQuery('(max-width:599.95px)');
  // The staff listing never flags the caller's current session (isCurrent is always false there), so warn the
  // admin when the list is their own: signing out the session on this device ends their own sign-in.
  const { profile } = useAccess();
  const isSelf = Boolean(profile?.userId) && profile?.userId === user.userId;
  const [includeEnded, setIncludeEnded] = useState(false);
  const [ending, setEnding] = useState<SessionResponse | null>(null);
  const q = useQuery({
    queryKey: tenantAdminKeys.staffSessions(user.userId, includeEnded),
    queryFn: () => tenantAdminApi.staffSessions(user.userId, includeEnded),
    placeholderData: keepPreviousData,
  });
  const signOut = useApiMutation({
    mutationFn: (sessionId: string) => tenantAdminApi.signOutStaffSession(user.userId, sessionId),
    invalidate: [['tenant-admin', 'staff-sessions', user.userId], ['tenant-admin', 'branch-activity']],
    errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.staff.signedOut', onSuccess: () => setEnding(null),
  });

  const ended = (s: SessionResponse) => (
    <Stack spacing={0.25}>
      <Box component="span" dir="ltr" sx={{ ...numericSx, textAlign: 'start' }}>{formatDateTime(s.signedOutAtUtc, language)}</Box>
      {s.endReason && (
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
          {t(`tenantAdmin.account.endReason_${s.endReason}`, { defaultValue: s.endReason })}
        </Typography>
      )}
    </Stack>
  );
  const status = (s: SessionResponse) => (s.isOpen
    ? <StatusBadge tone="success" indicator="dot" label={t('tenantAdmin.staff.openSessions')} />
    : <StatusBadge tone="neutral" indicator="square" label={t('tenantAdmin.account.ended')} />);
  const action = (s: SessionResponse) => (s.isOpen ? (
    <Button size="small" color="error" onClick={() => setEnding(s)} disabled={signOut.isPending}>{t('tenantAdmin.staff.signOut')}</Button>
  ) : null);

  const cols: Column<SessionResponse>[] = [
    { id: 'branch', header: t('tenantAdmin.common.branch'), render: (s) => <span dir="auto">{s.branchName ?? (s.branchId ? '—' : t('tenantAdmin.staff.noBranch'))}</span> },
    { id: 'device', header: t('tenantAdmin.account.device'), render: (s) => <span dir="auto">{s.deviceName ?? '—'}</span> },
    { id: 'in', header: t('tenantAdmin.account.signedIn'), nowrap: true, render: (s) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(s.signedInAtUtc, language)}</Box> },
    { id: 'seen', header: t('tenantAdmin.account.lastSeen'), nowrap: true, render: (s) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(s.lastSeenAtUtc, language)}</Box> },
    ...(includeEnded ? [{ id: 'out', header: t('tenantAdmin.account.ended'), nowrap: true, render: ended } satisfies Column<SessionResponse>] : []),
    { id: 'status', header: t('tenantAdmin.common.status'), render: status },
    { id: 'act', header: '', align: 'end', render: action },
  ];

  const renderCard = (s: SessionResponse) => (
    <Stack spacing={1}>
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', gap: 1 }}>
        <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>
          {s.branchName ?? (s.branchId ? '—' : t('tenantAdmin.staff.noBranch'))}
        </Typography>
        {status(s)}
      </Stack>
      <Box sx={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 1 }}>
        <Field label={t('tenantAdmin.account.signedIn')} value={formatDateTime(s.signedInAtUtc, language)} />
        <Field label={t('tenantAdmin.account.lastSeen')} value={formatDateTime(s.lastSeenAtUtc, language)} />
        <Field label={t('tenantAdmin.account.device')} value={<span dir="auto">{s.deviceName ?? '—'}</span>} />
        {!s.isOpen && <Field label={t('tenantAdmin.account.ended')} value={ended(s)} />}
      </Box>
      {s.isOpen && <Box>{action(s)}</Box>}
    </Stack>
  );

  const shown = q.data?.items?.length ?? 0;
  const total = q.data?.totalCount ?? 0;

  return (
    <>
      <Dialog open onClose={onClose} fullWidth maxWidth="md" fullScreen={fullScreen}>
        <DialogTitle>
          <Typography component="span" dir="auto" sx={{ fontSize: 16, fontWeight: 600 }}>{t('tenantAdmin.staff.sessionsOf', { name: user.fullName })}</Typography>
          <Typography component="div" variant="caption" sx={{ color: 'text.secondary' }}>{t(`tenantAdmin.roles.${user.role}`, { defaultValue: user.role })}</Typography>
        </DialogTitle>
        <DialogContent>
          <Stack spacing={1.5}>
            <FormControlLabel
              control={<Switch checked={includeEnded} onChange={(e) => setIncludeEnded(e.target.checked)} />}
              label={t('tenantAdmin.staff.includeEnded')} />
            {isSelf && <Alert severity="info">{t('tenantAdmin.staff.ownSessionsHint')}</Alert>}
            {q.isError && !q.data && <Alert severity="error">{apiErrorMessage(q.error, t, TENANT_ADMIN_ERRORS)}</Alert>}
            <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(s) => s.id} loading={q.isPending} fetching={q.isFetching}
              error={q.isError && !q.data} onRetry={() => void q.refetch()} emptyTitle={t('tenantAdmin.account.noSessions')} renderCard={renderCard} />
            {total > shown && (
              <Typography variant="caption" sx={{ ...numericSx, color: 'text.secondary', alignSelf: 'flex-end' }} dir="ltr">{shown} / {total}</Typography>
            )}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={onClose}>{t('tenantAdmin.common.close')}</Button>
        </DialogActions>
      </Dialog>
      <ConfirmDialog open={Boolean(ending)} title={t('tenantAdmin.staff.signOut')} message={t('tenantAdmin.staff.signOutConfirm', { name: user.fullName })}
        confirmLabel={t('tenantAdmin.staff.signOut')} destructive loading={signOut.isPending}
        onConfirm={() => ending && signOut.mutate(ending.id)} onClose={() => !signOut.isPending && setEnding(null)} />
    </>
  );
}

function LegalStatusTab() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const q = useQuery({
    queryKey: tenantAdminKeys.legalStatus(page), queryFn: () => tenantAdminApi.staffLegalStatus(page), placeholderData: keepPreviousData,
  });

  const docLabel = (type: string) => t(`tenantAdmin.staff.doc_${type}`, { defaultValue: type });
  const pending = (u: StaffLegalStatusResponse) => (u.pendingDocuments.length === 0
    ? <StatusBadge tone="success" indicator="dot" label={t('tenantAdmin.staff.upToDate')} />
    : (
      <Stack direction="row" sx={{ flexWrap: 'wrap', gap: 0.75 }}>
        {u.pendingDocuments.map((d) => (
          <Box
            key={`${d.audience}:${d.documentType}:${d.versionNumber}`}
            component="span"
            title={`${t('tenantAdmin.account.version')} ${d.versionNumber} — ${formatDateTime(d.effectiveAtUtc, language)}`}
            sx={{
              display: 'inline-flex', alignItems: 'center', gap: '6px', height: 22, px: '8px', borderRadius: tokens.radiusSm,
              border: '1px solid', borderColor: 'status.warnLine', bgcolor: 'status.warnTint', color: 'status.warn',
              fontSize: 12.5, fontWeight: 600, whiteSpace: 'nowrap',
            }}
          >
            <StatusIndicator tone="warning" shape="diamond" size={8} />
            {docLabel(d.documentType)}
            <Box component="span" dir="ltr" sx={{ ...numericSx, fontWeight: 500 }}>v{d.versionNumber}</Box>
          </Box>
        ))}
      </Stack>
    ));
  const name = (u: StaffLegalStatusResponse) => (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5 }}>
      <Typography variant="body2" dir="auto" sx={{ fontWeight: 600, color: u.isActive ? 'text.primary' : 'text.secondary' }}>{u.fullName}</Typography>
      {!u.isActive && <StatusBadge tone="neutral" indicator="square" label={t('tenantAdmin.staff.inactive')} />}
    </Stack>
  );

  const cols: Column<StaffLegalStatusResponse>[] = [
    { id: 'name', header: t('tenantAdmin.common.name'), render: name },
    { id: 'role', header: t('tenantAdmin.common.role'), render: (u) => t(`tenantAdmin.roles.${u.role}`, { defaultValue: u.role }) },
    { id: 'pending', header: t('tenantAdmin.staff.pending'), render: pending },
    {
      id: 'last', header: t('tenantAdmin.staff.lastAccepted'), nowrap: true,
      render: (u) => (u.lastAcceptedAtUtc
        ? <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(u.lastAcceptedAtUtc, language)}</Box>
        : t('tenantAdmin.common.never')),
    },
  ];

  const renderCard = (u: StaffLegalStatusResponse) => (
    <Stack spacing={1}>
      <Box>
        {name(u)}
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t(`tenantAdmin.roles.${u.role}`, { defaultValue: u.role })}</Typography>
      </Box>
      {pending(u)}
      <Field label={t('tenantAdmin.staff.lastAccepted')}
        value={u.lastAcceptedAtUtc ? formatDateTime(u.lastAcceptedAtUtc, language) : t('tenantAdmin.common.never')} />
    </Stack>
  );

  return (
    q.isError && !q.data ? (
      <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
        <ErrorState description={apiErrorMessage(q.error, t, TENANT_ADMIN_ERRORS)} onRetry={() => void q.refetch()} minHeight={200} />
      </Box>
    ) : (
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(u) => u.userId} loading={q.isPending} fetching={q.isFetching}
        caption={t('tenantAdmin.staff.legal')} emptyTitle={t('tenantAdmin.staff.emptyStaff')} renderCard={renderCard}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} disabled={q.isFetching} onChange={setPage} /> : undefined} />
    )
  );
}
