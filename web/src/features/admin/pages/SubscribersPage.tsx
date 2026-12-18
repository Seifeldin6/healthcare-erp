import { useMemo, useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Link, MenuItem, Stack, Tab, Tabs, TextField, Typography,
} from '@mui/material';
import FileDownloadOutlined from '@mui/icons-material/FileDownloadOutlined';
import { keepPreviousData, useQuery, type UseQueryResult } from '@tanstack/react-query';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import type { Language } from '@/shared/types/common';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { OWNER_CONSOLE_ERRORS } from '@/shared/i18n/locales/modules/ownerConsole';
import { SELLABLE_MODULES } from '../api/adminBillingApi';
import {
  CONSOLE_LIMITS,
  CONSOLE_STATE_TONE,
  CONSULTANT_SORTS,
  CONSULTANT_SUBSCRIBER_STATUSES,
  SUBSCRIBER_TYPES,
  TENANT_SORTS,
  TENANT_SUBSCRIBER_STATUSES,
  adminConsoleApi,
  adminConsoleKeys,
  daysAgoLabel,
  healthFlagLabel,
  moduleLabel,
  percentLabel,
  stateLabel,
  subscriberDetailPath,
  type ChurnMonthRow,
  type ConsoleSummaryResponse,
  type ConsoleSubscriberQuery,
  type ExportFormat,
  type SubscriberRouteState,
  type SubscriberRow,
  type SubscriberType,
  type TenantHealth,
} from '../api/adminConsoleApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';

const NUM_SX = numericSx;

interface DownloadedFile {
  blob: Blob;
  fileName: string;
}

/** Today's date as yyyyMMdd (UTC), for export file names. */
const stamp = () => new Date().toISOString().slice(0, 10).replace(/-/g, '');

/**
 * Platform owner console — subscribers (SuperAdmin only; backend
 * `OwnerConsoleEndpoints.cs`, policy "SuperAdmin"): headline figures
 * (GET /api/admin/console/summary), the subscriber list with its
 * filters and CSV/XLSX export (GET /subscribers, /subscribers/export),
 * and the churn report (GET /reports/churn, /reports/churn/export).
 *
 * The faceplate carries the headline readouts and the two tabs; the open
 * tab and every list/churn filter live in the URL.
 */
export function SubscribersPage() {
  const { t } = useTranslation();
  const { filters, setFilter } = useUrlFilters({ tab: 'list' });
  const tab = filters.tab === 'churn' ? 'churn' : 'list';
  const summary = useQuery({ queryKey: adminConsoleKeys.summary, queryFn: adminConsoleApi.summary });
  const language = useUiStore((s) => s.language);
  const sd = summary.data;
  return (
    <Box>
      <PageHeader
        title={t('ownerConsole.subscribers.title')}
        subtitle={t('ownerConsole.subscribers.subtitle')}
        instrument={sd && (
          <ReadoutStrip variant="inline" aria-label={t('ownerConsole.summary.title')}>
            <Readout label={t('ownerConsole.summary.tenants')} value={sd.tenants.total}
              caption={t('uiPlatform.subscribers.activeOf', { count: sd.tenants.active })} size="md" />
            <Readout label={t('ownerConsole.summary.withOverdueModules')} value={sd.tenants.withOverdueModules} size="md"
              alarm={sd.tenants.withOverdueModules > 0} />
            <Readout label={t('ownerConsole.summary.atRisk')} value={sd.tenants.atRisk} size="md" />
            <Readout label={t('ownerConsole.summary.consultants')} value={sd.consultants.total}
              caption={t('uiPlatform.subscribers.activeOf', { count: sd.consultants.active })} size="md" />
            <Readout label={t('uiPlatform.subscribers.revenueThisMonth')} value={formatMoney(sd.revenue.thisMonth, sd.revenue.currency, language)} size="md" />
          </ReadoutStrip>
        )}
        tabs={
          <Tabs value={tab} onChange={(_, v: 'list' | 'churn') => setFilter('tab', v)} aria-label={t('ownerConsole.subscribers.title')}>
            <Tab value="list" label={t('ownerConsole.subscribers.tabList')} />
            <Tab value="churn" label={t('ownerConsole.subscribers.tabChurn')} />
          </Tabs>
        }
      />
      <ConsoleSurface>
        {tab === 'list' ? <SubscriberList /> : <ChurnReport />}
        <SummarySection q={summary} />
      </ConsoleSurface>
    </Box>
  );
}

// ---- Summary -------------------------------------------------------------

