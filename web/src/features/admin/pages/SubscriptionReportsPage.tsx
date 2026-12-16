import { useState, type ReactNode } from 'react';
import { Box, Button, MenuItem, Stack, Tab, Tabs, TextField, Typography } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { Readout } from '@/shared/components/Readout';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatMoney } from '@/shared/utils/format';
import type { Language, StatusTone } from '@/shared/types/common';
import {
  adminBillingApi, adminBillingKeys, BILLING_LIMITS, REVENUE_GROUPINGS,
  type ExpectedIncomeByModule, type RenewalRow, type RevenueGroupBy, type RevenueReportQuery, type RevenueRow, type SubscriptionModuleState, type UnpricedModuleRow,
} from '../api/adminBillingApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';

const PAGE_SIZE = 20;
const DAY_MS = 24 * 60 * 60 * 1000;

type ReportTab = 'revenue' | 'expected' | 'renewals' | 'overdue';

const STATE_TONE: Record<SubscriptionModuleState, StatusTone> = {
  Pending: 'info', Active: 'success', PastDue: 'warning', Expired: 'error', Suspended: 'warning', Removed: 'neutral',
};

function Num({ children }: { children: ReactNode }) {
  return <Box component="span" dir="ltr" sx={{ ...numericSx, whiteSpace: 'nowrap' }}>{children}</Box>;
}

function useModuleLabel() {
  const { t } = useTranslation();
  return (name: string) => t(`platformBilling.module.${name}`, { defaultValue: name });
}

/**
 * Subscription reports (SuperAdmin): revenue received, expected monthly
 * income, upcoming renewals and overdue modules — `/api/admin/billing/reports/*`
 * (`BillingEndpoints.cs`, SuperAdmin policy). Tenant business data only.
 *
 * The report tabs sit on the faceplate's bottom edge; the open tab and each
 * report's applied filters live in the URL.
 */
const REPORT_TABS: readonly ReportTab[] = ['revenue', 'expected', 'renewals', 'overdue'];

export function SubscriptionReportsPage() {
  const { t } = useTranslation();
  const { filters, setFilter } = useUrlFilters({ tab: 'revenue' });
  const tab: ReportTab = (REPORT_TABS as readonly string[]).includes(filters.tab) ? (filters.tab as ReportTab) : 'revenue';
  return (
    <Box>
      <PageHeader
        title={t('platformBilling.reports.title')}
        subtitle={t('platformBilling.reports.subtitle')}
        tabs={
          <Tabs value={tab} onChange={(_, v: ReportTab) => setFilter('tab', v)} variant="scrollable" allowScrollButtonsMobile
            aria-label={t('platformBilling.reports.title')}>
            <Tab value="revenue" label={t('platformBilling.reports.tabRevenue')} />
            <Tab value="expected" label={t('platformBilling.reports.tabExpected')} />
            <Tab value="renewals" label={t('platformBilling.reports.tabRenewals')} />
            <Tab value="overdue" label={t('platformBilling.reports.tabOverdue')} />
          </Tabs>
        }
      />
      {tab === 'revenue' && <RevenueReport />}
      {tab === 'expected' && <ExpectedIncomeReport />}
      {tab === 'renewals' && <RenewalsReport />}
      {tab === 'overdue' && <OverdueReport />}
    </Box>
  );
}

// ---------------- Revenue ----------------

const pad = (n: number) => String(n).padStart(2, '0');
const toDateInput = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
/** Local midnight of a YYYY-MM-DD date input. */
const localMidnight = (value: string) => new Date(`${value}T00:00:00`);

function defaultRange(): { from: string; to: string } {
  const now = new Date();
  return { from: toDateInput(new Date(now.getFullYear(), now.getMonth() - 11, 1)), to: toDateInput(now) };
}

/** "2026-03" → localized month and year; other keys are returned as-is. */
function formatMonthKey(key: string, language: Language): string {
  const m = /^(\d{4})-(\d{2})$/.exec(key);
  if (!m) return key;
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', { year: 'numeric', month: 'long' })
    .format(new Date(Number(m[1]), Number(m[2]) - 1, 1));
}

