import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Box, Button, Dialog, DialogActions, DialogContent, Divider, Grid, IconButton, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import {
  DISCHARGE_TYPES, inpatientApi, inpatientKeys, type AdmissionResponse, type DischargeMedication, type DischargeType,
} from '../../api/inpatientApi';
import { ICD10, INPATIENT_ERRORS } from '../inpatientUi';
import { ChartQueryState, ChartSection, Empty, useChartQuery } from './chartShared';

/** Latest discharge summary (Doctor/Nurse with chart access). */
export function DischargeTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useChartQuery(inpatientKeys.chart(a.id, 'summary'), () => inpatientApi.dischargeSummary(a.id));
  if (q.isError && q.error instanceof ApiError && q.error.status === 404)
    return <ChartSection first title={t('inpatient.discharge.summaryTitle')}><Empty text={t('uiInpatient.discharge.noSummary')} /></ChartSection>;
  return (
    <ChartSection first title={t('inpatient.discharge.summaryTitle')} meta={q.data ? t('uiInpatient.discharge.versionAt', { v: q.data.version, time: formatDateTime(q.data.createdAtUtc, language) }) : undefined}>
      <ChartQueryState query={q}>
        {() => {
          const s = q.data!;
          return (
            <Stack spacing={1.5}>
              <Box>
                <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.discharge.primaryDx')}</Typography>
                <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'baseline' }}>
                  <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600 }}>{s.primaryDiagnosisCode}</Box>
                  {s.secondaryDiagnosisCodes.length > 0 && (
                    <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, color: 'text.secondary' }}>{s.secondaryDiagnosisCodes.join(', ')}</Box>
                  )}
                </Stack>
              </Box>
              <Box>
                <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.discharge.summary')}</Typography>
                <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap' }}>{s.summary}</Typography>
              </Box>
              {s.dischargeMedications.length > 0 && (
                <Box>
                  <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.discharge.medications')}</Typography>
                  <Box component="ul" sx={{ m: 0, paddingInlineStart: '18px' }}>
                    {s.dischargeMedications.map((m, i) => (
                      <Typography component="li" key={i} variant="body2">{[m.name, m.dose, m.frequency, m.duration, m.instructions].filter(Boolean).join(language === 'ar' ? '، ' : ', ')}</Typography>
                    ))}
                  </Box>
                </Box>
              )}
              {s.followUpInstructions && (
                <Box>
                  <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.discharge.followUp')}</Typography>
                  <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap' }}>{s.followUpInstructions}</Typography>
                </Box>
              )}
            </Stack>
          );
        }}
      </ChartQueryState>
    </ChartSection>
  );
}

const blankMed = (): DischargeMedication => ({ name: '', dose: null, frequency: null, duration: null, instructions: null });

