import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControl,
  FormControlLabel,
  FormLabel,
  MenuItem,
  Radio,
  RadioGroup,
  Stack,
  Tab,
  Tabs,
  TextField,
  Typography,
} from '@mui/material';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useLocation } from 'react-router-dom';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { Pager } from '@/shared/components/Pager';
import { Readout } from '@/shared/components/Readout';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { ApiError } from '@/shared/api/errors';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import { ADMIN_PAYOUTS_ERRORS } from '@/shared/i18n/locales/modules/adminPayouts';
import type { StatusTone } from '@/shared/types/common';
import {
  MAX_GATEWAY_REFERENCE_LENGTH,
  MAX_REASON_LENGTH,
  PAYOUT_STATUSES,
  adminPayoutApi,
  adminPayoutKeys,
  currentMonthRange,
  dateRangeToInstants,
  type CommissionGroupBy,
  type CommissionRow,
  type ConsultantBalanceRow,
  type PayoutListQuery,
  type PayoutResolution,
  type PayoutResponse,
  type PayoutStatus,
  type PayoutStatusRow,
} from '../api/adminPayoutApi';
import { useConsultantOptions } from '../hooks/useAdminConsultants';
import { toneIndicator } from '../components/toneIndicator';

type PayoutsTab = 'queue' | 'commission' | 'payouts' | 'balances';
const PAYOUT_TABS: readonly PayoutsTab[] = ['queue', 'commission', 'payouts', 'balances'];

const PAGE_SIZE = 20;

const payoutStatusTone: Record<PayoutStatus, StatusTone> = {
  Pending: 'neutral',
  Processing: 'info',
  Paid: 'success',
  Failed: 'error',
  RequiresManualReview: 'warning',
};

const tabular = { fontVariantNumeric: 'tabular-nums' } as const;

/** URL state of the page: the open tab plus the queue's filters. */
const URL_DEFAULTS = { tab: 'queue', consultantUserId: '', status: '', from: '', to: '' };
const QUEUE_FILTER_KEYS = ['consultantUserId', 'status', 'from', 'to'] as const;

/**
 * Consultant payouts (SuperAdmin; every endpoint is on the
 * Policies.SuperAdmin `/api/admin` group of ConsultantPayoutEndpoints.cs):
 * the payouts queue with manual-review resolution, and the commission,
 * payouts-by-status and consultant-balance reports. The open tab and the
 * queue filters (consultant, status, created range) live in the URL;
 * `?consultantUserId=` pre-filters the queue to one consultant (linked
 * from the consultants list) and the consultant picker sets it.
 */
export function ConsultantPayoutsPage() {
  const { t } = useTranslation();
  const location = useLocation();
  const url = useUrlFilters(URL_DEFAULTS);
  const tab: PayoutsTab = (PAYOUT_TABS as readonly string[]).includes(url.filters.tab) ? (url.filters.tab as PayoutsTab) : 'queue';
  const stateName = (location.state as { consultantName?: string | null } | null)?.consultantName ?? null;
  const [consultantName, setConsultantName] = useState<string | null>(stateName);

  // One URL update (tab + consultant together): two separate updates in the same tick would not compose.
  const filterByConsultant = (userId: string, name: string | null) => {
    setConsultantName(name);
    url.setFilters({ tab: 'queue', consultantUserId: userId });
  };

  return (
    <Box>
      <PageHeader
        title={t('adminPayouts.payouts.title')}
        subtitle={t('adminPayouts.payouts.subtitle')}
        tabs={
          <Tabs
            value={tab}
            onChange={(_, v: PayoutsTab) => url.setFilter('tab', v)}
            variant="scrollable"
            allowScrollButtonsMobile
            aria-label={t('adminPayouts.payouts.title')}
          >
            <Tab value="queue" label={t('adminPayouts.payouts.tabs.queue')} />
            <Tab value="commission" label={t('adminPayouts.payouts.tabs.commission')} />
            <Tab value="payouts" label={t('adminPayouts.payouts.tabs.payouts')} />
            <Tab value="balances" label={t('adminPayouts.payouts.tabs.balances')} />
          </Tabs>
        }
      />
      {tab === 'queue' && (
        <PayoutsQueue
          consultantUserId={url.filters.consultantUserId}
          consultantName={consultantName}
          status={url.filters.status as PayoutStatus | ''}
          fromDate={url.filters.from}
          toDate={url.filters.to}
          onChange={({ consultantName: pickedName, ...rest }) => {
            if (rest.consultantUserId !== undefined) setConsultantName(pickedName ?? null);
            url.setFilters(rest);
          }}
          onClear={() => {
            setConsultantName(null);
            url.setFilters(Object.fromEntries(QUEUE_FILTER_KEYS.map((k) => [k, ''])));
          }}
        />
      )}
      {tab === 'commission' && <CommissionReport />}
      {tab === 'payouts' && <PayoutsReport />}
      {tab === 'balances' && <BalancesReport onViewPayouts={(r) => filterByConsultant(r.consultantUserId, r.consultantName)} />}
    </Box>
  );
}

