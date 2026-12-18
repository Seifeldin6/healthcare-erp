import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, Grid, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import {
  ADMINISTRATION_OUTCOMES, MEDICATION_ROUTES, inpatientApi, inpatientKeys,
  type AdministrationOutcome, type AdmissionResponse, type DoseStatus, type MedicationAdministrationResponse,
  type MedicationDoseResponse, type MedicationOrderResponse, type MedicationRoute, type MedicationSafetyFlagResponse, type MedicationScheduleType,
} from '../../api/inpatientApi';
import { useAdmissionPerms } from '../../hooks/useAdmissionPerms';
import { useDoctorOptions, useInpatientContext } from '../../hooks/useInpatientContext';
import { CODE_PATTERN, INPATIENT_ERRORS, formatDayHeading, formatTime, fromDateTimeInput, localDayKey, numOrNull, toDateTimeInput } from '../inpatientUi';
import { ChartQueryState, ChartSection, CorrectionTag, Empty, useChartQuery } from './chartShared';

const DOSE_TONE: Record<DoseStatus, 'success' | 'warning' | 'error' | 'info' | 'neutral'> = {
  Upcoming: 'neutral', Due: 'warning', Overdue: 'error', Given: 'success', Held: 'info', Refused: 'info', NotAvailable: 'info',
};
const DOSE_SHAPE: Record<DoseStatus, 'dot' | 'diamond' | 'ring' | 'square'> = {
  Upcoming: 'ring', Due: 'diamond', Overdue: 'dot', Given: 'dot', Held: 'square', Refused: 'square', NotAvailable: 'square',
};

const H = 3_600_000;
/** The server's schedule window: default now−12 h … now+24 h, at most 7 days long. */
function scheduleWindow(from: string, to: string): { fromUtc?: string; toUtc?: string; ok: boolean } {
  const f = fromDateTimeInput(from);
  const tt = fromDateTimeInput(to);
  if (!f && !tt) return { ok: true };
  const now = Date.now();
  const fromMs = f ? Date.parse(f) : now - 12 * H;
  const toMs = tt ? Date.parse(tt) : now + 24 * H;
  const ok = Number.isFinite(fromMs) && Number.isFinite(toMs) && toMs > fromMs && toMs - fromMs <= 7 * 24 * H;
  return { fromUtc: f ?? undefined, toUtc: tt ?? undefined, ok };
}

/** Small tag for medication safety properties (high-alert, time-critical). */
function MedTag({ tone, label }: { tone: 'warning' | 'info'; label: string }) {
  return <StatusBadge tone={tone} indicator={tone === 'warning' ? 'diamond' : 'none'} label={label} />;
}

interface DoseTarget { order: MedicationOrderResponse | { id: string; drugName: string; isHighAlert: boolean; doseAmount: number; doseUnit: string; route: MedicationRoute }; scheduledForUtc: string | null }