/** POST discharge-order — treating doctor only; writes a new summary version. */
export function OrderDischargeDialog({ admission: a, onClose }: { admission: AdmissionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const [type, setType] = useState<DischargeType>('Routine');
  const [primary, setPrimary] = useState('');
  const [secondary, setSecondary] = useState('');
  const [summary, setSummary] = useState('');
  const [followUp, setFollowUp] = useState('');
  const [expected, setExpected] = useState(a.expectedDischargeDate ?? '');
  const [meds, setMeds] = useState<DischargeMedication[]>([]);
  const secondaryCodes = secondary.split(',').map((s) => s.trim()).filter(Boolean);
  const primaryOk = ICD10.test(primary.trim());
  const secondaryOk = secondaryCodes.every((c) => ICD10.test(c));
  const medsOk = meds.every((m) => m.name.trim());
  const save = useApiMutation({
    mutationFn: () =>
      inpatientApi.orderDischarge(a.id, {
        dischargeType: type,
        expectedDischargeDate: expected || null,
        summary: {
          primaryDiagnosisCode: primary.trim(), summary: summary.trim(), secondaryDiagnosisCodes: secondaryCodes.length ? secondaryCodes : null,
          dischargeMedications: meds.length ? meds.map((m) => ({ ...m, name: m.name.trim() })) : null, followUpInstructions: followUp.trim() || null,
        },
      }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.discharge.ordered', onSuccess: onClose,
  });
  const setMed = (i: number, patch: Partial<DischargeMedication>) => setMeds((list) => list.map((m, j) => (j === i ? { ...m, ...patch } : m)));
  const opt = (v: string) => (v.trim() ? v : null);
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader title={t('inpatient.discharge.orderTitle')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth required label={t('inpatient.discharge.type')} value={type} onChange={(e) => setType(e.target.value as DischargeType)}>
              {DISCHARGE_TYPES.map((d) => <MenuItem key={d} value={d}>{t(`inpatient.dischargeType.${d}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth type="date" label={t('inpatient.common.expectedDischarge')} value={expected} onChange={(e) => setExpected(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth required label={t('inpatient.discharge.primaryDx')} value={primary} onChange={(e) => setPrimary(e.target.value)}
              error={Boolean(primary) && !primaryOk} helperText={primary && !primaryOk ? t('inpatient.discharge.icdInvalid') : t('inpatient.requests.diagnosisHint')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth label={t('inpatient.discharge.secondaryDx')} value={secondary} onChange={(e) => setSecondary(e.target.value)}
              error={!secondaryOk} helperText={secondaryOk ? t('inpatient.discharge.secondaryHint') : t('inpatient.discharge.icdInvalid')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          </Grid>
          <Grid size={12}>
            <TextField fullWidth required multiline minRows={4} label={t('inpatient.discharge.summary')} value={summary} onChange={(e) => setSummary(e.target.value.slice(0, 8000))} />
          </Grid>
          <Grid size={12}>
            <TextField fullWidth multiline minRows={2} label={t('inpatient.discharge.followUp')} value={followUp} onChange={(e) => setFollowUp(e.target.value.slice(0, 4000))} />
          </Grid>
          <Grid size={12}><Divider /></Grid>
          <Grid size={12}>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
              <Typography variant="subtitle2">{t('inpatient.discharge.medications')}</Typography>
              <Button size="small" startIcon={<AddOutlined />} disabled={meds.length >= 50} onClick={() => setMeds((l) => [...l, blankMed()])}>{t('inpatient.discharge.addMedication')}</Button>
            </Stack>
          </Grid>
          {meds.map((m, i) => (
            <Grid key={i} size={12}>
              <Stack direction={{ xs: 'column', md: 'row' }} spacing={1} sx={{ alignItems: { md: 'center' } }}>
                <TextField size="small" required label={t('inpatient.discharge.medName')} value={m.name} onChange={(e) => setMed(i, { name: e.target.value.slice(0, 256) })} sx={{ flex: 2 }} />
                <TextField size="small" label={t('inpatient.meds.dose')} value={m.dose ?? ''} onChange={(e) => setMed(i, { dose: opt(e.target.value) })} sx={{ flex: 1 }} />
                <TextField size="small" label={t('inpatient.discharge.frequency')} value={m.frequency ?? ''} onChange={(e) => setMed(i, { frequency: opt(e.target.value) })} sx={{ flex: 1 }} />
                <TextField size="small" label={t('inpatient.discharge.duration')} value={m.duration ?? ''} onChange={(e) => setMed(i, { duration: opt(e.target.value) })} sx={{ flex: 1 }} />
                <IconButton aria-label={t('uiInpatient.discharge.removeMed', { n: i + 1 })} onClick={() => setMeds((l) => l.filter((_, j) => j !== i))}><DeleteOutlined /></IconButton>
              </Stack>
            </Grid>
          ))}
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" color="warning" disabled={!primaryOk || !secondaryOk || !summary.trim() || !medsOk || save.isPending} onClick={() => save.mutate()}>
          {t('inpatient.detail.orderDischarge')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