function RevenueReport() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  // The applied range and grouping live in the URL (blank = the default last-12-months range); the inputs edit a draft.
  const urlFilters = useUrlFilters({ from: '', to: '', group: 'month' });
  const [fallback] = useState(defaultRange);
  const applied = { from: urlFilters.filters.from || fallback.from, to: urlFilters.filters.to || fallback.to };
  const groupBy: RevenueGroupBy = (REVENUE_GROUPINGS as readonly string[]).includes(urlFilters.filters.group)
    ? (urlFilters.filters.group as RevenueGroupBy)
    : 'month';
  const [draft, setDraft] = useState(applied);
  const [page, setPage] = useState(1);

  // The "to" date is inclusive for the user; the backend end is exclusive (receivedAt < to), so send the next midnight.
  const rangeError = (() => {
    if (!draft.from || !draft.to) return 'platformBilling.reports.rangeInvalid';
    const start = localMidnight(draft.from);
    const end = localMidnight(draft.to);
    end.setDate(end.getDate() + 1);
    if (Number.isNaN(start.getTime()) || Number.isNaN(end.getTime()) || end <= start) return 'platformBilling.reports.rangeInvalid';
    if ((end.getTime() - start.getTime()) / DAY_MS > BILLING_LIMITS.maxReportDays) return 'platformBilling.reports.rangeTooLong';
    return null;
  })();

  const endExclusive = localMidnight(applied.to);
  endExclusive.setDate(endExclusive.getDate() + 1);
  const query: RevenueReportQuery = {
    from: localMidnight(applied.from).toISOString(), to: endExclusive.toISOString(), groupBy, pageNumber: page, pageSize: PAGE_SIZE,
  };
  const q = useQuery({ queryKey: adminBillingKeys.revenue(query), queryFn: () => adminBillingApi.getRevenueReport(query), placeholderData: keepPreviousData });
  const currency = q.data?.currency ?? '';
  const changed = draft.from !== applied.from || draft.to !== applied.to;

  // Columns follow the grouping of the rows on screen: while a new grouping loads, the previous rows stay visible (dimmed).
  const shown: RevenueGroupBy = q.data && REVENUE_GROUPINGS.includes(q.data.groupBy) ? q.data.groupBy : groupBy;
  const labelHeader = shown === 'month' ? t('platformBilling.reports.month') : shown === 'tenant' ? t('platformBilling.common.organization') : t('platformBilling.common.module');
  const cols: Column<RevenueRow>[] = [
    {
      id: 'label', header: labelHeader,
      render: (r) => (shown === 'month' ? formatMonthKey(r.key, language) : shown === 'module' ? moduleLabel(r.key) : <Box component="span" dir="auto">{r.label}</Box>),
    },
    { id: 'count', header: shown === 'module' ? t('platformBilling.reports.paymentLines') : t('platformBilling.reports.payments'), numeric: true, render: (r) => <Num>{r.count}</Num> },
    { id: 'amount', header: t('platformBilling.common.amount'), numeric: true, render: (r) => <Num>{formatMoney(r.amount, currency, language)}</Num> },
  ];

  return (
    <ConsoleSurface>
      <ConsoleSection title={t('platformBilling.reports.tabRevenue')} hint={t('platformBilling.reports.revenueHint')} ruled={false}>
      <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, alignItems: { sm: 'flex-start' } }}
        canClear={urlFilters.activeCount > 0}
        onClear={() => { urlFilters.clear(); setDraft(fallback); setPage(1); }}>
        <TextField type="date" size="small" label={t('platformBilling.reports.from')} value={draft.from}
          onChange={(e) => setDraft((d) => ({ ...d, from: e.target.value }))} slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} />
        <TextField type="date" size="small" label={t('platformBilling.reports.to')} value={draft.to}
          onChange={(e) => setDraft((d) => ({ ...d, to: e.target.value }))} slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
          error={Boolean(rangeError)} helperText={rangeError ? t(rangeError) : undefined} />
        <Button variant="outlined" disabled={Boolean(rangeError) || !changed}
          onClick={() => { urlFilters.setFilters({ from: draft.from, to: draft.to }); setPage(1); }}>
          {t('platformBilling.common.apply')}
        </Button>
        <TextField select size="small" label={t('platformBilling.reports.groupBy')} value={groupBy} sx={{ minWidth: 180 }}
          onChange={(e) => { urlFilters.setFilter('group', e.target.value); setPage(1); }}>
          {REVENUE_GROUPINGS.map((g) => <MenuItem key={g} value={g}>{t(`platformBilling.reports.group_${g}`)}</MenuItem>)}
        </TextField>
      </FilterBar>
      {q.data && (
        <Box sx={{ mb: 2 }}>
          <Readout label={t('platformBilling.reports.totalReceived')} value={formatMoney(q.data.total, q.data.currency, language)} size="lg" />
        </Box>
      )}
      <DataTable columns={cols} rows={q.data?.rows.items ?? undefined} getRowId={(r) => r.key} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.reports.revenueEmpty')} emptyDescription={t('uiPlatform.reports.revenueEmptyBody')}
        caption={t('platformBilling.reports.tabRevenue')}
        footer={q.data ? <Pager pageNumber={q.data.rows.pageNumber} totalPages={q.data.rows.totalPages} totalCount={q.data.rows.totalCount} onChange={setPage} /> : undefined} />
      </ConsoleSection>
    </ConsoleSurface>
  );
}

