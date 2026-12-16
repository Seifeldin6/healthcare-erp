import type { ReactNode } from 'react';
import { Alert, Box, Grid, Skeleton, Stack, Typography } from '@mui/material';
import MedicalInformationOutlined from '@mui/icons-material/MedicalInformationOutlined';
import WarningAmberOutlined from '@mui/icons-material/WarningAmberOutlined';
import MonitorHeartOutlined from '@mui/icons-material/MonitorHeartOutlined';
import MedicationOutlined from '@mui/icons-material/MedicationOutlined';
import HealingOutlined from '@mui/icons-material/HealingOutlined';
import SpaOutlined from '@mui/icons-material/SpaOutlined';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import type { PatientClinicalSummaryDetailResponse, PrescriptionItemDto } from '../api/consultationApi';
import { useClinicalSummary } from '../hooks/useConsultations';
import { isString, parseActiveHerbalPrescriptions, parseJsonArray } from '../utils/json';
import { ChipList, SectionCard, SoftChip, SubPanel, type Tone } from './detailUi';

/**
 * Staff view of a patient's clinical summary (contract §3.2, ClinicalStaff
 * only). The parent enables this card ONLY when the consultation's
 * `clinicalSummaryConsentGranted` is true and the role is Pharmacist or
 * Doctor — the endpoint returns 403 otherwise.
 *
 * The summary fields are JSON *strings* (stringified arrays). They are
 * parsed tolerantly: a valid array renders as a list, an empty array as
 * "none", and a malformed value as the raw string (never a crash).
 * The patient name here is REAL data from the summary endpoint — it is
 * only ever shown inside this staff-only card, never in the list.
 */
/**
 * Optional herb display-name resolver, supplied by the detail page
 * (it fetches the herbs catalog once and resolves stored herbIds to
 * the CURRENT UI language — see utils/herbs `resolveHerbName`). When
 * absent the stored herbName is shown verbatim, as before.
 */
export interface ClinicalSummaryCardProps {
  patientId: string;
  resolveHerbName?: (item: PrescriptionItemDto) => string;
}

export function ClinicalSummaryCard({ patientId, resolveHerbName }: ClinicalSummaryCardProps) {
  const { t } = useTranslation();
  const summary = useClinicalSummary(patientId, true);
  const patient = summary.data?.patient;

  return (
    <SectionCard
      icon={<MedicalInformationOutlined />}
      title={t('consultation.detail.clinicalSummary')}
      subtitle={
        patient && (
          <Box component="span" dir="auto">
            {patient.fullName ?? t('consultation.detail.patientId', { id: shortId(patient.id) })}
          </Box>
        )
      }
      // Short id only, like every other page — the full patient GUID is a
      // technical identifier with no place in the UI.
      action={patient && <SoftChip label={shortId(patient.id)} ltr />}
    >
      {summary.isLoading && <Skeleton variant="rounded" height={160} />}
      {summary.isError && isUnavailable(summary.error) && (
        <Alert severity="info" variant="outlined">
          {t('consultation.detail.summaryUnavailable')}
        </Alert>
      )}
      {summary.isError && !isUnavailable(summary.error) && (
        <ErrorState onRetry={() => void summary.refetch()} minHeight={100} />
      )}
      {summary.data && <SummaryBody data={summary.data} resolveHerbName={resolveHerbName} />}
    </SectionCard>
  );
}

/** 403 (no consent on the server side) and 404 (no summary) are "not available", not crashes. */
function isUnavailable(e: unknown): boolean {
  return e instanceof ApiError && (e.status === 403 || e.status === 404);
}

/** A malformed (non-JSON) value is shown as the raw string, never a crash. */
function RawValue({ value }: { value: string }) {
  return (
    <Typography component="pre" dir="auto" variant="body2" sx={{ m: 0, whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontFamily: 'inherit' }}>
      {value}
    </Typography>
  );
}

/** The field is null — nothing recorded (distinct from an explicit empty list). */
function NotRecorded() {
  return (
    <Typography variant="body2" sx={{ color: 'text.secondary' }}>
      —
    </Typography>
  );
}

function JsonStringList({
  label,
  value,
  icon,
  tone,
}: {
  label: string;
  value: string | null;
  icon: ReactNode;
  tone: Tone;
}) {
  const { t } = useTranslation();
  const items = parseJsonArray(value, isString);
  return (
    <SubPanel icon={icon} title={label} tone={tone}>
      {items !== null ? (
        <ChipList items={items} tone={tone} emptyText={t('consultation.detail.none')} />
      ) : value !== null ? (
        <RawValue value={value} />
      ) : (
        <NotRecorded />
      )}
    </SubPanel>
  );
}