function SummarySection({ q }: { q: UseQueryResult<ConsoleSummaryResponse> }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const body = (() => {
    if (q.isPending) return <LoadingState minHeight={160} />;
    if (q.isError) return <ErrorState onRetry={() => void q.refetch()} minHeight={160} />;
    const s = q.data;
    const money = (v: number, c: string) => formatMoney(v, c, language);
    const churn = s.previousMonthChurn;
    return (
      <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))', lg: 'repeat(3, minmax(0, 1fr))' }, columnGap: 4, rowGap: 3 }}>
        <KpiCard title={t('ownerConsole.summary.tenants')}>
          <KpiRow label={t('ownerConsole.summary.total')} value={s.tenants.total} strong />
          <KpiRow label={t('ownerConsole.summary.active')} value={s.tenants.active} />
          <KpiRow label={t('ownerConsole.summary.pending')} value={s.tenants.pending} />
          <KpiRow label={t('ownerConsole.summary.suspended')} value={s.tenants.suspended} />
          <KpiRow label={t('ownerConsole.summary.expired')} value={s.tenants.expired} />
          <KpiRow label={t('ownerConsole.summary.atRisk')} value={s.tenants.atRisk} tone={s.tenants.atRisk > 0 ? 'warning' : undefined} />
          <KpiRow label={t('ownerConsole.summary.withOverdueModules')} value={s.tenants.withOverdueModules} tone={s.tenants.withOverdueModules > 0 ? 'error' : undefined} />
          <KpiRow label={t('ownerConsole.summary.renewalDue')} value={s.tenants.renewalDue} />
          <KpiRow label={t('ownerConsole.summary.inactive')} value={s.tenants.inactive} />
        </KpiCard>
        <KpiCard title={t('ownerConsole.summary.consultants')}>
          <KpiRow label={t('ownerConsole.summary.total')} value={s.consultants.total} strong />
          {/* Consultants have an account status only (Active/Suspended); the backend's pending/expired/expiring counts are always 0. */}
          <KpiRow label={t('ownerConsole.summary.active')} value={s.consultants.active} />
          <KpiRow label={t('ownerConsole.summary.suspended')} value={s.consultants.suspended} />
          <KpiRow label={t('ownerConsole.summary.pharmacies')} value={s.pharmacies.total} />
          {s.pharmacies.total === 0 && (
            <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('ownerConsole.summary.pharmaciesNotTracked')}</Typography>
          )}
        </KpiCard>
        <KpiCard title={t('ownerConsole.summary.revenue')}>
          <KpiRow label={t('ownerConsole.summary.thisMonth')} value={money(s.revenue.thisMonth, s.revenue.currency)} strong />
          <KpiRow label={t('ownerConsole.summary.previousMonth')} value={money(s.revenue.previousMonth, s.revenue.currency)} />
          <KpiRow label={t('ownerConsole.summary.expectedMonthlyIncome')} value={money(s.revenue.expectedMonthlyIncome, s.revenue.currency)} />
        </KpiCard>
        <KpiCard title={t('ownerConsole.summary.churn', { month: churn.month })}>
          <KpiRow label={t('ownerConsole.summary.subscribedAtStart')} value={churn.subscribedAtStart} />
          <KpiRow label={t('ownerConsole.summary.churned')} value={churn.churned} strong tone={churn.churned > 0 ? 'error' : undefined} />
          <KpiRow label={t('ownerConsole.summary.logoChurnRate')} value={percentLabel(t, churn.logoChurnRatePercent)} />
          <KpiRow label={t('ownerConsole.summary.revenueChurnRate')} value={percentLabel(t, churn.revenueChurnRatePercent)} />
          {!churn.isFinal && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('ownerConsole.summary.provisional')}</Typography>}
        </KpiCard>
        <KpiCard title={t('ownerConsole.summary.payouts')}>
          <KpiRow label={t('ownerConsole.summary.commissionThisMonth')} value={money(s.consultantPayouts.commissionThisMonth, s.consultantPayouts.currency)} strong />
          <KpiRow label={t('ownerConsole.summary.pendingBalances')} value={money(s.consultantPayouts.pendingBalances, s.consultantPayouts.currency)} />
          <KpiRow label={t('ownerConsole.summary.availableBalances')} value={money(s.consultantPayouts.availableBalances, s.consultantPayouts.currency)} />
          <KpiRow label={t('ownerConsole.summary.withoutCommissionRate')} value={s.consultantPayouts.withoutCommissionRate}
            tone={s.consultantPayouts.withoutCommissionRate > 0 ? 'warning' : undefined} />
          <KpiRow label={t('ownerConsole.summary.failedPayouts')} value={s.consultantPayouts.failedPayoutsLast30Days}
            tone={s.consultantPayouts.failedPayoutsLast30Days > 0 ? 'error' : undefined} />
          <KpiRow label={t('ownerConsole.summary.manualReview')} value={s.consultantPayouts.payoutsInManualReview}
            tone={s.consultantPayouts.payoutsInManualReview > 0 ? 'warning' : undefined} />
        </KpiCard>
      </Box>
    );
  })();
  return (
    <ConsoleSection
      title={t('ownerConsole.summary.title')}
      hint={q.data ? t('ownerConsole.summary.generatedAt', { date: formatDateTime(q.data.generatedAtUtc, language) }) : undefined}
    >
      {body}
    </ConsoleSection>
  );
}