/* ------------------------------------------------------------------ */
/* Payouts queue                                                        */
/* ------------------------------------------------------------------ */

/** One local calendar date -> its local-midnight ISO instant (optionally the next day's). */
function dayToIso(value: string, nextDay = false): string | undefined {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value);
  if (!m) return undefined;
  return new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]) + (nextDay ? 1 : 0)).toISOString();
}

interface QueuePatch {
  consultantUserId?: string;
  consultantName?: string | null;
  status?: string;
  from?: string;
  to?: string;
}

interface ConsultantOption {
  userId: string;
  label: string;
}

function PayoutsQueue({ consultantUserId, consultantName, status, fromDate, toDate, onChange, onClear }: {
  consultantUserId: string;
  consultantName: string | null;
  status: PayoutStatus | '';
  fromDate: string;
  toDate: string;
  onChange: (patch: QueuePatch) => void;
  onClear: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const [resolving, setResolving] = useState<PayoutResponse | null>(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const consultants = useConsultantOptions(pickerOpen || consultantUserId !== '');

  const update = (patch: QueuePatch) => {
    onChange(patch);
    setPage(1);
  };

  const from = dayToIso(fromDate);
  const to = dayToIso(toDate, true);
  const rangeValid = !from || !to || to > from;
  const query: PayoutListQuery = {
    pageNumber: page,
    pageSize: PAGE_SIZE,
    status: status || undefined,
    consultantUserId: consultantUserId || undefined,
    from,
    to,
  };
  const q = useQuery({
    queryKey: adminPayoutKeys.list(query),
    queryFn: () => adminPayoutApi.listPayouts(query),
    placeholderData: keepPreviousData,
    enabled: rangeValid,
  });

  const options: ConsultantOption[] = (consultants.data ?? [])
    .filter((c) => typeof c.userId === 'string')
    .map((c) => ({ userId: c.userId, label: c.fullName ?? c.syndicateLicenseNumber ?? c.userId }));
  const selectedOption: ConsultantOption | null = consultantUserId
    ? (options.find((o) => o.userId.toLowerCase() === consultantUserId.toLowerCase()) ?? {
        userId: consultantUserId,
        label: consultantName ?? q.data?.items?.[0]?.consultantName ?? consultantUserId,
      })
    : null;
  const filtersSet = Boolean(consultantUserId || status || fromDate || toDate);

  const cols: Column<PayoutResponse>[] = [
    {
      id: 'consultant',
      header: t('adminPayouts.payouts.columns.consultant'),
      render: (p) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{p.consultantName}</Typography>,
    },
    {
      id: 'period',
      header: t('adminPayouts.payouts.columns.period'),
      nowrap: true,
      render: (p) => (
        <Box component="span" sx={tabular}>
          {formatDate(p.periodStartUtc, language)} – {formatDate(p.periodEndUtc, language)}
        </Box>
      ),
    },
    {
      id: 'amount',
      header: t('adminPayouts.payouts.columns.amount'),
      numeric: true,
      nowrap: true,
      render: (p) => formatMoney(p.amount, p.currency, language),
    },
    {
      id: 'method',
      header: t('adminPayouts.payouts.columns.method'),
      nowrap: true,
      render: (p) => (
        <span>
          {t(`adminPayouts.payouts.methods.${p.method}`)}{' '}
          <Box component="span" dir="ltr" sx={{ color: 'text.secondary', ...tabular }}>•••• {p.accountMaskedSuffix}</Box>
        </span>
      ),
    },
    {
      id: 'status',
      header: t('adminPayouts.payouts.columns.status'),
      render: (p) => (
        <Stack spacing={0.25} sx={{ alignItems: 'flex-start' }}>
          <StatusBadge
            tone={payoutStatusTone[p.status]}
            indicator={toneIndicator[payoutStatusTone[p.status]]}
            label={t(`adminPayouts.payouts.statuses.${p.status}`)}
          />
          {p.failureCode && (
            <Typography variant="caption" dir="ltr" sx={{ color: 'text.secondary' }}>{p.failureCode}</Typography>
          )}
        </Stack>
      ),
    },
    {
      id: 'gateway',
      header: t('adminPayouts.payouts.columns.gateway'),
      render: (p) => (p.gatewayPayoutId ? <Box component="span" dir="ltr" sx={tabular}>{p.gatewayPayoutId}</Box> : '—'),
    },
    {
      id: 'created',
      header: t('adminPayouts.payouts.columns.created'),
      nowrap: true,
      numeric: true,
      render: (p) => formatDateTime(p.createdAtUtc, language),
    },
    {
      id: 'act',
      header: '',
      align: 'end',
      render: (p) =>
        p.status === 'RequiresManualReview' ? (
          <Button size="small" variant="outlined" onClick={() => setResolving(p)}>{t('adminPayouts.payouts.resolve')}</Button>
        ) : p.resolutionReason ? (
          <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>{p.resolutionReason}</Typography>
        ) : null,
    },
  ];

  return (
    <>
      <Alert severity="info" sx={{ mb: 2 }}>{t('adminPayouts.payouts.attention')}</Alert>
      <FilterBar
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: { sm: 'flex-start' } }}
        onClear={() => {
          onClear();
          setPage(1);
        }}
        canClear={filtersSet}
        clearLabel={consultantUserId && !status && !fromDate && !toDate ? t('adminPayouts.payouts.clearConsultant') : undefined}
      >
        <Autocomplete<ConsultantOption>
          size="small"
          sx={{ minWidth: 240, flex: { sm: '0 1 300px' } }}
          options={options}
          value={selectedOption}
          open={pickerOpen}
          onOpen={() => setPickerOpen(true)}
          onClose={() => setPickerOpen(false)}
          loading={consultants.isFetching}
          loadingText={t('uiPlatform.payouts.consultantLoading')}
          noOptionsText={t('uiPlatform.payouts.consultantNoOptions')}
          isOptionEqualToValue={(a, b) => a.userId === b.userId}
          getOptionLabel={(o) => o.label}
          getOptionKey={(o) => o.userId}
          onChange={(_, o) => update({ consultantUserId: o?.userId ?? '', consultantName: o?.label ?? null })}
          renderInput={(params) => (
            <TextField
              {...params}
              label={t('uiPlatform.payouts.consultant')}
              placeholder={consultantUserId ? undefined : t('uiPlatform.payouts.consultantPlaceholder')}
              slotProps={{ ...params.slotProps, htmlInput: { ...params.slotProps.htmlInput, dir: 'auto', autoComplete: 'off' } }}
            />
          )}
        />
        <TextField
          select
          size="small"
          label={t('adminPayouts.payouts.status')}
          value={status}
          onChange={(e) => update({ status: e.target.value })}
          sx={{ minWidth: 180 }}
        >
          <MenuItem value="">{t('adminPayouts.common.all')}</MenuItem>
          {PAYOUT_STATUSES.map((s) => (
            <MenuItem key={s} value={s} sx={{ gap: 1 }}>
              <StatusIndicator tone={payoutStatusTone[s]} shape={toneIndicator[payoutStatusTone[s]]} />
              {t(`adminPayouts.payouts.statuses.${s}`)}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          type="date"
          size="small"
          label={t('adminPayouts.common.from')}
          value={fromDate}
          onChange={(e) => update({ from: e.target.value })}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
        />
        <TextField
          type="date"
          size="small"
          label={t('adminPayouts.common.to')}
          value={toDate}
          onChange={(e) => update({ to: e.target.value })}
          error={!rangeValid}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
        />
      </FilterBar>
      {!rangeValid && <Alert severity="warning" sx={{ mb: 2 }}>{t('adminPayouts.common.invalidRange')}</Alert>}
      <DataTable
        columns={cols}
        rows={rangeValid ? (q.data?.items ?? undefined) : []}
        getRowId={(p) => p.id}
        loading={rangeValid && q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
        emptyTitle={t('adminPayouts.payouts.empty')}
        emptyDescription={filtersSet ? t('uiCommon.emptyFiltered') : undefined}
        footer={q.data && rangeValid ? (
          <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} disabled={q.isFetching} onChange={setPage} />
        ) : undefined}
      />
      {resolving && <ResolvePayoutDialog payout={resolving} onClose={() => setResolving(null)} />}
    </>
  );
}

/**
 * POST /api/admin/payouts/{id}/resolve — RequiresManualReview only. Paid
 * keeps the balance claimed (the optional gateway reference becomes the
 * gateway payout id); Failed returns the amount to the consultant.
 */
function ResolvePayoutDialog({ payout, onClose }: { payout: PayoutResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [outcome, setOutcome] = useState<PayoutResolution>('Paid');
  const [gatewayReference, setGatewayReference] = useState('');
  const [reason, setReason] = useState('');
  const qc = useQueryClient();
  const resolve = useApiMutation<void, PayoutResponse>({
    mutationFn: () =>
      adminPayoutApi.resolvePayout(payout.id, {
        outcome,
        gatewayReference: outcome === 'Paid' && gatewayReference.trim() ? gatewayReference.trim() : null,
        reason: reason.trim(),
      }),
    invalidate: [adminPayoutKeys.all],
    errorCodes: ADMIN_PAYOUTS_ERRORS,
    success: (r) => t(r.status === 'Paid' ? 'adminPayouts.payouts.resolvedPaid' : 'adminPayouts.payouts.resolvedFailed'),
    onSuccess: onClose,
  });
  const canSave = reason.trim().length > 0 && !resolve.isPending;
  // A 404 / 409 (PAYOUT_NOT_FOUND, PAYOUT_NOT_RESOLVABLE, CONCURRENCY_CONFLICT)
  // means the row is stale: refresh the queue so it shows the real status.
  const submit = () =>
    resolve.mutate(undefined, {
      onError: (e) => {
        if (e instanceof ApiError && (e.status === 404 || e.status === 409)) {
          void qc.invalidateQueries({ queryKey: adminPayoutKeys.all });
        }
      },
    });

  return (
    <Dialog open onClose={resolve.isPending ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('adminPayouts.payouts.resolveTitle', { name: payout.consultantName })} onClose={resolve.isPending ? undefined : onClose} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Alert severity="warning">{t('adminPayouts.payouts.resolveHint')}</Alert>
          <Typography variant="body2">
            <Box component="span" sx={{ fontWeight: 600, ...tabular }}>{formatMoney(payout.amount, payout.currency, language)}</Box>
            {' · '}
            {t(`adminPayouts.payouts.methods.${payout.method}`)}{' '}
            <Box component="span" dir="ltr">•••• {payout.accountMaskedSuffix}</Box>
            {payout.failureCode && (
              <>
                {' · '}
                <Box component="span" dir="ltr">{payout.failureCode}</Box>
              </>
            )}
          </Typography>
          <FormControl>
            <FormLabel id="resolve-outcome-label">{t('adminPayouts.payouts.outcome')}</FormLabel>
            <RadioGroup
              aria-labelledby="resolve-outcome-label"
              value={outcome}
              onChange={(e) => setOutcome(e.target.value as PayoutResolution)}
            >
              <FormControlLabel value="Paid" control={<Radio />} label={t('adminPayouts.payouts.outcomePaid')} />
              <FormControlLabel value="Failed" control={<Radio />} label={t('adminPayouts.payouts.outcomeFailed')} />
            </RadioGroup>
          </FormControl>
          {outcome === 'Paid' && (
            <TextField
              fullWidth
              label={t('adminPayouts.payouts.gatewayReference')}
              helperText={t('adminPayouts.payouts.gatewayReferenceHint')}
              value={gatewayReference}
              onChange={(e) => setGatewayReference(e.target.value.slice(0, MAX_GATEWAY_REFERENCE_LENGTH))}
              slotProps={{ htmlInput: { dir: 'ltr', maxLength: MAX_GATEWAY_REFERENCE_LENGTH } }}
            />
          )}
          <TextField
            fullWidth
            required
            multiline
            minRows={2}
            label={t('adminPayouts.common.reason')}
            helperText={t('adminPayouts.common.reasonHint')}
            value={reason}
            onChange={(e) => setReason(e.target.value.slice(0, MAX_REASON_LENGTH))}
            slotProps={{ htmlInput: { dir: 'auto', maxLength: MAX_REASON_LENGTH } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={resolve.isPending} color="inherit">{t('adminPayouts.common.cancel')}</Button>
        <Button variant="contained" color={outcome === 'Failed' ? 'error' : 'primary'} disabled={!canSave} onClick={submit}>
          {t('adminPayouts.payouts.resolveSubmit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/* ------------------------------------------------------------------ */
/* Reports                                                              */
/* ------------------------------------------------------------------ */

function useReportRange() {
  const [range, setRange] = useState(currentMonthRange);
  return { range, setRange, instants: dateRangeToInstants(range.from, range.to) };
}

function RangeFields({ range, onChange, invalid }: {
  range: { from: string; to: string };
  onChange: (r: { from: string; to: string }) => void;
  invalid: boolean;
}) {
  const { t } = useTranslation();
  return (
    <>
      <TextField
        type="date"
        size="small"
        required
        label={t('adminPayouts.common.from')}
        value={range.from}
        onChange={(e) => onChange({ ...range, from: e.target.value })}
        error={invalid}
        slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
      />
      <TextField
        type="date"
        size="small"
        required
        label={t('adminPayouts.common.to')}
        value={range.to}
        onChange={(e) => onChange({ ...range, to: e.target.value })}
        error={invalid}
        slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
      />
    </>
  );
}

/** GET /api/admin/reports/commission — by UTC month or by consultant. */
function CommissionReport() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { range, setRange, instants } = useReportRange();
  const [groupBy, setGroupBy] = useState<CommissionGroupBy>('month');
  const [page, setPage] = useState(1);
  const query = instants ? { ...instants, groupBy, pageNumber: page, pageSize: PAGE_SIZE } : null;
  const q = useQuery({
    queryKey: query ? adminPayoutKeys.commissionReport(query) : ['admin', 'payouts', 'report', 'commission', 'invalid'],
    queryFn: () => (query ? adminPayoutApi.commissionReport(query) : Promise.reject(new Error('invalid range'))),
    enabled: query !== null,
    placeholderData: keepPreviousData,
  });
  const currency = q.data?.currency;
  const m = (v: number) => formatMoney(v, currency, language);

  const cols: Column<CommissionRow>[] = [
    {
      id: 'label',
      header: t('adminPayouts.reports.commissionColumns.label'),
      render: (r) => (q.data?.groupBy === 'month' ? <Box component="span" dir="ltr" sx={tabular}>{r.label}</Box> : <span dir="auto">{r.label}</span>),
    },
    { id: 'count', header: t('adminPayouts.reports.commissionColumns.consultations'), numeric: true, render: (r) => r.consultationsPaid },
    { id: 'gross', header: t('adminPayouts.reports.commissionColumns.gross'), numeric: true, nowrap: true, render: (r) => m(r.gross) },
    { id: 'refunded', header: t('adminPayouts.reports.commissionColumns.refunded'), numeric: true, nowrap: true, render: (r) => m(r.refunded) },
    { id: 'commission', header: t('adminPayouts.reports.commissionColumns.commission'), numeric: true, nowrap: true, render: (r) => m(r.commission) },
  ];

  return (
    <>
      <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, flexWrap: 'wrap' }}>
        <RangeFields range={range} onChange={(r) => { setRange(r); setPage(1); }} invalid={!instants} />
        <TextField
          select
          size="small"
          label={t('adminPayouts.reports.groupBy')}
          value={groupBy}
          onChange={(e) => { setGroupBy(e.target.value as CommissionGroupBy); setPage(1); }}
          sx={{ minWidth: 160 }}
        >
          <MenuItem value="month">{t('adminPayouts.reports.byMonth')}</MenuItem>
          <MenuItem value="consultant">{t('adminPayouts.reports.byConsultant')}</MenuItem>
        </TextField>
      </FilterBar>
      {!instants && <Alert severity="warning" sx={{ mb: 2 }}>{t('adminPayouts.common.invalidRange')}</Alert>}
      {instants && q.data && (
        <Box sx={{ mb: 2, pb: 2, borderBottom: '1px solid', borderColor: 'divider' }}>
          <Readout label={t('adminPayouts.reports.totalCommission')} value={formatMoney(q.data.totalCommission, q.data.currency, language)} size="md" />
        </Box>
      )}
      <DataTable
        columns={cols}
        rows={instants ? (q.data?.rows.items ?? undefined) : []}
        getRowId={(r) => r.key}
        loading={Boolean(instants) && q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
        emptyTitle={t('adminPayouts.reports.emptyCommission')}
        footer={instants && q.data ? (
          <Pager pageNumber={q.data.rows.pageNumber} totalPages={q.data.rows.totalPages} totalCount={q.data.rows.totalCount} disabled={q.isFetching} onChange={setPage} />
        ) : undefined}
      />
    </>
  );
}

/** GET /api/admin/reports/payouts — count and amount per payout status. */
function PayoutsReport() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { range, setRange, instants } = useReportRange();
  const q = useQuery({
    queryKey: instants ? adminPayoutKeys.payoutsReport(instants) : ['admin', 'payouts', 'report', 'payouts', 'invalid'],
    queryFn: () => (instants ? adminPayoutApi.payoutsReport(instants) : Promise.reject(new Error('invalid range'))),
    enabled: instants !== null,
    placeholderData: keepPreviousData,
  });
  const cols: Column<PayoutStatusRow>[] = [
    {
      id: 'status',
      header: t('adminPayouts.reports.payoutColumns.status'),
      render: (r) => (
        <StatusBadge
          tone={payoutStatusTone[r.status]}
          indicator={toneIndicator[payoutStatusTone[r.status]]}
          label={t(`adminPayouts.payouts.statuses.${r.status}`)}
        />
      ),
    },
    { id: 'count', header: t('adminPayouts.reports.payoutColumns.count'), numeric: true, render: (r) => r.count },
    {
      id: 'amount',
      header: t('adminPayouts.reports.payoutColumns.amount'),
      numeric: true,
      nowrap: true,
      render: (r) => formatMoney(r.amount, q.data?.currency, language),
    },
  ];
  return (
    <>
      <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
        <RangeFields range={range} onChange={setRange} invalid={!instants} />
      </FilterBar>
      {!instants && <Alert severity="warning" sx={{ mb: 2 }}>{t('adminPayouts.common.invalidRange')}</Alert>}
      <DataTable
        columns={cols}
        rows={instants ? q.data?.byStatus : []}
        getRowId={(r) => r.status}
        loading={Boolean(instants) && q.isPending}
        fetching={q.isFetching}
        error={q.isError}
        onRetry={() => void q.refetch()}
      />
    </>
  );
}

/** GET /api/admin/reports/consultant-balances — consultants with a non-zero balance. */
function BalancesReport({ onViewPayouts }: { onViewPayouts: (row: ConsultantBalanceRow) => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const query = { pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({
    queryKey: adminPayoutKeys.balances(query),
    queryFn: () => adminPayoutApi.balancesReport(query),
    placeholderData: keepPreviousData,
  });
  const now = Date.now();
  const cols: Column<ConsultantBalanceRow>[] = [
    {
      id: 'consultant',
      header: t('adminPayouts.reports.balanceColumns.consultant'),
      render: (r) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{r.consultantName}</Typography>,
    },
    {
      id: 'pending',
      header: t('adminPayouts.reports.balanceColumns.pending'),
      numeric: true,
      nowrap: true,
      render: (r) => formatMoney(r.pendingAmount, r.currency, language),
    },
    {
      id: 'available',
      header: t('adminPayouts.reports.balanceColumns.available'),
      numeric: true,
      nowrap: true,
      render: (r) => <Box component="span" sx={{ fontWeight: 600 }}>{formatMoney(r.availableAmount, r.currency, language)}</Box>,
    },
    {
      id: 'hold',
      header: t('adminPayouts.reports.balanceColumns.hold'),
      render: (r) => (r.onPayoutHold ? <StatusBadge tone="warning" indicator="diamond" label={t('adminPayouts.reports.onHold')} /> : '—'),
    },
    {
      id: 'account',
      header: t('adminPayouts.reports.balanceColumns.account'),
      render: (r) => {
        if (!r.hasPayoutAccount) return <StatusBadge tone="error" indicator="square" label={t('adminPayouts.reports.noAccount')} />;
        const usableFrom = r.payoutAccountUsableFromUtc;
        return usableFrom && new Date(usableFrom).getTime() > now ? (
          <StatusBadge tone="info" indicator="ring" label={t('adminPayouts.reports.accountUsableFrom', { date: formatDateTime(usableFrom, language) })} />
        ) : (
          <StatusBadge tone="success" indicator="dot" label={t('adminPayouts.reports.accountReady')} />
        );
      },
    },
    {
      id: 'commission',
      header: t('adminPayouts.reports.balanceColumns.commission'),
      numeric: true,
      render: (r) =>
        r.commissionPercent === null ? (
          <StatusBadge tone="error" indicator="square" label={t('adminPayouts.common.notSet')} />
        ) : (
          <Box component="span" dir="ltr" sx={tabular}>{r.commissionPercent}%</Box>
        ),
    },
    {
      id: 'act',
      header: '',
      align: 'end',
      render: (r) => <Button size="small" onClick={() => onViewPayouts(r)}>{t('adminPayouts.history.viewPayouts')}</Button>,
    },
  ];
  return (
    <DataTable
      columns={cols}
      rows={q.data?.items ?? undefined}
      getRowId={(r) => r.consultantUserId}
      loading={q.isPending}
      fetching={q.isFetching}
      error={q.isError}
      onRetry={() => void q.refetch()}
      emptyTitle={t('adminPayouts.reports.emptyBalances')}
      footer={q.data ? (
        <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} disabled={q.isFetching} onChange={setPage} />
      ) : undefined}
    />
  );
}