// ---------------- Expected income ----------------

function ExpectedIncomeReport() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  const [page, setPage] = useState(1);
  const query = { pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({ queryKey: adminBillingKeys.expectedIncome(query), queryFn: () => adminBillingApi.getExpectedIncome(query), placeholderData: keepPreviousData });

  if (q.isPending) return <LoadingState />;
  if (q.isError) return <ErrorState onRetry={() => void q.refetch()} />;
  const data = q.data;

  const moduleCols: Column<ExpectedIncomeByModule>[] = [
    { id: 'module', header: t('platformBilling.common.module'), render: (m) => moduleLabel(m.module) },
    { id: 'tenants', header: t('platformBilling.reports.tenants'), numeric: true, render: (m) => <Num>{m.tenants}</Num> },
    { id: 'monthly', header: t('platformBilling.reports.monthlyAmount'), numeric: true, render: (m) => <Num>{formatMoney(m.monthlyAmount, data.currency, language)}</Num> },
  ];
  const unpricedCols: Column<UnpricedModuleRow>[] = [
    { id: 'tenant', header: t('platformBilling.common.organization'), render: (r) => <Box component="span" dir="auto">{r.tenantName}</Box> },
    { id: 'module', header: t('platformBilling.common.module'), render: (r) => moduleLabel(r.module) },
  ];
  const unpriced = data.withoutAgreedPrice;

  return (
    <ConsoleSurface>
      <ConsoleSection title={t('platformBilling.reports.tabExpected')} hint={t('platformBilling.reports.expectedHint')} ruled={false}>
        <Box sx={{ mb: 2 }}>
          <Readout label={t('platformBilling.reports.monthlyTotal')} value={formatMoney(data.monthlyTotal, data.currency, language)} size="lg" />
        </Box>
        <DataTable columns={moduleCols} rows={data.byModule} getRowId={(m) => m.module} fetching={q.isFetching}
          emptyTitle={t('platformBilling.reports.expectedEmpty')} caption={t('platformBilling.reports.tabExpected')} />
      </ConsoleSection>
      <ConsoleSection title={t('platformBilling.reports.unpricedTitle')} hint={t('platformBilling.reports.unpricedHint')}>
        <DataTable columns={unpricedCols} rows={unpriced.items ?? []} getRowId={(r) => `${r.tenantId}:${r.module}`} fetching={q.isFetching}
          emptyTitle={t('platformBilling.reports.unpricedEmpty')} caption={t('platformBilling.reports.unpricedTitle')}
          footer={unpriced.totalCount > 0 ? <Pager pageNumber={unpriced.pageNumber} totalPages={unpriced.totalPages} totalCount={unpriced.totalCount} onChange={setPage} /> : undefined} />
      </ConsoleSection>
    </ConsoleSurface>
  );
}

// ---------------- Renewals and overdue ----------------

