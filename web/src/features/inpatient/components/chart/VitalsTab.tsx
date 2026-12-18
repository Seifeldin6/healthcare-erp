import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, AlertTitle, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, Grid,
  IconButton, ListItemIcon, Menu, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import BlockOutlined from '@mui/icons-material/BlockOutlined';
import NotificationsOffOutlined from '@mui/icons-material/NotificationsOffOutlined';
import { useTranslation } from 'react-i18next';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { numericSx, tokens } from '@/shared/theme/theme';
import { formatDateTime } from '@/shared/utils/format';
import {
  CONSCIOUSNESS_LEVELS, inpatientApi, inpatientKeys,
  type AdmissionResponse, type Consciousness, type EarlyWarningAlertResponse, type RecordVitalsRequest, type VitalSignsResponse,
} from '../../api/inpatientApi';
import { useAdmissionPerms } from '../../hooks/useAdmissionPerms';
import { useInpatientContext } from '../../hooks/useInpatientContext';
import {
  BandBadge, BandSegments, INPATIENT_ERRORS, formatDayHeading, formatTime, fromDateTimeInput, localDayKey, numOrNull, toDateInput, toDateTimeInput,
} from '../inpatientUi';
import { ChartQueryState, ChartSection, CorrectionTag, Empty, useChartQuery } from './chartShared';

type Lang = 'ar' | 'en';

/** What is known about the admission's early-warning exclusion (the backend returns it in no DTO). */
interface ExclusionState { admissionId: string; excluded: boolean; reason: string | null; at: string; source: 'vitals' | 'change' }

/**
 * Infers the exclusion from the newest vitals record that was not entered in error: the backend
 * stores notScoredReason "ExcludedByDoctor" on every set recorded while the admission is excluded.
 */
function inferExclusion(admissionId: string, vitals: readonly VitalSignsResponse[] | undefined): ExclusionState | null {
  const latest = [...(vitals ?? [])]
    .filter((v) => v.correctionKind !== 'EnteredInError')
    .sort((x, y) => y.createdAtUtc.localeCompare(x.createdAtUtc))[0];
  if (!latest) return null;
  return { admissionId, excluded: latest.notScoredReason === 'ExcludedByDoctor', reason: null, at: latest.createdAtUtc, source: 'vitals' };
}

/** "14:20" today, else "11 Dec 2026, 14:20". */
function whenText(iso: string | null, language: Lang): string {
  if (!iso) return '—';
  return localDayKey(iso) === toDateInput() ? formatTime(iso, language) : formatDateTime(iso, language);
}