/**
 * A headed group of label/value rows (no card): a 14px heading over a
 * hairline, rows separated by the inner line colour.
 */
export function KpiCard({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Box sx={{ minWidth: 0 }}>
      <Typography component="h3" sx={{ fontSize: 14, fontWeight: 600, pb: 0.75, borderBottom: '1px solid', borderColor: 'divider' }}>{title}</Typography>
      <Stack sx={{ '& > *': { py: 0.75, borderBottom: '1px solid', borderColor: 'surface.line2' }, '& > *:last-child': { borderBottom: 0 } }}>
        {children}
      </Stack>
    </Box>
  );
}

/** One label/value row; `tone` marks a figure that needs attention (warning = amber text, error = alarm red). */
export function KpiRow({ label, value, strong, tone }: { label: string; value: ReactNode; strong?: boolean; tone?: 'warning' | 'error' }) {
  return (
    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'baseline', gap: 2 }}>
      <Typography variant="body2" sx={{ color: 'text.secondary' }}>{label}</Typography>
      <Typography
        variant="body2"
        component="div"
        dir="ltr"
        sx={{
          ...NUM_SX,
          fontWeight: strong ? 600 : 500,
          color: tone === 'error' ? 'status.alarm' : tone === 'warning' ? 'status.warn' : 'text.primary',
          whiteSpace: 'nowrap',
        }}
      >
        {value}
      </Typography>
    </Stack>
  );
}

// ---- Subscriber list -----------------------------------------------------

type TriState = '' | 'true' | 'false';

/** A whole number in [min, max] from a text field; undefined when blank, null when invalid. */
function parseIntIn(value: string, min: number, max: number): number | undefined | null {
  const v = value.trim();
  if (!v) return undefined;
  if (!/^\d+$/.test(v)) return null;
  const n = Number(v);
  return n >= min && n <= max ? n : null;
}