export function MedicationsTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const perms = useAdmissionPerms(a);
  const [ordering, setOrdering] = useState(false);
  const [stopping, setStopping] = useState<MedicationOrderResponse | null>(null);
  const [giving, setGiving] = useState<DoseTarget | null>(null);
  const [reviewing, setReviewing] = useState<MedicationSafetyFlagResponse | null>(null);
  const k = (p: string) => inpatientKeys.chart(a.id, p);
  // Schedule window (GET …/medication-schedule?fromUtc=&toUtc=), kept in the URL with the tab.
  const win = useUrlFilters({ medFrom: '', medTo: '' });
  const range = scheduleWindow(win.filters.medFrom, win.filters.medTo);
  const schedule = useChartQuery(
    inpatientKeys.chart(a.id, 'schedule', { from: range.fromUtc ?? null, to: range.toUtc ?? null }),
    () => inpatientApi.medicationSchedule(a.id, range.fromUtc, range.toUtc),
    range.ok,
  );
  const orders = useChartQuery(k('orders'), () => inpatientApi.medicationOrders(a.id));
  const admins = useChartQuery(k('administrations'), () => inpatientApi.administrations(a.id));
  const flags = useChartQuery(k('flags'), () => inpatientApi.safetyFlags(a.id));
  const inv = [inpatientKeys.admission(a.id)];
  const drugOf = (orderId: string) => orders.data?.find((o) => o.id === orderId)?.drugName ?? '—';

  const stop = useApiMutation({
    mutationFn: (v: { order: MedicationOrderResponse; reason: string }) => inpatientApi.discontinueOrder(a.id, v.order.id, v.reason),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.meds.discontinued', onSuccess: () => setStopping(null),
  });
  const review = useApiMutation({
    mutationFn: (v: { flag: MedicationSafetyFlagResponse; outcome: string }) => inpatientApi.reviewSafetyFlag(a.id, v.flag.id, v.outcome),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.meds.reviewed', onSuccess: () => setReviewing(null),
  });

  const orderCols: Column<MedicationOrderResponse>[] = [
    {
      id: 'drug', header: t('inpatient.meds.drug'),
      render: (o) => (
        <Box>
          <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center' }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>{o.drugName}</Typography>
            {o.isHighAlert && <MedTag tone="warning" label={t('inpatient.meds.highAlert')} />}
            {o.isTimeCritical && <MedTag tone="info" label={t('inpatient.meds.timeCritical')} />}
          </Stack>
          {o.instructions && <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>{o.instructions}</Typography>}
        </Box>
      ),
    },
    {
      id: 'dose', header: t('inpatient.meds.dose'), nowrap: true,
      render: (o) => (
        <Box>
          <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{o.doseAmount}</Box> {o.doseUnit}
          <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>{t(`inpatient.route.${o.route}`)}</Typography>
        </Box>
      ),
    },
    {
      id: 'sched', header: t('inpatient.meds.scheduleType'),
      render: (o) => (
        <Box>
          <Typography variant="body2">{t(`inpatient.scheduleType.${o.scheduleType}`)}</Typography>
          <Typography variant="caption" dir="ltr" sx={{ ...numericSx, color: 'text.secondary' }}>
            {o.scheduleType === 'Prn'
              ? t('inpatient.meds.prnRule', { m: o.prnMinIntervalMinutes, n: o.prnMaxDosesPer24Hours })
              : o.intervalHours ? t('inpatient.meds.every', { h: o.intervalHours }) : o.timesOfDay.join(', ')}
          </Typography>
        </Box>
      ),
    },
    { id: 'start', header: t('inpatient.meds.start'), nowrap: true, render: (o) => <Box component="span" sx={numericSx}>{formatDateTime(o.startAtUtc, language)}</Box> },
    { id: 'status', header: t('inpatient.common.status'), nowrap: true, render: (o) => <StatusBadge tone={o.status === 'Active' ? 'success' : 'neutral'} indicator={o.status === 'Active' ? 'dot' : 'square'} label={t(`inpatient.orderStatus.${o.status}`)} /> },
    {
      id: 'act', header: '', align: 'end',
      render: (o) => (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
          {o.status === 'Active' && o.scheduleType === 'Prn' && perms.recordCare && perms.open && (
            <Button size="small" variant="outlined" onClick={() => setGiving({ order: o, scheduledForUtc: null })}>{t('inpatient.meds.give')}</Button>
          )}
          {o.status === 'Active' && perms.order && <Button size="small" color="error" onClick={() => setStopping(o)}>{t('inpatient.meds.discontinue')}</Button>}
        </Stack>
      ),
    },
  ];

  const adminCols: Column<MedicationAdministrationResponse>[] = [
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (x) => <Box><Typography variant="body2" sx={numericSx}>{formatDateTime(x.administeredAtUtc, language)}</Typography><CorrectionTag superseded={x.superseded} kind={x.correctionKind} /></Box> },
    { id: 'drug', header: t('inpatient.meds.drug'), render: (x) => drugOf(x.medicationOrderId) },
    { id: 'outcome', header: t('inpatient.meds.outcome'), render: (x) => <StatusBadge tone={x.outcome === 'Given' ? 'success' : 'warning'} indicator={x.outcome === 'Given' ? 'dot' : 'diamond'} label={t(`inpatient.outcome.${x.outcome}`)} /> },
    { id: 'amount', header: t('inpatient.meds.amountGiven'), numeric: true, nowrap: true, render: (x) => (x.amountGiven !== null ? `${x.amountGiven} ${x.unit ?? ''}` : '—') },
    { id: 'reason', header: t('inpatient.common.reason'), render: (x) => x.outcomeReason ?? x.duplicateReason ?? '—' },
    { id: 'flag', header: '', render: (x) => (x.possibleDuplicate ? <StatusBadge tone="warning" indicator="diamond" label={t('inpatient.meds.flags')} /> : null) },
  ];

  const flagCols: Column<MedicationSafetyFlagResponse>[] = [
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (f) => <Box component="span" sx={numericSx}>{formatDateTime(f.raisedAtUtc, language)}</Box> },
    { id: 'drug', header: t('inpatient.meds.drug'), render: (f) => drugOf(f.medicationOrderId) },
    { id: 'kind', header: t('inpatient.common.type'), render: (f) => f.kind.split(',').map((c) => t(`inpatient.errors.${c.trim()}`, { defaultValue: c })).join(language === 'ar' ? '، ' : ', ') },
    {
      id: 'state', header: t('inpatient.common.status'),
      render: (f) => (f.reviewedAtUtc ? <Typography variant="caption">{f.reviewOutcome}</Typography> : perms.recordCare || perms.treatingDoctor ? (
        <Button size="small" variant="contained" onClick={() => setReviewing(f)}>{t('inpatient.meds.review')}</Button>
      ) : <StatusBadge tone="warning" indicator="diamond" label={t('inpatient.common.open')} />),
    },
  ];

  const doseCols: Column<MedicationDoseResponse>[] = [
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (d) => <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{formatTime(d.scheduledForUtc, language)}</Box> },
    {
      id: 'drug', header: t('inpatient.meds.drug'),
      render: (d) => (
        <Stack direction="row" sx={{ alignItems: 'center', gap: 0.75, flexWrap: 'wrap' }}>
          <Typography variant="body2" sx={{ fontWeight: 600 }}>{d.drugName}</Typography>
          {d.isHighAlert && <MedTag tone="warning" label={t('inpatient.meds.highAlert')} />}
          {d.isTimeCritical && <MedTag tone="info" label={t('inpatient.meds.timeCritical')} />}
        </Stack>
      ),
    },
    {
      id: 'dose', header: t('inpatient.meds.dose'), nowrap: true,
      render: (d) => (
        <Box>
          <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{d.doseAmount}</Box> {d.doseUnit}
          <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>{t(`inpatient.route.${d.route}`)}</Typography>
        </Box>
      ),
    },
    { id: 'status', header: t('inpatient.common.status'), nowrap: true, render: (d) => <StatusBadge tone={DOSE_TONE[d.status]} indicator={DOSE_SHAPE[d.status]} label={t(`inpatient.doseStatus.${d.status}`)} /> },
    {
      id: 'act', header: '', align: 'end',
      render: (d) => !d.administrationId && perms.recordCare && perms.open ? (
        <Button size="small" variant={d.status === 'Overdue' || d.status === 'Due' ? 'contained' : 'outlined'}
          onClick={() => setGiving({ order: { id: d.medicationOrderId, drugName: d.drugName, isHighAlert: d.isHighAlert, doseAmount: d.doseAmount, doseUnit: d.doseUnit, route: d.route }, scheduledForUtc: d.scheduledForUtc })}>
          {t('inpatient.meds.give')}
        </Button>
      ) : null,
    },
  ];

  return (
    <Stack spacing={2}>
      <ChartSection
        first
        title={t('uiInpatient.meds.schedule')}
        meta={schedule.data ? t('uiInpatient.meds.window', { from: formatDateTime(schedule.data.fromUtc, language), to: formatDateTime(schedule.data.toUtc, language) }) : undefined}
      >
        <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={win.clear} canClear={win.activeCount > 0} clearLabel={t('uiInpatient.meds.defaultWindow')}>
          <TextField
            size="small" type="datetime-local" label={t('uiInpatient.meds.from')} value={win.filters.medFrom}
            onChange={(e) => win.setFilter('medFrom', e.target.value)} slotProps={{ inputLabel: { shrink: true } }} sx={{ minWidth: 220 }}
            error={!range.ok}
            helperText={!win.filters.medFrom ? t('uiInpatient.meds.fromDefault') : undefined}
          />
          <TextField
            size="small" type="datetime-local" label={t('uiInpatient.meds.to')} value={win.filters.medTo}
            onChange={(e) => win.setFilter('medTo', e.target.value)} slotProps={{ inputLabel: { shrink: true } }} sx={{ minWidth: 220 }}
            error={!range.ok}
            helperText={!range.ok ? t('uiInpatient.meds.windowInvalid') : !win.filters.medTo ? t('uiInpatient.meds.toDefault') : undefined}
          />
        </FilterBar>
        {!range.ok ? null : (
          <ChartQueryState query={schedule}>
            {() => schedule.data!.doses.length === 0 ? <Empty text={t('uiInpatient.meds.noDoses')} /> : (
              <DataTable
                columns={doseCols}
                rows={[...schedule.data!.doses].sort((x, y) => x.scheduledForUtc.localeCompare(y.scheduledForUtc))}
                getRowId={(d) => d.doseId}
                groupRows={(d) => localDayKey(d.scheduledForUtc)}
                renderGroupLabel={(_key, first) => formatDayHeading(first.scheduledForUtc, language, t)}
              />
            )}
          </ChartQueryState>
        )}
      </ChartSection>
      <ChartSection
        title={t('inpatient.meds.orders')}
        action={perms.order && perms.open ? <Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setOrdering(true)}>{t('inpatient.meds.newOrder')}</Button> : undefined}
      >
        <ChartQueryState query={orders}>
          {() => orders.data!.length === 0 ? <Empty text={t('inpatient.meds.noOrders')} /> : <DataTable columns={orderCols} rows={orders.data} getRowId={(o) => o.id} />}
        </ChartQueryState>
      </ChartSection>
      <ChartSection title={t('inpatient.meds.flags')}>
        <ChartQueryState query={flags}>
          {() => flags.data!.length === 0 ? <Empty text={t('inpatient.meds.noFlags')} /> : <DataTable columns={flagCols} rows={flags.data} getRowId={(f) => f.id} />}
        </ChartQueryState>
      </ChartSection>
      <ChartSection title={t('inpatient.meds.administrations')}>
        <ChartQueryState query={admins}>
          {() => admins.data!.length === 0 ? <Empty text={t('uiInpatient.meds.noAdministrations')} /> : <DataTable columns={adminCols} rows={admins.data} getRowId={(x) => x.id} />}
        </ChartQueryState>
      </ChartSection>

      {ordering && <OrderDialog admissionId={a.id} onClose={() => setOrdering(false)} />}
      {giving && <AdministerDialog admission={a} target={giving} onClose={() => setGiving(null)} />}
      <ReasonDialog open={Boolean(stopping)} title={t('inpatient.meds.discontinueTitle', { drug: stopping?.drugName ?? '' })} destructive
        loading={stop.isPending} onClose={() => setStopping(null)} onConfirm={(reason) => stopping && stop.mutate({ order: stopping, reason })} />
      <ReasonDialog open={Boolean(reviewing)} title={t('inpatient.meds.reviewTitle')} label={t('inpatient.meds.reviewOutcome')} maxLength={2000}
        loading={review.isPending} onClose={() => setReviewing(null)} onConfirm={(outcome) => reviewing && review.mutate({ flag: reviewing, outcome })} />
    </Stack>
  );
}