function SummaryBody({
  data,
  resolveHerbName,
}: {
  data: PatientClinicalSummaryDetailResponse;
  resolveHerbName?: (item: PrescriptionItemDto) => string;
}) {
  const { t } = useTranslation();
  const { clinicalSummary } = data;
  // Sections sit in a responsive grid (1 → 2 → 3 columns); the active
  // herbal prescriptions get the full width under them.
  const cell = { xs: 12, sm: 6, md: 4 } as const;
  return (
    <Grid container spacing={2}>
      <Grid size={cell}>
        <JsonStringList label={t('consultation.detail.allergies')} value={clinicalSummary.allergiesJson}
          icon={<WarningAmberOutlined />} tone="error" />
      </Grid>
      <Grid size={cell}>
        <JsonStringList label={t('consultation.detail.conditions')} value={clinicalSummary.chronicConditionsJson}
          icon={<MonitorHeartOutlined />} tone="warning" />
      </Grid>
      <Grid size={cell}>
        <JsonStringList label={t('consultation.detail.medications')} value={clinicalSummary.activeMedicationsJson}
          icon={<MedicationOutlined />} tone="info" />
      </Grid>
      <Grid size={{ xs: 12, sm: 6, md: 4 }}>
        <JsonStringList label={t('consultation.detail.surgeries')} value={clinicalSummary.majorSurgeriesJson}
          icon={<HealingOutlined />} tone="secondary" />
      </Grid>
      <Grid size={{ xs: 12, sm: 6, md: 8 }}>
        <ActiveHerbsList value={clinicalSummary.activeHerbalPrescriptionsJson} resolveHerbName={resolveHerbName} />
      </Grid>
    </Grid>
  );
}

/**
 * The summary's `activeHerbalPrescriptionsJson` is an array of
 * prescription OBJECTS (number + issued date + an `Items` array of
 * unified prescription items), not a flat string array — rendering it
 * through `JsonStringList` fell back to the raw JSON string (seen live
 * 2026-11-30 on RX-20261130-70263328). Each prescription renders as
 * its number, issued date, and its items (name · dosage · frequency ·
 * duration), same line format as the recommendation tab. A Herb item
 * with a catalog herbId resolves to the current UI language; a
 * Medication item (or a typed herb) shows its stored name verbatim.
 * Malformed JSON still falls back to the raw string, never a crash.
 */
function ActiveHerbsList({
  value,
  resolveHerbName,
}: {
  value: string | null;
  resolveHerbName?: (item: PrescriptionItemDto) => string;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const prescriptions = parseActiveHerbalPrescriptions(value);
  return (
    <SubPanel icon={<SpaOutlined />} title={t('consultation.detail.activeHerbs')} tone="success">
      {prescriptions === null && value !== null && <RawValue value={value} />}
      {prescriptions === null && value === null && <NotRecorded />}
      {prescriptions !== null && prescriptions.length === 0 && (
        <Typography variant="body2" sx={{ color: 'text.secondary' }}>
          {t('consultation.detail.none')}
        </Typography>
      )}
      {prescriptions !== null && prescriptions.length > 0 && (
        <Stack sx={{ gap: 1.5 }}>
          {prescriptions.map((p, i) => (
            <Box
              key={p.prescriptionId ?? p.prescriptionNumber ?? `rx-${i}`}
              sx={{ pt: i === 0 ? 0 : 1.5, borderTop: i === 0 ? 0 : '1px solid', borderColor: 'surface.line2' }}
            >
              <Box sx={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap' }}>
                {p.prescriptionNumber && (
                  <Box>
                    <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
                      {t('consultation.detail.prescriptionNumber')}
                    </Typography>
                    <Typography variant="body2" dir="ltr" sx={{ ...numericSx, fontWeight: 600, textAlign: 'start' }}>
                      {p.prescriptionNumber}
                    </Typography>
                  </Box>
                )}
                {p.issuedAtUtc && (
                  <Typography variant="caption" sx={{ color: 'text.secondary' }}>
                    {t('consultation.detail.activeHerbIssuedAt')}:{' '}
                    <Box component="time" dateTime={p.issuedAtUtc} sx={{ ...numericSx, ...ltrIsolateSx }}>{formatDateTime(p.issuedAtUtc, language)}</Box>
                  </Typography>
                )}
              </Box>
              {p.items.length > 0 && (
                <Box component="ul" sx={{ listStyle: 'none', m: 0, mt: 1, p: 0, display: 'grid', gap: 0.75 }}>
                  {p.items.map((h, j) => (
                    <Box
                      component="li"
                      key={h.herbId ?? `${h.name}-${j}`}
                      sx={{ display: 'flex', alignItems: 'center', gap: 1 }}
                    >
                      <Box aria-hidden sx={{ width: 6, height: 6, borderRadius: '50%', bgcolor: 'status.ok', flexShrink: 0 }} />
                      <Typography variant="body2">
                        {[
                          resolveHerbName ? resolveHerbName(h) : h.name,
                          h.dosage,
                          h.frequency,
                          // Per-item duration is a free-text string
                          // (new backend) — shown verbatim, never
                          // reformatted into a day count.
                          h.duration,
                        ]
                          .filter(Boolean)
                          .join(' · ')}
                      </Typography>
                    </Box>
                  ))}
                </Box>
              )}
            </Box>
          ))}
        </Stack>
      )}
    </SubPanel>
  );
}