function SubscriberList() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const navigate = useNavigate();
  // Every filter lives in the URL (shareable, survives the round trip to a subscriber's detail page).
  const urlFilters = useUrlFilters({
    type: 'Tenant', status: '', q: '', module: '', plan: '', expiring: '', inactive: '', overdue: '', atRisk: '', sort: '',
  });
  const f = urlFilters.filters;
  const type: SubscriberType = (SUBSCRIBER_TYPES as readonly string[]).includes(f.type) ? (f.type as SubscriberType) : 'Tenant';
  const { status, q: search, module, plan, expiring, inactive, sort } = f;
  const tri = (v: string): TriState => (v === 'true' || v === 'false' ? v : '');
  const overdue = tri(f.overdue);
  const atRisk = tri(f.atRisk);
  const [page, setPage] = useState(1);

  const isTenant = type === 'Tenant';
  const expiringDays = parseIntIn(expiring, CONSOLE_LIMITS.expiringWithinDays.min, CONSOLE_LIMITS.expiringWithinDays.max);
  const inactiveDays = parseIntIn(inactive, CONSOLE_LIMITS.inactiveDays.min, CONSOLE_LIMITS.inactiveDays.max);
  const filtersValid = expiringDays !== null && inactiveDays !== null;

  // Tenant-only filters are never sent for other types (the validator rejects them).
  const filters = useMemo<Omit<ConsoleSubscriberQuery, 'pageNumber' | 'pageSize'>>(() => ({
    type,
    status: status || undefined,
    search: search.trim() || undefined,
    inactiveDays: inactiveDays ?? undefined,
    sort: sort || undefined,
    ...(isTenant
      ? {
          module: module || undefined,
          plan: plan.trim() || undefined,
          expiringWithinDays: expiringDays ?? undefined,
          overdue: overdue === '' ? undefined : overdue === 'true',
          atRisk: atRisk === '' ? undefined : atRisk === 'true',
        }
      : {}),
  }), [type, status, search, inactiveDays, sort, isTenant, module, plan, expiringDays, overdue, atRisk]);

  const query = { ...filters, pageNumber: page, pageSize: 20 };
  const q = useQuery({
    queryKey: adminConsoleKeys.subscribers(query),
    queryFn: () => adminConsoleApi.subscribers(query),
    placeholderData: keepPreviousData,
    enabled: filtersValid,
  });

  // The file name is fixed when the request starts (the filters may change while it runs); same pattern as the backend's.
  const exportList = useApiMutation<ExportFormat, DownloadedFile>({
    mutationFn: async (format) => {
      const fileName = `subscribers-${type.toLowerCase()}-${stamp()}.${format}`;
      return { blob: await adminConsoleApi.exportSubscribers(filters, format), fileName };
    },
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: 'ownerConsole.common.exported',
    onSuccess: ({ blob, fileName }) => saveBlob(blob, fileName),
  });

  type FilterKey = Exclude<keyof typeof f, 'type'>;
  const set = (key: FilterKey) => (v: string) => { urlFilters.setFilter(key, v); setPage(1); };
  const changeType = (next: SubscriberType) => {
    urlFilters.setFilters({ type: next, status: '', sort: '' });
    setPage(1);
  };
  // Clearing keeps the subscriber type (it is a view, not a filter).
  const clearFilters = () => {
    urlFilters.setFilters({ status: '', q: '', module: '', plan: '', expiring: '', inactive: '', overdue: '', atRisk: '', sort: '' });
    setPage(1);
  };
  const filtered = urlFilters.activeCount - (type === 'Tenant' ? 0 : 1) > 0;

  const statuses = type === 'Consultant' ? CONSULTANT_SUBSCRIBER_STATUSES : TENANT_SUBSCRIBER_STATUSES;
  const sorts = type === 'Tenant' ? TENANT_SORTS : CONSULTANT_SORTS;
  const columns = type === 'Consultant' ? consultantColumns(t, language) : tenantColumns(t, language);
  const openRow = (r: SubscriberRow) => {
    if (r.type === 'Tenant' || r.type === 'Consultant') navigate(subscriberDetailPath(r.type, r.id), { state: detailState(r) });
  };

  return (
    <ConsoleSection
      title={t('ownerConsole.subscribers.tabList')}
      hint={t('uiPlatform.subscribers.listHint')}
      ruled={false}
      actions={
        <>
          <Button variant="outlined" startIcon={<FileDownloadOutlined />} disabled={!filtersValid || exportList.isPending}
            onClick={() => exportList.mutate('csv')}>{t('ownerConsole.common.exportCsv')}</Button>
          <Button variant="outlined" startIcon={<FileDownloadOutlined />} disabled={!filtersValid || exportList.isPending}
            onClick={() => exportList.mutate('xlsx')}>{t('ownerConsole.common.exportXlsx')}</Button>
        </>
      }
    >
      <FilterBar direction="row" sx={{ flexWrap: 'wrap', gap: 1.5, alignItems: 'flex-start' }} onClear={clearFilters} canClear={filtered}
        clearLabel={t('ownerConsole.subscribers.clearFilters')}>
        <TextField select size="small" label={t('ownerConsole.subscribers.type')} value={type}
          onChange={(e) => changeType(e.target.value as SubscriberType)} sx={{ minWidth: 170 }}>
          {SUBSCRIBER_TYPES.map((v) => <MenuItem key={v} value={v}>{t(`ownerConsole.subscribers.type_${v}`)}</MenuItem>)}
        </TextField>
        <TextField select size="small" label={t('ownerConsole.common.status')} value={status}
          onChange={(e) => set('status')(e.target.value)} sx={{ minWidth: 150 }}>
          <MenuItem value="">{t('ownerConsole.common.all')}</MenuItem>
          {statuses.map((v) => <MenuItem key={v} value={v}>{stateLabel(t, v)}</MenuItem>)}
        </TextField>
        <TextField size="small" label={t('ownerConsole.subscribers.search')} value={search}
          onChange={(e) => set('q')(e.target.value.slice(0, CONSOLE_LIMITS.searchMax))}
          helperText={t(isTenant ? 'ownerConsole.subscribers.searchHintTenant' : 'ownerConsole.subscribers.searchHintConsultant')}
          slotProps={{ htmlInput: { dir: 'auto' } }} sx={{ minWidth: 240 }} />
        {isTenant && (
          <>
            <TextField select size="small" label={t('ownerConsole.subscribers.module')} value={module}
              onChange={(e) => set('module')(e.target.value)} sx={{ minWidth: 170 }}>
              <MenuItem value="">{t('ownerConsole.common.all')}</MenuItem>
              {SELLABLE_MODULES.map((m) => <MenuItem key={m} value={m}>{moduleLabel(t, m)}</MenuItem>)}
            </TextField>
            <TextField size="small" label={t('ownerConsole.subscribers.plan')} value={plan}
              onChange={(e) => set('plan')(e.target.value.slice(0, CONSOLE_LIMITS.planMax))}
              slotProps={{ htmlInput: { dir: 'ltr' } }} sx={{ width: 140 }} />
            <TextField size="small" label={t('ownerConsole.subscribers.expiringWithinDays')} value={expiring}
              onChange={(e) => set('expiring')(e.target.value)} error={expiringDays === null}
              helperText={expiringDays === null ? t('ownerConsole.subscribers.invalidNumber', CONSOLE_LIMITS.expiringWithinDays) : undefined}
              slotProps={{ htmlInput: { inputMode: 'numeric', dir: 'ltr' } }} sx={{ width: 180 }} />
            <TextField select size="small" label={t('ownerConsole.subscribers.overdue')} value={overdue}
              onChange={(e) => set('overdue')(e.target.value)} sx={{ minWidth: 170 }}>
              <MenuItem value="">{t('ownerConsole.common.any')}</MenuItem>
              <MenuItem value="true">{t('ownerConsole.subscribers.overdueYes')}</MenuItem>
              <MenuItem value="false">{t('ownerConsole.subscribers.overdueNo')}</MenuItem>
            </TextField>
            <TextField select size="small" label={t('ownerConsole.subscribers.health')} value={atRisk}
              onChange={(e) => set('atRisk')(e.target.value)} sx={{ minWidth: 150 }}>
              <MenuItem value="">{t('ownerConsole.common.any')}</MenuItem>
              <MenuItem value="true">{t('ownerConsole.subscribers.atRiskYes')}</MenuItem>
              <MenuItem value="false">{t('ownerConsole.subscribers.atRiskNo')}</MenuItem>
            </TextField>
          </>
        )}
        <TextField size="small" label={t('ownerConsole.subscribers.inactiveDays')} value={inactive}
          onChange={(e) => set('inactive')(e.target.value)} error={inactiveDays === null}
          helperText={inactiveDays === null ? t('ownerConsole.subscribers.invalidNumber', CONSOLE_LIMITS.inactiveDays) : undefined}
          slotProps={{ htmlInput: { inputMode: 'numeric', dir: 'ltr' } }} sx={{ width: 190 }} />
        <TextField select size="small" label={t('ownerConsole.subscribers.sort')} value={sort}
          onChange={(e) => set('sort')(e.target.value)} sx={{ minWidth: 190 }}>
          <MenuItem value="">{t('ownerConsole.common.any')}</MenuItem>
          {sorts.flatMap((k) => [k, `-${k}`]).map((k) => <MenuItem key={k} value={k}>{t(`ownerConsole.subscribers.sort_${k}`)}</MenuItem>)}
        </TextField>
      </FilterBar>
      {type === 'Pharmacy' && <Alert severity="info" sx={{ mb: 2 }}>{t('ownerConsole.subscribers.pharmacyNotice')}</Alert>}
      <DataTable
        columns={columns}
        rows={q.data?.items ?? undefined}
        getRowId={(r) => `${r.type}-${r.id}`}
        loading={filtersValid && q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
        emptyTitle={t('ownerConsole.subscribers.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : undefined}
        caption={t('ownerConsole.subscribers.tabList')}
        onRowClick={openRow}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined}
      />
    </ConsoleSection>
  );
}

const detailState = (r: SubscriberRow): SubscriberRouteState => ({ name: r.name, row: r });

/** The subscriber's name as a keyboard-reachable link to its detail page (the whole row is also clickable). */
function NameLink({ row, t }: { row: SubscriberRow; t: TFunction }) {
  const name = row.name || '—';
  if (row.type === 'Pharmacy') return <Typography variant="body2" sx={{ fontWeight: 600 }} dir="auto">{name}</Typography>;
  return (
    <Link
      component={RouterLink}
      to={subscriberDetailPath(row.type, row.id)}
      state={detailState(row)}
      underline="hover"
      variant="body2"
      dir="auto"
      aria-label={t('ownerConsole.subscribers.openDetail', { name })}
      onClick={(e) => e.stopPropagation()}
      sx={{ fontWeight: 600, color: 'text.primary' }}
    >
      {name}
    </Link>
  );
}

export function HealthCell({ health }: { health: TenantHealth | null }) {
  const { t } = useTranslation();
  if (!health) return <>—</>;
  return (
    <Stack spacing={0.5} sx={{ alignItems: 'flex-start' }}>
      <StatusBadge tone={health.atRisk ? 'warning' : 'success'} indicator={health.atRisk ? 'diamond' : 'dot'} label={t(health.atRisk ? 'ownerConsole.health.atRisk' : 'ownerConsole.health.healthy')} />
      {health.flags.length > 0 && (
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>{health.flags.map((f) => healthFlagLabel(t, f)).join(' · ')}</Typography>
      )}
    </Stack>
  );
}

function tenantColumns(t: TFunction, language: Language): Column<SubscriberRow>[] {
  return [
    {
      id: 'name', header: t('ownerConsole.subscribers.col_name'),
      render: (r) => (
        <Box>
          <NameLink row={r} t={t} />
          {r.tenantType && (
            <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>
              {t(`admin.tenants.types.${r.tenantType}`, { defaultValue: r.tenantType })}
              {!r.isActive && ` · ${t('ownerConsole.common.inactive')}`}
            </Typography>
          )}
        </Box>
      ),
    },
    { id: 'status', header: t('ownerConsole.subscribers.col_status'), render: (r) => <StatusBadge tone={CONSOLE_STATE_TONE[r.status] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[r.status] ?? 'neutral']} label={stateLabel(t, r.status)} /> },
    { id: 'plan', header: t('ownerConsole.subscribers.col_plan'), render: (r) => <span dir="ltr">{r.plan ?? '—'}</span> },
    {
      id: 'modules', header: t('ownerConsole.subscribers.col_modules'),
      render: (r) => (r.modules && r.modules.length > 0 ? (
        <Stack spacing={0.25}>
          {r.modules.map((m) => (
            <Typography key={m.module} variant="caption" sx={{ color: CONSOLE_STATE_TONE[m.state] === 'success' ? 'text.primary' : 'text.secondary' }}>
              {moduleLabel(t, m.module)} · {stateLabel(t, m.state)}
            </Typography>
          ))}
        </Stack>
      ) : '—'),
    },
    { id: 'expires', header: t('ownerConsole.subscribers.col_expires'), nowrap: true, render: (r) => (r.expiresAtUtc ? <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(r.expiresAtUtc, language)}</Box> : '—') },
    {
      id: 'lastPayment', header: t('ownerConsole.subscribers.col_lastPayment'), nowrap: true,
      render: (r) => (r.lastPaymentAtUtc ? (
        <Box>
          <Typography variant="body2" dir="ltr" sx={NUM_SX}>{formatDate(r.lastPaymentAtUtc, language)}</Typography>
          {r.lastPaymentAmount !== null && (
            <Typography variant="caption" dir="ltr" sx={{ ...NUM_SX, color: 'text.secondary' }}>{formatMoney(r.lastPaymentAmount, r.currency, language)}</Typography>
          )}
        </Box>
      ) : '—'),
    },
    { id: 'lastActivity', header: t('ownerConsole.subscribers.col_lastActivity'), nowrap: true, render: (r) => daysAgoLabel(t, r.daysSinceLastActivity) },
    { id: 'health', header: t('ownerConsole.subscribers.col_health'), render: (r) => <HealthCell health={r.health} /> },
    {
      id: 'contact', header: t('ownerConsole.subscribers.col_contact'),
      render: (r) => (r.contactName ? (
        <Box>
          <Typography variant="body2" dir="auto">{r.contactName}</Typography>
          {(r.contactEmail ?? r.contactPhone) && (
            <Typography variant="caption" dir="ltr" sx={{ color: 'text.secondary', display: 'block', textAlign: 'start' }}>{r.contactEmail ?? r.contactPhone}</Typography>
          )}
        </Box>
      ) : '—'),
    },
  ];
}

