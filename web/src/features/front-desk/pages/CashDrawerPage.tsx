import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import PictureAsPdfOutlined from '@mui/icons-material/PictureAsPdfOutlined';
import PointOfSaleOutlined from '@mui/icons-material/PointOfSaleOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { FRONT_DESK_ERRORS } from '@/shared/i18n/locales/modules/frontDesk';
import { frontDeskApi, frontDeskKeys, type CashDrawerMethodLine, type CashDrawerShiftReport, type CashDrawerShiftResponse, type CashDrawerShiftStatus } from '../api/frontDeskApi';
import { useDeskContext } from '../hooks/useDeskContext';
import { DeskSection, NoBranchState, dayEndIso, dayStartIso, useUrlPage } from '../components/deskUi';

/** Plain amount (tabular figures); the currency is shown as the readout unit. */
const amountText = (n: number | null | undefined) =>
  n === null || n === undefined || Number.isNaN(n) ? '' : new Intl.NumberFormat('en-US', { maximumFractionDigits: 2, minimumFractionDigits: 2 }).format(n);

function currencyLabel(code: string | null | undefined, language: string) {
  const c = code || 'EGP';
  return language === 'ar' && c === 'EGP' ? 'ج.م.' : c;
}

/** Cash drawer: the caller's open shift at the session branch + shift history. */
export function CashDrawerPage() {
  const { t } = useTranslation();
  const ctx = useDeskContext();
  return (
    <Box>
      <PageHeader title={t('frontDesk.cash.title')} subtitle={t('frontDesk.cash.subtitle')} />
      {ctx.readOnly && <Alert severity="warning" sx={{ mb: 2 }}>{t('frontDesk.common.readOnly')}</Alert>}
      {!ctx.branchId ? (
        <DeskSection title={t('frontDesk.cash.current')}><NoBranchState /></DeskSection>
      ) : (
        <CurrentShift branchId={ctx.branchId} readOnly={ctx.readOnly} />
      )}
      <ShiftHistory branchId={ctx.branchId} isAdmin={ctx.isAdmin} />
    </Box>
  );
}