function useRenewalColumns(overdue: boolean): Column<RenewalRow>[] {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  // RenewalRow carries no currency: agreed prices are in the platform currency, read from the module price overview.
  const overview = useQuery({ queryKey: adminBillingKeys.modulePrices(), queryFn: () => adminBillingApi.getModulePrices(), staleTime: 5 * 60_000 });
  const currency = overview.data?.currency;
  const amount = (n: number) => (currency ? formatMoney(n, currency, language) : new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 }).format(n));
  return [
    { id: 'tenant', header: t('platformBilling.common.organization'), render: (r) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{r.tenantName}</Typography> },
    { id: 'module', header: t('platformBilling.common.module'), render: (r) => moduleLabel(r.module) },
    { id: 'state', header: t('platformBilling.common.state'), render: (r) => <StatusBadge tone={STATE_TONE[r.state] ?? 'neutral'} indicator={toneIndicator[STATE_TONE[r.state] ?? 'neutral']} label={t(`platformBilling.state.${r.state}`, { defaultValue: r.state })} /> },
    { id: 'paid', header: t('platformBilling.reports.paidThrough'), nowrap: true, render: (r) => <Num>{formatDate(r.paidThroughUtc, language)}</Num> },
    {
      id: 'days', header: overdue ? t('platformBilling.reports.daysOverdue') : t('platformBilling.reports.daysLeft'), numeric: true,
      // DaysLeft is negative for overdue modules (days since the paid period ended).
      render: (r) => (r.daysLeft === null ? '—' : <Num>{overdue ? Math.abs(r.daysLeft) : r.daysLeft}</Num>),
    },
    {
      id: 'price', header: t('platformBilling.reports.agreedPrice'), numeric: true,
      render: (r) => (r.agreedPrice === null ? '—' : (
        <Stack spacing={0} sx={{ alignItems: 'flex-end' }}>
          <Num>{amount(r.agreedPrice)}</Num>
          {r.billingPeriod && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t(`platformBilling.period.${r.billingPeriod}`)}</Typography>}
        </Stack>
      )),
    },
  ];
}

function RenewalsReport() {
  const { t } = useTranslation();
  const urlFilters = useUrlFilters({ within: 30 });
  const urlDays = urlFilters.filters.within;
  const withinDays = Number.isInteger(urlDays) && urlDays >= 1 && urlDays <= BILLING_LIMITS.maxReportDays ? urlDays : 30;
  const [daysText, setDaysText] = useState(String(withinDays));
  const [page, setPage] = useState(1);
  const parsed = /^\d+$/.test(daysText) ? Number(daysText) : NaN;
  const daysValid = parsed >= 1 && parsed <= BILLING_LIMITS.maxReportDays;
  const query = { withinDays, pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({ queryKey: adminBillingKeys.renewals(query), queryFn: () => adminBillingApi.getRenewals(query), placeholderData: keepPreviousData });
  const cols = useRenewalColumns(false);

  return (
    <ConsoleSurface>
      <ConsoleSection title={t('platformBilling.reports.tabRenewals')} hint={t('platformBilling.reports.renewalsHint')} ruled={false}>
      <FilterBar direction="row" sx={{ gap: 1.5, alignItems: 'flex-start' }} canClear={urlFilters.activeCount > 0}
        onClear={() => { urlFilters.clear(); setDaysText('30'); setPage(1); }}>
        <TextField size="small" label={t('platformBilling.reports.withinDays')} value={daysText} sx={{ width: 200 }}
          onChange={(e) => setDaysText(e.target.value.replace(/\D/g, '').slice(0, 3))}
          error={!daysValid} helperText={!daysValid ? t('platformBilling.reports.withinDaysInvalid') : undefined}
          slotProps={{ htmlInput: { inputMode: 'numeric', dir: 'ltr', style: { fontVariantNumeric: 'tabular-nums lining-nums' } } }} />
        <Button variant="outlined" disabled={!daysValid || parsed === withinDays} onClick={() => { urlFilters.setFilter('within', parsed); setPage(1); }}>{t('platformBilling.common.apply')}</Button>
      </FilterBar>
      <DataTable caption={t('platformBilling.reports.tabRenewals')} columns={cols} rows={q.data?.items ?? undefined} getRowId={(r) => `${r.tenantId}:${r.module}`} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.reports.renewalsEmpty')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      </ConsoleSection>
    </ConsoleSurface>
  );
}

function OverdueReport() {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const query = { pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({ queryKey: adminBillingKeys.overdue(query), queryFn: () => adminBillingApi.getOverdue(query), placeholderData: keepPreviousData });
  const cols = useRenewalColumns(true);

  return (
    <ConsoleSurface>
      <ConsoleSection title={t('platformBilling.reports.tabOverdue')} hint={t('platformBilling.reports.overdueHint')} ruled={false}>
      <DataTable caption={t('platformBilling.reports.tabOverdue')} columns={cols} rows={q.data?.items ?? undefined} getRowId={(r) => `${r.tenantId}:${r.module}`} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.reports.overdueEmpty')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      </ConsoleSection>
    </ConsoleSurface>
  );
}