const TIME = /^([01]\d|2[0-3]):[0-5]\d$/;

function OrderDialog({ admissionId, onClose }: { admissionId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const [f, setF] = useState({
    drugName: '', doseAmount: '', doseUnit: '', route: 'Oral' as MedicationRoute, scheduleType: 'Scheduled' as MedicationScheduleType,
    times: '', interval: '', prnMin: '', prnMax: '', start: toDateTimeInput(), end: '', instructions: '', priceCode: '',
    isHighAlert: false, isTimeCritical: false,
  });
  const set = <K extends keyof typeof f>(k: K, v: (typeof f)[K]) => setF((s) => ({ ...s, [k]: v }));
  const times = f.times.split(',').map((s) => s.trim()).filter(Boolean);
  const timesOk = times.every((x) => TIME.test(x)) && times.length <= 24;
  const dose = numOrNull(f.doseAmount);
  const sched = f.scheduleType === 'Scheduled';
  const prn = f.scheduleType === 'Prn';
  const valid =
    f.drugName.trim() && f.doseUnit.trim() && dose !== null && dose > 0 && timesOk &&
    (!sched || (times.length > 0) !== Boolean(f.interval)) &&
    (!prn || (numOrNull(f.prnMin) && numOrNull(f.prnMax))) &&
    (!f.priceCode.trim() || CODE_PATTERN.test(f.priceCode.trim()));
  const save = useApiMutation({
    mutationFn: () =>
      inpatientApi.createMedicationOrder(admissionId, {
        drugName: f.drugName.trim(), doseAmount: dose!, doseUnit: f.doseUnit.trim(), route: f.route, scheduleType: f.scheduleType,
        timesOfDay: sched && times.length ? times : null, intervalHours: sched && f.interval ? Number(f.interval) : null,
        prnMinIntervalMinutes: prn ? Number(f.prnMin) : null, prnMaxDosesPer24Hours: prn ? Number(f.prnMax) : null,
        startAtUtc: fromDateTimeInput(f.start), endAtUtc: fromDateTimeInput(f.end), instructions: f.instructions.trim() || null,
        isHighAlert: f.isHighAlert, isTimeCritical: f.isTimeCritical, priceListCode: f.priceCode.trim() || null,
      }),
    invalidate: [inpatientKeys.admission(admissionId)], errorCodes: INPATIENT_ERRORS, success: 'inpatient.meds.orderCreated', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader title={t('inpatient.meds.newOrder')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={{ xs: 12, md: 6 }}><TextField fullWidth required label={t('inpatient.meds.drug')} value={f.drugName} onChange={(e) => set('drugName', e.target.value.slice(0, 256))} /></Grid>
          <Grid size={{ xs: 6, md: 3 }}><TextField fullWidth required type="number" label={t('inpatient.meds.dose')} value={f.doseAmount} onChange={(e) => set('doseAmount', e.target.value)} slotProps={{ htmlInput: { min: 0, step: 'any' } }} /></Grid>
          <Grid size={{ xs: 6, md: 3 }}><TextField fullWidth required label={t('inpatient.meds.unit')} value={f.doseUnit} onChange={(e) => set('doseUnit', e.target.value.slice(0, 20))} /></Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <TextField select fullWidth label={t('inpatient.meds.route')} value={f.route} onChange={(e) => set('route', e.target.value as MedicationRoute)}>
              {MEDICATION_ROUTES.map((r) => <MenuItem key={r} value={r}>{t(`inpatient.route.${r}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <TextField select fullWidth label={t('inpatient.meds.scheduleType')} value={f.scheduleType} onChange={(e) => set('scheduleType', e.target.value as MedicationScheduleType)}>
              {(['Scheduled', 'Prn', 'Once'] as const).map((s) => <MenuItem key={s} value={s}>{t(`inpatient.scheduleType.${s}`)}</MenuItem>)}
            </TextField>
          </Grid>
          {sched && (
            <>
              <Grid size={{ xs: 12, sm: 8, md: 4 }}>
                <TextField fullWidth label={t('inpatient.meds.times')} value={f.times} onChange={(e) => set('times', e.target.value)} disabled={Boolean(f.interval)}
                  error={!timesOk} helperText={timesOk ? t('inpatient.meds.timesHint') : t('inpatient.meds.invalidTimes')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
              </Grid>
              <Grid size={{ xs: 12, sm: 4, md: 4 }}>
                <TextField fullWidth type="number" label={t('inpatient.meds.interval')} value={f.interval} onChange={(e) => set('interval', e.target.value)} disabled={times.length > 0}
                  helperText={t('inpatient.meds.intervalHint')} slotProps={{ htmlInput: { min: 1, max: 168 } }} />
              </Grid>
            </>
          )}
          {prn && (
            <>
              <Grid size={{ xs: 6, md: 4 }}><TextField fullWidth required type="number" label={t('inpatient.meds.prnInterval')} value={f.prnMin} onChange={(e) => set('prnMin', e.target.value)} slotProps={{ htmlInput: { min: 1, max: 10080 } }} /></Grid>
              <Grid size={{ xs: 6, md: 4 }}><TextField fullWidth required type="number" label={t('inpatient.meds.prnMax')} value={f.prnMax} onChange={(e) => set('prnMax', e.target.value)} slotProps={{ htmlInput: { min: 1, max: 48 } }} /></Grid>
            </>
          )}
          <Grid size={{ xs: 12, sm: 6 }}><TextField fullWidth type="datetime-local" label={t('inpatient.meds.start')} value={f.start} onChange={(e) => set('start', e.target.value)} slotProps={{ inputLabel: { shrink: true } }} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}><TextField fullWidth type="datetime-local" label={t('inpatient.meds.end')} value={f.end} onChange={(e) => set('end', e.target.value)} slotProps={{ inputLabel: { shrink: true } }} /></Grid>
          <Grid size={12}><TextField fullWidth multiline minRows={2} label={t('inpatient.meds.instructions')} value={f.instructions} onChange={(e) => set('instructions', e.target.value.slice(0, 2000))} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}><TextField fullWidth label={t('inpatient.meds.priceCode')} value={f.priceCode} onChange={(e) => set('priceCode', e.target.value)} slotProps={{ htmlInput: { dir: 'ltr' } }} /></Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <FormControlLabel control={<Checkbox checked={f.isHighAlert} onChange={(e) => set('isHighAlert', e.target.checked)} />} label={t('inpatient.meds.highAlert')} />
            <FormControlLabel control={<Checkbox checked={f.isTimeCritical} onChange={(e) => set('isTimeCritical', e.target.checked)} />} label={t('inpatient.meds.timeCritical')} />
          </Grid>
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

const DUPLICATE_CODES = ['DOSE_ALREADY_GIVEN', 'PRN_INTERVAL_NOT_REACHED', 'PRN_MAX_DOSES_REACHED'];

function AdministerDialog({ admission, target, onClose }: { admission: AdmissionResponse; target: DoseTarget; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  const o = target.order;
  const [outcome, setOutcome] = useState<AdministrationOutcome>('Given');
  const [reason, setReason] = useState('');
  const [amount, setAmount] = useState(String(o.doseAmount));
  const [site, setSite] = useState('');
  const [pScan, setPScan] = useState(false);
  const [mScan, setMScan] = useState(false);
  const [witness, setWitness] = useState('');
  const [ack, setAck] = useState(false);
  const [ackReason, setAckReason] = useState('');
  const [at, setAt] = useState(toDateTimeInput());
  // Witness: another clinician of this admission's team, or (admin only) the doctor directory.
  const doctors = useDoctorOptions(o.isHighAlert);
  const team = admission.careTeam.filter((m) => m.userId !== ctx.userId).map((m) => ({ userId: m.userId, name: m.name ?? m.userId }));
  const witnesses = [...new Map([...team, ...doctors.options.filter((d) => d.userId !== ctx.userId)].map((w) => [w.userId, w])).values()];

  const save = useApiMutation({
    mutationFn: () =>
      inpatientApi.recordAdministration(admission.id, {
        medicationOrderId: o.id, scheduledForUtc: target.scheduledForUtc, outcome,
        outcomeReason: outcome !== 'Given' ? reason.trim() : null,
        amountGiven: outcome === 'Given' ? numOrNull(amount) : null, unit: outcome === 'Given' ? o.doseUnit : null,
        route: outcome === 'Given' ? o.route : null, site: site.trim() || null, administeredAtUtc: fromDateTimeInput(at),
        patientIdScanned: pScan, medicationScanned: mScan, witnessUserId: witness || null, recordedOffline: false,
        acknowledgeDuplicate: ack, duplicateReason: ack ? ackReason.trim() : null,
      }),
    invalidate: [inpatientKeys.admission(admission.id)], errorCodes: INPATIENT_ERRORS, success: 'inpatient.meds.recorded', onSuccess: onClose,
  });
  const dupError = save.error instanceof ApiError && DUPLICATE_CODES.includes(save.error.code ?? '');
  const valid = (outcome === 'Given' || reason.trim()) && (!o.isHighAlert || outcome !== 'Given' || witness) && (!ack || ackReason.trim());

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('inpatient.meds.recordTitle', { drug: o.drugName })} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('inpatient.meds.outcome')} value={outcome} onChange={(e) => setOutcome(e.target.value as AdministrationOutcome)}>
              {ADMINISTRATION_OUTCOMES.map((x) => <MenuItem key={x} value={x}>{t(`inpatient.outcome.${x}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth type="datetime-local" label={t('inpatient.common.time')} value={at} onChange={(e) => setAt(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          {outcome === 'Given' ? (
            <>
              <Grid size={{ xs: 6 }}><TextField fullWidth type="number" label={`${t('inpatient.meds.amountGiven')} (${o.doseUnit})`} value={amount} onChange={(e) => setAmount(e.target.value)} /></Grid>
              <Grid size={{ xs: 6 }}><TextField fullWidth label={t('inpatient.meds.site')} value={site} onChange={(e) => setSite(e.target.value.slice(0, 100))} /></Grid>
              {o.isHighAlert && (
                <Grid size={12}>
                  <TextField select fullWidth required label={t('inpatient.meds.witness')} value={witness} onChange={(e) => setWitness(e.target.value)} helperText={t('inpatient.meds.witnessHint')}>
                    {witnesses.map((w) => <MenuItem key={w.userId} value={w.userId}>{w.name}</MenuItem>)}
                  </TextField>
                </Grid>
              )}
            </>
          ) : (
            <Grid size={12}><TextField fullWidth required multiline minRows={2} label={t('inpatient.meds.outcomeReason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))} /></Grid>
          )}
          <Grid size={12}>
            <FormControlLabel control={<Checkbox checked={pScan} onChange={(e) => setPScan(e.target.checked)} />} label={t('inpatient.meds.patientScanned')} />
            <FormControlLabel control={<Checkbox checked={mScan} onChange={(e) => setMScan(e.target.checked)} />} label={t('inpatient.meds.medScanned')} />
          </Grid>
          {(dupError || ack) && (
            <Grid size={12}>
              {dupError && save.error instanceof ApiError && (
                <Alert severity="warning" sx={{ mb: 1 }}>{t(`inpatient.errors.${save.error.code}`, { defaultValue: save.error.message })}</Alert>
              )}
              <FormControlLabel control={<Checkbox checked={ack} onChange={(e) => setAck(e.target.checked)} />} label={t('inpatient.meds.duplicateAck')} />
              {ack && <TextField fullWidth required multiline minRows={2} label={t('inpatient.meds.duplicateReason')} value={ackReason} onChange={(e) => setAckReason(e.target.value.slice(0, 1000))} />}
            </Grid>
          )}
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