function CurrentShift({ branchId, readOnly }: { branchId: string; readOnly: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useQuery({
    queryKey: frontDeskKeys.currentShift(branchId),
    queryFn: async () => {
      try {
        return await frontDeskApi.currentShift(branchId);
      } catch (e) {
        if (e instanceof ApiError && e.code === 'CASH_DRAWER_SHIFT_NOT_FOUND') return null;
        throw e;
      }
    },
    refetchInterval: 60_000,
  });
  const [opening, setOpening] = useState(false);
  const [closing, setClosing] = useState(false);
  const open = q.data ?? null;
  return (
    <DeskSection
      id="cash-current"
      title={t('frontDesk.cash.current')}
      note={open ? <>{t('frontDesk.cash.openedAt')} <Box component="span" sx={numericSx}>{formatDateTime(open.shift.openedAtUtc, language)}</Box></> : undefined}
      actions={open ? (
        <>
          <PdfButton shiftId={open.shift.id} />
          {/* Closing is allowed while the subscription is read-only (RO-ok). */}
          <Button variant="outlined" color="warning" onClick={() => setClosing(true)}>{t('frontDesk.cash.close')}</Button>
        </>
      ) : undefined}
    >
      {q.isPending ? <LoadingState /> : q.isError ? (
        <ErrorState onRetry={() => void q.refetch()} minHeight={120} />
      ) : open === null ? (
        <EmptyState
          icon={<PointOfSaleOutlined />}
          title={t('frontDesk.cash.none')}
          description={t(readOnly ? 'frontDesk.common.readOnly' : 'uiDesk.cash.noneHint')}
          minHeight={160}
          action={<Button variant="contained" disabled={readOnly} onClick={() => setOpening(true)}>{t('frontDesk.cash.open')}</Button>}
        />
      ) : (
        <ShiftReportView report={open} />
      )}
      {opening && <OpenDialog branchId={branchId} onClose={() => setOpening(false)} />}
      {closing && open && <CloseDialog report={open} onClose={() => setClosing(false)} />}
    </DeskSection>
  );
}

function PdfButton({ shiftId, compact }: { shiftId: string; compact?: boolean }) {
  const { t } = useTranslation();
  const pdf = useApiMutation({
    mutationFn: () => frontDeskApi.shiftPdf(shiftId),
    errorCodes: FRONT_DESK_ERRORS,
    onSuccess: (blob) => saveBlob(blob, `cash-drawer-${shiftId.replace(/-/g, '')}.pdf`),
  });
  return (
    <Button
      size="small"
      variant={compact ? 'text' : 'outlined'}
      startIcon={<PictureAsPdfOutlined />}
      disabled={pdf.isPending}
      aria-label={compact ? t('uiDesk.cash.downloadShiftPdf') : undefined}
      onClick={(e) => { e.stopPropagation(); pdf.mutate(); }}
      onKeyDown={(e) => e.stopPropagation()}
    >
      {t('frontDesk.common.downloadPdf')}
    </Button>
  );
}

function ShiftReportView({ report }: { report: CashDrawerShiftReport }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const unit = currencyLabel(report.shift.currency, language);
  const closed = report.shift.status === 'Closed';
  const variance = report.shift.variance;
  const lines: [string, CashDrawerMethodLine[] | null][] = [
    [t('frontDesk.cash.collections'), report.collections], [t('frontDesk.cash.refunds'), report.refunds],
    [t('frontDesk.cash.deposits'), report.deposits], [t('frontDesk.cash.depositRefunds'), report.depositRefunds],
  ];
  const shown = lines.filter(([, l]) => l && l.length > 0);
  return (
    <Box>
      <ReadoutStrip aria-label={t('frontDesk.cash.current')} columns={{ xs: 2, sm: 3, md: closed ? 4 : 5, lg: closed ? 7 : 5 }}>
        <Readout size="md" label={t('frontDesk.cash.openingBalance')} unit={unit} value={amountText(report.shift.openingBalance)} />
        <Readout size="md" label={t('frontDesk.cash.collected')} unit={unit} value={amountText(report.cashCollected)} />
        <Readout size="md" label={t('frontDesk.cash.refunded')} unit={unit} value={amountText(report.cashRefunded)} />
        <Readout size="md" label={t('frontDesk.cash.nonCash')} unit={unit} value={amountText(report.nonCashCollected)} />
        <Readout size="md" label={t('frontDesk.cash.expected')} unit={unit} value={amountText(report.expectedCash)} />
        {closed && <Readout size="md" label={t('frontDesk.cash.counted')} unit={unit} value={amountText(report.shift.countedCash)} />}
        {closed && (
          <Readout
            size="md"
            label={t('frontDesk.cash.variance')}
            unit={unit}
            value={amountText(variance)}
            caption={variance ? t('uiDesk.cash.varianceNote') : undefined}
          />
        )}
      </ReadoutStrip>
      {shown.length > 0 && (
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0,1fr))' }, columnGap: 4, rowGap: 2, mt: 2.5 }}>
          {shown.map(([title, l]) => (
            <Box key={title} sx={{ minWidth: 0 }}>
              <Typography component="h3" sx={{ fontSize: 14, fontWeight: 600, lineHeight: '30px', borderBottom: 1, borderColor: 'divider' }}>{title}</Typography>
              <Box component="dl" sx={{ m: 0 }}>
                {l!.map((x) => (
                  <Box key={x.paymentMethod} sx={{ display: 'flex', alignItems: 'baseline', gap: 1, py: 0.75, borderBottom: 1, borderColor: 'surface.line2' }}>
                    <Box component="dt" sx={{ flex: 1, minWidth: 0, fontSize: 13.5 }}>
                      {t(`frontDesk.method.${x.paymentMethod}`, { defaultValue: x.paymentMethod })}
                      <Box component="span" sx={{ ...numericSx, color: 'text.secondary', fontSize: 12.5, marginInlineStart: 1 }}>
                        {t('uiDesk.cash.lineCount', { count: x.count })}
                      </Box>
                    </Box>
                    <Box component="dd" sx={{ m: 0, ...numericSx, fontSize: 13.5, fontWeight: 500 }}>{formatMoney(x.amount, report.shift.currency, language)}</Box>
                  </Box>
                ))}
              </Box>
            </Box>
          ))}
        </Box>
      )}
    </Box>
  );
}