function consultantColumns(t: TFunction, language: Language): Column<SubscriberRow>[] {
  return [
    {
      id: 'name', header: t('ownerConsole.subscribers.col_name'),
      render: (r) => (
        <Box>
          <NameLink row={r} t={t} />
          {r.contactEmail && <Typography variant="caption" dir="ltr" sx={{ color: 'text.secondary', display: 'block', textAlign: 'start' }}>{r.contactEmail}</Typography>}
        </Box>
      ),
    },
    {
      id: 'status', header: t('ownerConsole.subscribers.col_status'),
      render: (r) => (
        <Stack spacing={0.5} sx={{ alignItems: 'flex-start' }}>
          <StatusBadge tone={CONSOLE_STATE_TONE[r.status] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[r.status] ?? 'neutral']} label={stateLabel(t, r.status)} />
          {r.statusReason && <Typography variant="caption" sx={{ color: 'text.secondary' }} dir="auto">{r.statusReason}</Typography>}
        </Stack>
      ),
    },
    { id: 'specialization', header: t('ownerConsole.subscribers.col_specialization'), render: (r) => <span dir="auto">{r.specialization ?? '—'}</span> },
    {
      id: 'verification', header: t('ownerConsole.subscribers.col_verification'),
      render: (r) => (r.verificationStatus ? t(`ownerConsole.subscribers.verification_${r.verificationStatus}`, { defaultValue: r.verificationStatus }) : '—'),
    },
    { id: 'affiliated', header: t('ownerConsole.subscribers.col_affiliated'), render: (r) => <span dir="auto">{r.affiliatedTenantName ?? t('ownerConsole.subscribers.independent')}</span> },
    { id: 'consultations', header: t('ownerConsole.subscribers.col_consultations30'), numeric: true, render: (r) => <Box component="span" sx={NUM_SX}>{r.consultationsCompletedLast30Days ?? 0}</Box> },
    {
      id: 'commission', header: t('ownerConsole.subscribers.col_commission'), numeric: true,
      render: (r) => (r.commissionPercent === null ? t('ownerConsole.subscribers.noCommission') : <Box component="span" sx={NUM_SX}>{percentLabel(t, r.commissionPercent)}</Box>),
    },
    {
      id: 'account', header: t('ownerConsole.subscribers.col_account'),
      render: (r) => <StatusBadge tone={r.isActive ? 'success' : 'neutral'} indicator={r.isActive ? 'dot' : 'ring'} label={t(r.isActive ? 'ownerConsole.subscribers.accountEnabled' : 'ownerConsole.subscribers.accountDisabled')} />,
    },
    { id: 'lastActivity', header: t('ownerConsole.subscribers.col_lastActivity'), nowrap: true, render: (r) => daysAgoLabel(t, r.daysSinceLastActivity) },
    { id: 'created', header: t('ownerConsole.subscribers.col_created'), nowrap: true, render: (r) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(r.createdAtUtc, language)}</Box> },
  ];
}