/** Vitals + NEWS2 (scored server-side) and early-warning alerts. */
export function VitalsTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language) as Lang;
  const perms = useAdmissionPerms(a);
  const ctx = useInpatientContext();
  // Recording vitals, marking a set entered in error and acknowledging an alert all carry
  // .AllowWhenModuleReadOnly() in the backend, so they stay available while the module is read-only.
  // Vitals: a Nurse, or a Doctor of the care team (CanRecordCare). Acknowledge: a Doctor of the care team (CanOrder).
  const canRecordCare = ctx.isNurse || perms.treatingDoctor;
  const canAcknowledge = perms.treatingDoctor;
  const [recording, setRecording] = useState(false);
  const [voiding, setVoiding] = useState<VitalSignsResponse | null>(null);
  const [rowMenu, setRowMenu] = useState<{ el: HTMLElement; record: VitalSignsResponse } | null>(null);
  const [acking, setAcking] = useState<EarlyWarningAlertResponse | null>(null);
  const [excluding, setExcluding] = useState(false);
  const [including, setIncluding] = useState(false);
  const [changed, setChanged] = useState<ExclusionState | null>(null);
  const vitals = useChartQuery(inpatientKeys.chart(a.id, 'vitals'), () => inpatientApi.vitals(a.id));
  const alerts = useChartQuery(inpatientKeys.chart(a.id, 'alerts'), () => inpatientApi.alerts(a.id));
  const inv = [inpatientKeys.admission(a.id)];

  const voidRecord = useApiMutation({
    mutationFn: (v: { record: VitalSignsResponse; reason: string }) =>
      inpatientApi.recordVitals(a.id, { correctsRecordId: v.record.id, correctionKind: 'EnteredInError', correctionReason: v.reason }),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.vitals.recorded', onSuccess: () => setVoiding(null),
  });
  const ack = useApiMutation({
    mutationFn: (v: { alert: EarlyWarningAlertResponse; note: string }) => inpatientApi.acknowledgeAlert(a.id, v.alert.id, v.note || null),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.vitals.acknowledged', onSuccess: () => setAcking(null),
  });
  // PUT /early-warning-exclusion: attending doctor of an open admission; allowed while the module is read-only.
  const canSetExclusion = perms.isAttending && perms.open;
  const exclusion = useApiMutation({
    mutationFn: (reason: string | null) => inpatientApi.setEarlyWarningExclusion(a.id, reason),
    invalidate: inv, errorCodes: INPATIENT_ERRORS,
    success: (_r, reason) => t(reason ? 'inpatientExtra.ews.excludedDone' : 'inpatientExtra.ews.includedDone'),
    onSuccess: (_r, reason) => {
      setChanged({ admissionId: a.id, excluded: reason !== null, reason, at: new Date().toISOString(), source: 'change' });
      setExcluding(false);
      setIncluding(false);
    },
  });
  const inferred = useMemo(() => inferExclusion(a.id, vitals.data), [a.id, vitals.data]);
  // The tab stays mounted when the route moves to another admission: a change made on another admission never applies here.
  const ews = (changed?.admissionId === a.id ? changed : null) ?? inferred;

  // Newest first, so the day groups and the monitor strip read top-down.
  const rows = useMemo(() => [...(vitals.data ?? [])].sort((x, y) => y.takenAtUtc.localeCompare(x.takenAtUtc)), [vitals.data]);
  const latest = rows.find((v) => !v.superseded && v.correctionKind !== 'EnteredInError') ?? null;
  const openAlerts = (alerts.data ?? []).filter((x) => !x.acknowledgedAtUtc).length;
  const canVoid = (v: VitalSignsResponse) => canRecordCare && !v.superseded && v.correctionKind !== 'EnteredInError';

  /** Values of a record entered in error are struck through: still readable, clearly void. */
  const cell = (v: VitalSignsResponse, content: string | number | null) => {
    const text = content === null || content === '' ? '—' : content;
    return v.correctionKind === 'EnteredInError' || v.superseded
      ? <Box component="span" sx={{ color: 'text.disabled', textDecoration: 'line-through' }}>{text}</Box>
      : text;
  };

  const columns: Column<VitalSignsResponse>[] = [
    {
      id: 'time', header: t('inpatient.vitals.takenAt'), nowrap: true,
      render: (v) => (
        <Box>
          <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{formatTime(v.takenAtUtc, language)}</Box>
          <Box><CorrectionTag superseded={v.superseded} kind={v.correctionKind} /></Box>
        </Box>
      ),
    },
    {
      id: 'news', header: t('inpatient.vitals.news2'), nowrap: true,
      render: (v) =>
        v.earlyWarningBand && v.correctionKind !== 'EnteredInError' ? <BandBadge band={v.earlyWarningBand} score={v.earlyWarningScore} /> : (
          <Typography variant="caption" sx={{ color: 'text.secondary' }}>{v.notScoredReason ? t(`inpatient.notScored.${v.notScoredReason}`, { defaultValue: v.notScoredReason }) : '—'}</Typography>
        ),
    },
    { id: 'rr', header: t('inpatient.vitals.rr'), numeric: true, render: (v) => cell(v, v.respirationRate) },
    { id: 'spo2', header: t('inpatient.vitals.spo2'), numeric: true, nowrap: true, render: (v) => cell(v, v.spO2 !== null ? `${v.spO2}${v.onOxygen ? ' O₂' : ''}` : null) },
    { id: 'bp', header: t('inpatient.vitals.bp'), numeric: true, nowrap: true, render: (v) => cell(v, v.systolicPressure !== null ? `${v.systolicPressure}/${v.diastolicPressure ?? '—'}` : null) },
    { id: 'pulse', header: t('inpatient.vitals.pulse'), numeric: true, render: (v) => cell(v, v.pulse) },
    { id: 'acvpu', header: t('uiInpatient.vitals.short.acvpu'), render: (v) => cell(v, v.consciousness ? t(`inpatient.consciousness.${v.consciousness}`) : null) },
    { id: 'temp', header: t('inpatient.vitals.temp'), numeric: true, render: (v) => cell(v, v.temperatureCelsius) },
    { id: 'pain', header: t('uiInpatient.vitals.short.pain'), numeric: true, render: (v) => cell(v, v.painScore) },
    { id: 'next', header: t('inpatient.vitals.nextDue'), numeric: true, nowrap: true, render: (v) => cell(v, v.nextObservationDueAtUtc ? whenText(v.nextObservationDueAtUtc, language) : null) },
    {
      id: 'act', header: '', align: 'end', width: 48,
      render: (v) => canVoid(v) ? (
        <IconButton
          size="small"
          aria-label={t('uiInpatient.vitals.rowActions', { time: formatTime(v.takenAtUtc, language) })}
          aria-haspopup="menu"
          onClick={(e) => { e.stopPropagation(); setRowMenu({ el: e.currentTarget, record: v }); }}
        >
          <MoreVert fontSize="small" />
        </IconButton>
      ) : null,
    },
  ];

  const alertCols: Column<EarlyWarningAlertResponse>[] = [
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (x) => <Box component="span" sx={{ ...numericSx, fontWeight: 600 }}>{whenText(x.openedAtUtc, language)}</Box> },
    { id: 'band', header: t('inpatient.vitals.score'), nowrap: true, render: (x) => <BandBadge band={x.band} score={x.score} /> },
    {
      id: 'state', header: t('inpatient.common.status'), nowrap: true,
      render: (x) => x.acknowledgedAtUtc
        ? <StatusBadge tone="success" label={t('uiInpatient.vitals.acknowledgedAt', { time: whenText(x.acknowledgedAtUtc, language) })} />
        : <StatusBadge tone="error" label={t('inpatient.vitals.openAlert')} />,
    },
    { id: 'note', header: t('inpatient.vitals.responseNote'), render: (x) => x.responseNote ? <Box component="span" dir="auto">{x.responseNote}</Box> : '—' },
    {
      id: 'act', header: '', align: 'end',
      render: (x) => !x.acknowledgedAtUtc && canAcknowledge ? <Button size="small" variant="contained" onClick={() => setAcking(x)}>{t('inpatient.vitals.acknowledge')}</Button> : null,
    },
  ];

  const exclusionActions = canSetExclusion ? (
    <Stack direction="row" spacing={1}>
      <Button size="small" variant="outlined" startIcon={<NotificationsOffOutlined />} onClick={() => setExcluding(true)}>
        {t('inpatientExtra.ews.exclude')}
      </Button>
      <Button size="small" onClick={() => setIncluding(true)}>{t('inpatientExtra.ews.include')}</Button>
    </Stack>
  ) : undefined;
  const recordButton = canRecordCare && perms.open
    ? <Button variant="contained" size="small" startIcon={<AddOutlined />} onClick={() => setRecording(true)}>{t('inpatient.vitals.record')}</Button>
    : undefined;

  return (
    <Stack spacing={2}>
      {ews?.excluded ? (
        <Alert severity="warning" variant="outlined" icon={<NotificationsOffOutlined />} sx={{ borderRadius: tokens.radius }}>
          <AlertTitle>{t('inpatientExtra.ews.excludedTitle')}</AlertTitle>
          <Typography variant="body2">{t('inpatientExtra.ews.excludedBody')}</Typography>
          {ews.reason && <Typography variant="body2" dir="auto" sx={{ mt: 0.5 }}>{t('inpatientExtra.ews.reason', { reason: ews.reason })}</Typography>}
          <Typography variant="caption" sx={{ display: 'block', mt: 0.5, color: 'text.secondary' }}>
            {t(ews.source === 'vitals' ? 'inpatientExtra.ews.fromVitals' : 'inpatientExtra.ews.fromChange', { time: formatDateTime(ews.at, language) })}
          </Typography>
        </Alert>
      ) : ews?.source === 'change' ? (
        <Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>
          {t('inpatientExtra.ews.includedNow', { time: formatDateTime(ews.at, language) })}
        </Alert>
      ) : null}

      {latest && <MonitorStrip record={latest} language={language} />}

      <ChartSection
        first={!latest}
        title={t('inpatient.vitals.alerts')}
        meta={openAlerts > 0 ? <StatusBadge tone="error" label={t('uiInpatient.vitals.openCount', { count: openAlerts })} /> : undefined}
        action={exclusionActions}
      >
        <ChartQueryState query={alerts}>
          {() => alerts.data!.length === 0 ? <Empty text={t('uiInpatient.vitals.noAlerts')} /> :
            <DataTable columns={alertCols} rows={alerts.data} getRowId={(x) => x.id} />}
        </ChartQueryState>
      </ChartSection>
      <ChartSection
        title={t('uiInpatient.vitals.history')}
        meta={rows.length > 0 ? t('uiInpatient.vitals.readings', { count: rows.length }) : undefined}
        action={recordButton}
      >
        <ChartQueryState query={vitals}>
          {() => rows.length === 0 ? (
            <Empty text={recordButton ? t('uiInpatient.vitals.emptyCanRecord') : t('inpatient.vitals.empty')} action={recordButton} />
          ) : (
            <DataTable
              columns={columns}
              rows={rows}
              getRowId={(v) => v.id}
              groupRows={(v) => localDayKey(v.takenAtUtc)}
              renderGroupLabel={(_key, first) => formatDayHeading(first.takenAtUtc, language, t)}
            />
          )}
        </ChartQueryState>
      </ChartSection>

      <Menu anchorEl={rowMenu?.el} open={Boolean(rowMenu)} onClose={() => setRowMenu(null)}>
        <MenuItem onClick={() => { if (rowMenu) setVoiding(rowMenu.record); setRowMenu(null); }} sx={{ color: 'status.alarm' }}>
          <ListItemIcon sx={{ color: 'inherit' }}><BlockOutlined fontSize="small" /></ListItemIcon>
          {t('inpatient.vitals.markError')}
        </MenuItem>
      </Menu>

      {recording && <RecordVitalsDialog admissionId={a.id} onClose={() => setRecording(false)} />}
      <ReasonDialog open={Boolean(voiding)} title={t('inpatient.vitals.markErrorTitle')} hint={t('uiInpatient.vitals.markErrorHint')} destructive loading={voidRecord.isPending}
        onClose={() => setVoiding(null)} onConfirm={(reason) => voiding && voidRecord.mutate({ record: voiding, reason })} />
      <ReasonDialog open={Boolean(acking)} title={t('inpatient.vitals.ackTitle')} label={t('inpatient.vitals.responseNote')} required={false}
        maxLength={2000} loading={ack.isPending} onClose={() => setAcking(null)} onConfirm={(note) => acking && ack.mutate({ alert: acking, note })} />
      <ReasonDialog open={excluding} title={t('inpatientExtra.ews.excludeTitle')} label={t('inpatientExtra.ews.excludeLabel')}
        hint={t('inpatientExtra.ews.excludeHint')} maxLength={1000} confirmLabel={t('inpatientExtra.ews.exclude')} loading={exclusion.isPending}
        onClose={() => setExcluding(false)} onConfirm={(reason) => exclusion.mutate(reason.trim())} />
      <ConfirmDialog open={including} title={t('inpatientExtra.ews.includeTitle')} message={t('inpatientExtra.ews.includeMessage')}
        confirmLabel={t('inpatientExtra.ews.include')} loading={exclusion.isPending}
        onClose={() => setIncluding(false)} onConfirm={() => exclusion.mutate(null)} />
    </Stack>
  );
}