function OpenDialog({ branchId, onClose }: { branchId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const [amount, setAmount] = useState('0');
  const n = Number(amount);
  const valid = amount.trim() !== '' && Number.isFinite(n) && n >= 0 && n < 100_000_000;
  const open = useApiMutation({
    mutationFn: () => frontDeskApi.openShift(branchId, n),
    invalidate: [frontDeskKeys.all], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.cash.opened', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !open.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('frontDesk.cash.open')} onClose={() => !open.isPending && onClose()} />
      <DialogContent>
        <TextField sx={{ mt: 1 }} fullWidth type="number" name="openingBalance" label={t('frontDesk.cash.openingBalance')} value={amount}
          onChange={(e) => setAmount(e.target.value)} error={!valid} helperText={!valid ? t('uiDesk.cash.amountInvalid') : t('uiDesk.cash.openingHint')}
          slotProps={{ htmlInput: { min: 0, step: '0.01', dir: 'ltr', inputMode: 'decimal' } }} />
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={open.isPending}>{t('frontDesk.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || open.isPending} onClick={() => open.mutate()}>{t('frontDesk.cash.open')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function CloseDialog({ report, onClose }: { report: CashDrawerShiftReport; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [counted, setCounted] = useState('');
  const [notes, setNotes] = useState('');
  const n = Number(counted);
  const countedOk = counted.trim() !== '' && Number.isFinite(n) && n >= 0 && n < 100_000_000;
  // Expected shown here is the running value; the server recomputes it on close.
  const differs = countedOk && Math.abs(n - report.expectedCash) > 0.0001;
  const close = useApiMutation({
    mutationFn: () => frontDeskApi.closeShift(report.shift.id, n, notes.trim() || null),
    invalidate: [frontDeskKeys.all], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.cash.closed', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !close.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('frontDesk.cash.close')} onClose={() => !close.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', py: 1, borderBottom: 1, borderColor: 'divider' }}>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('frontDesk.cash.expected')}</Typography>
            <Typography sx={{ ...numericSx, fontSize: 18, fontWeight: 600 }}>{formatMoney(report.expectedCash, report.shift.currency, language)}</Typography>
          </Box>
          <TextField required type="number" name="countedCash" label={t('frontDesk.cash.counted')} value={counted} onChange={(e) => setCounted(e.target.value)}
            slotProps={{ htmlInput: { min: 0, step: '0.01', dir: 'ltr', inputMode: 'decimal' } }} />
          {differs && (
            <Alert severity="warning" variant="outlined">
              {t('frontDesk.cash.variance')}: <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{formatMoney(n - report.expectedCash, report.shift.currency, language)}</Box>
            </Alert>
          )}
          <TextField multiline minRows={2} required={differs} name="closingNotes" label={t('frontDesk.cash.notes')} value={notes} onChange={(e) => setNotes(e.target.value.slice(0, 1000))}
            helperText={differs ? t('frontDesk.cash.notesRequired') : undefined} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={close.isPending}>{t('frontDesk.common.cancel')}</Button>
        <Button variant="contained" color="warning" disabled={!countedOk || (differs && !notes.trim()) || close.isPending} onClick={() => close.mutate()}>{t('frontDesk.cash.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}

const SHIFT_STATUSES: readonly CashDrawerShiftStatus[] = ['Open', 'Closed'];

function ShiftHistory({ branchId, isAdmin }: { branchId: string | null; isAdmin: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useDeskContext();
  const f = useUrlFilters({ status: '', from: '', to: '', cashier: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const [viewing, setViewing] = useState<string | null>(null);
  const status = SHIFT_STATUSES.includes(f.filters.status as CashDrawerShiftStatus) ? (f.filters.status as CashDrawerShiftStatus) : undefined;
  const rangeBad = Boolean(f.filters.from && f.filters.to && f.filters.from > f.filters.to);
  const query = {
    pageNumber: page, pageSize: 20, hospitalCenterId: branchId ?? undefined, status,
    from: dayStartIso(f.filters.from), to: dayEndIso(f.filters.to),
    // Reception is always limited to its own shifts by the backend, so the cashier filter is TenantAdmin-only.
    cashierUserId: isAdmin && f.filters.cashier ? f.filters.cashier : undefined,
  };
  const q = useQuery({ queryKey: frontDeskKeys.shifts(query), queryFn: () => frontDeskApi.listShifts(query), placeholderData: keepPreviousData, enabled: !rangeBad });
  // Cashiers: the organization's reception staff (TenantAdmin can list staff) plus the admin themself.
  const staff = useQuery({
    queryKey: ['front-desk', 'cashiers'],
    queryFn: () => tenantStaffApi.listTenantStaff({ role: 'Reception', pageSize: 50 }),
    enabled: isAdmin,
    staleTime: 5 * 60_000,
  });
  const cashiers = useMemo(() => {
    const list = (staff.data?.items ?? []).map((s) => ({ id: s.id, name: s.fullName }));
    if (ctx.userId && !list.some((c) => c.id === ctx.userId)) list.unshift({ id: ctx.userId, name: ctx.fullName ?? t('uiDesk.cash.me') });
    return list;
  }, [staff.data, ctx.userId, ctx.fullName, t]);
  const cashierName = useMemo(() => new Map(cashiers.map((c) => [c.id, c.name])), [cashiers]);
  const unit = (s: CashDrawerShiftResponse) => currencyLabel(s.currency, language);
  const money = (s: CashDrawerShiftResponse, v: number | null) => (v === null ? '—' : `${amountText(v)} ${unit(s)}`);
  const cols: Column<CashDrawerShiftResponse>[] = [
    { id: 'opened', header: t('frontDesk.cash.openedAt'), nowrap: true, render: (s) => <Box component="span" sx={numericSx}>{formatDateTime(s.openedAtUtc, language)}</Box> },
    { id: 'closed', header: t('frontDesk.cash.closedAt'), nowrap: true, render: (s) => <Box component="span" sx={numericSx}>{s.closedAtUtc ? formatDateTime(s.closedAtUtc, language) : '—'}</Box> },
    ...(isAdmin ? [{ id: 'cashier', header: t('frontDesk.cash.cashier'), render: (s: CashDrawerShiftResponse) => cashierName.get(s.cashierUserId) ?? '—' }] : []),
    {
      id: 'status', header: t('frontDesk.common.status'),
      render: (s) => <StatusBadge tone={s.status === 'Open' ? 'info' : 'neutral'} indicator={s.status === 'Open' ? 'dot' : 'ring'} label={t(`frontDesk.cash.${s.status}`)} />,
    },
    { id: 'opening', header: t('frontDesk.cash.openingBalance'), numeric: true, nowrap: true, render: (s) => money(s, s.openingBalance) },
    { id: 'expected', header: t('frontDesk.cash.expected'), numeric: true, nowrap: true, render: (s) => money(s, s.expectedCash) },
    { id: 'counted', header: t('frontDesk.cash.counted'), numeric: true, nowrap: true, render: (s) => money(s, s.countedCash) },
    {
      id: 'variance', header: t('frontDesk.cash.variance'), numeric: true, nowrap: true,
      render: (s) => <Box component="span" sx={{ fontWeight: s.variance ? 600 : 400, color: s.variance ? 'status.warn' : 'text.primary' }}>{money(s, s.variance)}</Box>,
    },
    { id: 'pdf', header: t('uiDesk.cash.report'), align: 'end', render: (s) => <PdfButton shiftId={s.id} compact /> },
  ];
  const filtered = f.activeCount > 0;
  return (
    <DeskSection id="cash-history" title={t('frontDesk.cash.history')} note={!isAdmin ? t('frontDesk.cash.ownOnly') : undefined}>
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={filtered}>
        <Stack direction="row" role="group" aria-label={t('frontDesk.common.status')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('frontDesk.common.all')} selected={!status} onClick={() => f.setFilter('status', '')} />
          <FilterChip label={t('frontDesk.cash.Open')} indicator="dot" tone="info" selected={status === 'Open'} onClick={() => f.setFilter('status', 'Open')} />
          <FilterChip label={t('frontDesk.cash.Closed')} indicator="ring" tone="neutral" selected={status === 'Closed'} onClick={() => f.setFilter('status', 'Closed')} />
        </Stack>
        <TextField size="small" type="date" name="from" label={t('uiDesk.cash.openedFrom')} value={f.filters.from} onChange={(e) => f.setFilter('from', e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: f.filters.to || undefined } }} sx={{ width: 170 }} />
        <TextField size="small" type="date" name="to" label={t('uiDesk.cash.openedTo')} value={f.filters.to} onChange={(e) => f.setFilter('to', e.target.value)}
          error={rangeBad} helperText={rangeBad ? t('uiDesk.rangeInvalid') : undefined}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: f.filters.from || undefined } }} sx={{ width: 170 }} />
        {isAdmin && (
          <TextField select size="small" name="cashier" label={t('frontDesk.cash.cashier')} value={cashierName.has(f.filters.cashier) || !f.filters.cashier ? f.filters.cashier : ''}
            onChange={(e) => f.setFilter('cashier', e.target.value)} sx={{ minWidth: 200 }}
            helperText={staff.isError ? t('uiDesk.cash.cashiersFailed') : undefined} error={staff.isError}>
            <MenuItem value="">{t('uiDesk.cash.allCashiers')}</MenuItem>
            {cashiers.map((c) => <MenuItem key={c.id} value={c.id}>{c.name}</MenuItem>)}
          </TextField>
        )}
      </FilterBar>
      <DataTable columns={cols} rows={rangeBad ? [] : q.data?.items ?? undefined} getRowId={(s) => s.id} loading={!rangeBad && q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} onRowClick={(s) => setViewing(s.id)}
        emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('frontDesk.cash.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('uiDesk.cash.emptyHint')}
        emptyAction={filtered ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button> : undefined}
        footer={q.data && !rangeBad ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      {viewing && <ShiftDialog shiftId={viewing} onClose={() => setViewing(null)} />}
    </DeskSection>
  );
}

function ShiftDialog({ shiftId, onClose }: { shiftId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const q = useQuery({ queryKey: frontDeskKeys.shift(shiftId), queryFn: () => frontDeskApi.getShift(shiftId) });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <FormDialogHeader title={t('frontDesk.cash.title')} onClose={onClose} />
      <DialogContent>
        {q.isPending ? <LoadingState /> : q.isError ? <ErrorState onRetry={() => void q.refetch()} /> : (
          <>
            <ShiftReportView report={q.data} />
            {q.data.shift.closingNotes && (
              <Box sx={{ mt: 2.5 }}>
                <Typography component="h3" sx={{ fontSize: 14, fontWeight: 600, lineHeight: '30px', borderBottom: 1, borderColor: 'divider' }}>{t('frontDesk.cash.notes')}</Typography>
                <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap', pt: 1 }}>{q.data.shift.closingNotes}</Typography>
              </Box>
            )}
          </>
        )}
      </DialogContent>
      <DialogActions>
        <PdfButton shiftId={shiftId} />
        <Button variant="outlined" onClick={onClose}>{t('uiDesk.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