// ---- Churn report --------------------------------------------------------

/** yyyy-MM of a date (UTC). */
const monthOf = (d: Date) => `${d.getUTCFullYear()}-${String(d.getUTCMonth() + 1).padStart(2, '0')}`;

/** [from, to) for whole calendar months: the first day of `fromMonth` to the first day after `toMonth` (UTC). */
function monthRange(fromMonth: string, toMonth: string): { from: string; to: string } | null {
  const re = /^(\d{4})-(\d{2})$/;
  const a = re.exec(fromMonth);
  const b = re.exec(toMonth);
  if (!a || !b) return null;
  const from = new Date(Date.UTC(Number(a[1]), Number(a[2]) - 1, 1));
  const to = new Date(Date.UTC(Number(b[1]), Number(b[2]), 1));
  const days = (to.getTime() - from.getTime()) / 86_400_000;
  if (days <= 0 || days > CONSOLE_LIMITS.churnMaxDays) return null;
  return { from: from.toISOString(), to: to.toISOString() };
}

function ChurnReport() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  // Blank URL values mean the default: the last 12 months.
  const [defaults] = useState(() => {
    const now = new Date();
    return { from: monthOf(new Date(Date.UTC(now.getUTCFullYear(), now.getUTCMonth() - 11, 1))), to: monthOf(now) };
  });
  const urlFilters = useUrlFilters({ from: '', to: '' });
  const fromMonth = urlFilters.filters.from || defaults.from;
  const toMonth = urlFilters.filters.to || defaults.to;
  const range = monthRange(fromMonth, toMonth);

  const q = useQuery({
    queryKey: adminConsoleKeys.churn(range?.from ?? '', range?.to ?? ''),
    queryFn: () => adminConsoleApi.churn(range!.from, range!.to),
    enabled: range !== null,
    placeholderData: keepPreviousData,
  });
  const exportChurn = useApiMutation<{ from: string; to: string; format: ExportFormat }, DownloadedFile>({
    // Same name as the backend's Content-Disposition: churn-{from:yyyyMM}-{to:yyyyMM}, `to` being the exclusive end.
    mutationFn: async ({ from, to, format }) => ({
      blob: await adminConsoleApi.exportChurn(from, to, format),
      fileName: `churn-${monthOf(new Date(from)).replace('-', '')}-${monthOf(new Date(to)).replace('-', '')}.${format}`,
    }),
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: 'ownerConsole.common.exported',
    onSuccess: ({ blob, fileName }) => saveBlob(blob, fileName),
  });

  const currency = q.data?.currency ?? null;
  const cols: Column<ChurnMonthRow>[] = [
    { id: 'month', header: t('ownerConsole.churn.month'), nowrap: true, render: (m) => <span dir="ltr">{m.month}</span> },
    { id: 'start', header: t('ownerConsole.churn.subscribedAtStart'), numeric: true, render: (m) => <Box component="span" sx={NUM_SX}>{m.subscribedAtStart}</Box> },
    { id: 'churned', header: t('ownerConsole.churn.churned'), numeric: true, render: (m) => <Box component="span" sx={{ ...NUM_SX, fontWeight: m.churned > 0 ? 600 : 400 }}>{m.churned}</Box> },
    { id: 'logo', header: t('ownerConsole.churn.logoRate'), numeric: true, render: (m) => <Box component="span" sx={NUM_SX}>{percentLabel(t, m.logoChurnRatePercent)}</Box> },
    { id: 'income', header: t('ownerConsole.churn.incomeAtStart'), numeric: true, nowrap: true, render: (m) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatMoney(m.monthlyIncomeAtStart, currency, language)}</Box> },
    { id: 'lost', header: t('ownerConsole.churn.churnedIncome'), numeric: true, nowrap: true, render: (m) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatMoney(m.churnedMonthlyIncome, currency, language)}</Box> },
    { id: 'rev', header: t('ownerConsole.churn.revenueRate'), numeric: true, render: (m) => <Box component="span" sx={NUM_SX}>{percentLabel(t, m.revenueChurnRatePercent)}</Box> },
    {
      id: 'final', header: t('ownerConsole.churn.state'),
      render: (m) => <StatusBadge tone={m.isFinal ? 'neutral' : 'info'} indicator={m.isFinal ? 'square' : 'ring'} label={t(m.isFinal ? 'ownerConsole.churn.final' : 'ownerConsole.churn.provisional')} />,
    },
  ];

  return (
    <ConsoleSection
      title={t('ownerConsole.subscribers.tabChurn')}
      hint={range && q.data ? t('ownerConsole.churn.rule', { days: q.data.churnAfterDays }) : undefined}
      ruled={false}
      actions={
        <>
          <Button variant="outlined" startIcon={<FileDownloadOutlined />} disabled={!range || exportChurn.isPending}
            onClick={() => range && exportChurn.mutate({ ...range, format: 'csv' })}>{t('ownerConsole.common.exportCsv')}</Button>
          <Button variant="outlined" startIcon={<FileDownloadOutlined />} disabled={!range || exportChurn.isPending}
            onClick={() => range && exportChurn.mutate({ ...range, format: 'xlsx' })}>{t('ownerConsole.common.exportXlsx')}</Button>
        </>
      }
    >
      <FilterBar direction="row" sx={{ flexWrap: 'wrap', gap: 1.5, alignItems: 'flex-start' }} onClear={urlFilters.clear} canClear={urlFilters.activeCount > 0}>
        <TextField size="small" type="month" label={t('ownerConsole.churn.from')} value={fromMonth} onChange={(e) => urlFilters.setFilter('from', e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} sx={{ width: 180 }} />
        <TextField size="small" type="month" label={t('ownerConsole.churn.to')} value={toMonth} onChange={(e) => urlFilters.setFilter('to', e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} sx={{ width: 180 }} />
      </FilterBar>
      {!range && <Alert severity="warning" sx={{ mb: 2 }}>{t('ownerConsole.churn.invalidRange')}</Alert>}
      {range && q.data && (
        <Stack direction="row" sx={{ gap: 4, flexWrap: 'wrap', mb: 2 }}>
          <Readout label={t('ownerConsole.churn.churned')} value={q.data.totalChurned} size="md" />
          <Readout label={t('ownerConsole.churn.churnedIncome')} value={formatMoney(q.data.totalChurnedMonthlyIncome, q.data.currency, language)} size="md" />
        </Stack>
      )}
      <DataTable
        columns={cols}
        rows={range ? (q.data?.months ?? undefined) : []}
        getRowId={(m) => m.month}
        loading={range !== null && q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
        emptyTitle={t('ownerConsole.churn.empty')}
        caption={t('ownerConsole.subscribers.tabChurn')}
      />
    </ConsoleSection>
  );
}