/**
 * The latest valid reading as a monitor strip, in NEWS2 chart order
 * (RR, SpO₂, BP, pulse, consciousness, temperature) with pain last.
 * The server-scored High band is the only red.
 */
function MonitorStrip({ record: v, language }: { record: VitalSignsResponse; language: Lang }) {
  const { t } = useTranslation();
  const band = v.earlyWarningBand;
  const caption = (
    <>
      <Box component="span">
        {t('uiInpatient.vitals.latestReading')}{' '}
        <Box component="b" sx={numericSx}>{whenText(v.takenAtUtc, language)}</Box>
      </Box>
      {v.nextObservationDueAtUtc && (
        <Box component="span" sx={{ marginInlineStart: 'auto' }}>
          {t('uiInpatient.vitals.nextObservation')}{' '}
          <Box component="b" sx={numericSx}>{whenText(v.nextObservationDueAtUtc, language)}</Box>
        </Box>
      )}
    </>
  );
  return (
    <ReadoutStrip caption={caption} aria-label={t('uiInpatient.vitals.stripLabel')} columns={{ xs: 2, sm: 4, lg: 8 }} testId="vitals-monitor">
      <Readout
        label={t('inpatient.vitals.news2')}
        value={band ? v.earlyWarningScore : null}
        alarm={band === 'High'}
        adornment={band ? (
          <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: '6px', fontSize: 13, fontWeight: 600, color: band === 'High' ? 'status.alarm' : 'text.secondary' }}>
            {t(`inpatient.band.${band}`)}
            <BandSegments band={band} size="md" />
          </Box>
        ) : undefined}
        caption={!band && v.notScoredReason ? t(`inpatient.notScored.${v.notScoredReason}`, { defaultValue: v.notScoredReason }) : undefined}
      />
      <Readout label={t('uiInpatient.vitals.short.rr')} unit={t('uiInpatient.vitals.units.perMin')} value={v.respirationRate} />
      <Readout
        label={t('uiInpatient.vitals.short.spo2')}
        unit="%"
        value={v.spO2}
        caption={v.onOxygen ? t('uiInpatient.vitals.onOxygen') : undefined}
      />
      <Readout label={t('inpatient.vitals.bp')} unit="mmHg" value={v.systolicPressure !== null ? `${v.systolicPressure}/${v.diastolicPressure ?? '—'}` : null} />
      <Readout label={t('uiInpatient.vitals.short.pulse')} unit={t('uiInpatient.vitals.units.perMin')} value={v.pulse} />
      <Readout label={t('uiInpatient.vitals.short.acvpu')} unit="ACVPU" text value={v.consciousness ? t(`inpatient.consciousness.${v.consciousness}`) : null} />
      <Readout label={t('uiInpatient.vitals.short.temp')} unit={t('uiInpatient.vitals.units.celsius')} value={v.temperatureCelsius} />
      <Readout label={t('uiInpatient.vitals.short.pain')} unit="0–10" value={v.painScore} />
    </ReadoutStrip>
  );
}

const FIELDS = [
  ['respirationRate', 'rr', 0, 80], ['spO2', 'spo2', 40, 100], ['systolicPressure', 'sbp', 30, 300], ['diastolicPressure', 'dbp', 10, 200],
  ['pulse', 'pulse', 10, 300], ['temperatureCelsius', 'temp', 25, 45], ['painScore', 'pain', 0, 10], ['bloodGlucose', 'glucose', 0, 2000],
  ['weightKg', 'weight', 0.2, 500], ['oxygenFlowLitresPerMinute', 'o2Flow', 0, 80],
] as const;
type NumField = (typeof FIELDS)[number][0];

function RecordVitalsDialog({ admissionId, onClose }: { admissionId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const [vals, setVals] = useState<Partial<Record<NumField, string>>>({});
  const [onOxygen, setOnOxygen] = useState<'' | 'yes' | 'no'>('');
  const [scale2, setScale2] = useState(false);
  const [device, setDevice] = useState('');
  const [acvpu, setAcvpu] = useState<Consciousness | ''>('');
  const [at, setAt] = useState(toDateTimeInput());

  const outOfRange = FIELDS.some(([k, , min, max]) => {
    const n = numOrNull(vals[k] ?? '');
    return n !== null && (n < min || n > max);
  });
  const observations = FIELDS.filter(([k]) => k !== 'oxygenFlowLitresPerMinute').some(([k]) => numOrNull(vals[k] ?? '') !== null) || onOxygen !== '' || acvpu !== '';

  const save = useApiMutation({
    mutationFn: () => {
      const body: RecordVitalsRequest = {
        spO2Scale: scale2 ? 'Scale2' : 'Scale1',
        onOxygen: onOxygen === '' ? null : onOxygen === 'yes',
        oxygenDevice: device.trim() || null,
        consciousness: acvpu || null,
        takenAtUtc: fromDateTimeInput(at),
      };
      for (const [k] of FIELDS) body[k] = numOrNull(vals[k] ?? '');
      return inpatientApi.recordVitals(admissionId, body);
    },
    invalidate: [inpatientKeys.admission(admissionId)], errorCodes: INPATIENT_ERRORS, success: 'inpatient.vitals.recorded', onSuccess: onClose,
  });

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader title={t('inpatient.vitals.record')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          {FIELDS.map(([k, label, min, max]) => {
            const n = numOrNull(vals[k] ?? '');
            const bad = n !== null && (n < min || n > max);
            return (
              <Grid key={k} size={{ xs: 6, sm: 4, md: 3 }}>
                <TextField fullWidth type="number" label={t(`inpatient.vitals.${label}`)} value={vals[k] ?? ''} error={bad}
                  helperText={bad ? `${min}–${max}` : undefined}
                  onChange={(e) => setVals((s) => ({ ...s, [k]: e.target.value }))} slotProps={{ htmlInput: { min, max, step: 'any' } }} />
              </Grid>
            );
          })}
          <Grid size={{ xs: 6, sm: 4, md: 3 }}>
            <TextField select fullWidth label={t('inpatient.vitals.onOxygen')} value={onOxygen} onChange={(e) => setOnOxygen(e.target.value as '' | 'yes' | 'no')}>
              <MenuItem value="">{t('inpatient.common.none')}</MenuItem>
              <MenuItem value="yes">{t('inpatient.common.yes')}</MenuItem>
              <MenuItem value="no">{t('inpatient.common.no')}</MenuItem>
            </TextField>
          </Grid>
          <Grid size={{ xs: 6, sm: 4, md: 3 }}>
            <TextField fullWidth label={t('inpatient.vitals.o2Device')} value={device} onChange={(e) => setDevice(e.target.value.slice(0, 100))} />
          </Grid>
          <Grid size={{ xs: 12, sm: 4, md: 3 }}>
            <TextField select fullWidth label={t('inpatient.vitals.consciousness')} value={acvpu} onChange={(e) => setAcvpu(e.target.value as Consciousness | '')}>
              <MenuItem value="">{t('inpatient.common.none')}</MenuItem>
              {CONSCIOUSNESS_LEVELS.map((c) => <MenuItem key={c} value={c}>{t(`inpatient.consciousness.${c}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 3 }}>
            <TextField fullWidth type="datetime-local" label={t('inpatient.vitals.takenAt')} value={at} onChange={(e) => setAt(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={12}>
            <FormControlLabel control={<Checkbox checked={scale2} onChange={(e) => setScale2(e.target.checked)} />} label={t('inpatient.vitals.scale2')} />
          </Grid>
          {!observations && <Grid size={12}><Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.vitals.atLeastOne')}</Typography></Grid>}
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!observations || outOfRange || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
