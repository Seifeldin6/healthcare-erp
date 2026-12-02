import { Alert, Box, Card, CardContent, Grid, Skeleton, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import type { PatientClinicalSummaryDetailResponse, PrescribedHerbItem } from '../api/consultationApi';
import { useClinicalSummary } from '../hooks/useConsultations';
import { isString, parseActiveHerbalPrescriptions, parseJsonArray } from '../utils/json';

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
  resolveHerbName?: (item: PrescribedHerbItem) => string;
}

export function ClinicalSummaryCard({ patientId, resolveHerbName }: ClinicalSummaryCardProps) {
  const { t } = useTranslation();
  const summary = useClinicalSummary(patientId, true);

  return (
    <Card sx={{ height: '100%' }}>
      <CardContent>
        <Stack sx={{ gap: 1.5 }}>
          <Typography variant="h6">{t('consultation.detail.clinicalSummary')}</Typography>
          {summary.isLoading && <Skeleton height={120} />}
          {summary.isError && isUnavailable(summary.error) && (
            <Alert severity="info" variant="outlined">
              {t('consultation.detail.summaryUnavailable')}
            </Alert>
          )}
          {summary.isError && !isUnavailable(summary.error) && (
            <ErrorState onRetry={() => void summary.refetch()} minHeight={100} />
          )}
          {summary.data && <SummaryBody data={summary.data} resolveHerbName={resolveHerbName} />}
        </Stack>
      </CardContent>
    </Card>
  );
}

/** 403 (no consent on the server side) and 404 (no summary) are "not available", not crashes. */
function isUnavailable(e: unknown): boolean {
  return e instanceof ApiError && (e.status === 403 || e.status === 404);
}

function JsonStringList({ label, value }: { label: string; value: string | null }) {
  const { t } = useTranslation();
  const items = parseJsonArray(value, isString);
  return (
    <Box>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      {items === null && value !== null && (
        <Typography component="pre" dir="auto" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontFamily: 'inherit', mt: 0.5 }}>
          {value}
        </Typography>
      )}
      {items !== null && items.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
          {t('consultation.detail.none')}
        </Typography>
      )}
      {items !== null && items.length > 0 && (
        <Box component="ul" sx={{ m: 0, mt: 0.5, ps: 2.5 }}>
          {items.map((item) => (
            <Typography key={item} component="li" variant="body2">
              {item}
            </Typography>
          ))}
        </Box>
      )}
    </Box>
  );
}

function SummaryBody({
  data,
  resolveHerbName,
}: {
  data: PatientClinicalSummaryDetailResponse;
  resolveHerbName?: (item: PrescribedHerbItem) => string;
}) {
  const { t } = useTranslation();
  const { patient, clinicalSummary } = data;
  return (
    <>
      <Typography variant="body2">
        {patient.fullName ?? t('consultation.detail.patientId', { id: shortId(patient.id) })}
        {' · '}
        <Typography component="span" dir="ltr" variant="body2" color="text.secondary">
          {/* Short id only, like every other page — the full patient GUID
              is a technical identifier with no place in the UI. */}
          {shortId(patient.id)}
        </Typography>
      </Typography>
      {/* The sections share the wide full-width card in two columns on
          desktop (one column on mobile) so it stays compact instead of
          a single long list. The name line above stays full width. */}
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, sm: 6 }}>
          <JsonStringList label={t('consultation.detail.allergies')} value={clinicalSummary.allergiesJson} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <JsonStringList label={t('consultation.detail.conditions')} value={clinicalSummary.chronicConditionsJson} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <JsonStringList label={t('consultation.detail.medications')} value={clinicalSummary.activeMedicationsJson} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <ActiveHerbsList
            value={clinicalSummary.activeHerbalPrescriptionsJson}
            resolveHerbName={resolveHerbName}
          />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <JsonStringList label={t('consultation.detail.surgeries')} value={clinicalSummary.majorSurgeriesJson} />
        </Grid>
      </Grid>
    </>
  );
}

/**
 * The summary's `activeHerbalPrescriptionsJson` is an array of
 * prescription OBJECTS (number + issued date + a `Herbs` array), not a
 * flat string array — rendering it through `JsonStringList` fell back
 * to the raw JSON string (seen live 2026-11-30 on RX-20261130-70263328).
 * Each prescription renders as its number, issued date, and its herbs
 * (name · dosage · frequency · duration), same line format as the
 * recommendation tab. Malformed JSON still falls back to the raw
 * string, never a crash.
 */
function ActiveHerbsList({
  value,
  resolveHerbName,
}: {
  value: string | null;
  resolveHerbName?: (item: PrescribedHerbItem) => string;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const prescriptions = parseActiveHerbalPrescriptions(value);
  return (
    <Box>
      <Typography variant="caption" color="text.secondary">
        {t('consultation.detail.activeHerbs')}
      </Typography>
      {prescriptions === null && value !== null && (
        <Typography component="pre" dir="auto" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontFamily: 'inherit', mt: 0.5 }}>
          {value}
        </Typography>
      )}
      {prescriptions !== null && prescriptions.length === 0 && (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
          {t('consultation.detail.none')}
        </Typography>
      )}
      {prescriptions !== null && prescriptions.length > 0 && (
        <Stack sx={{ gap: 1, mt: 0.5 }}>
          {prescriptions.map((p, i) => (
            <Box key={p.prescriptionId ?? p.prescriptionNumber ?? `rx-${i}`}>
              {p.prescriptionNumber && (
                <>
                  <Typography variant="caption" color="text.secondary">
                    {t('consultation.detail.prescriptionNumber')}
                  </Typography>
                  <Typography variant="body2" dir="ltr" sx={{ fontWeight: 600 }}>
                    {p.prescriptionNumber}
                  </Typography>
                </>
              )}
              {p.issuedAtUtc && (
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.25 }}>
                  {t('consultation.detail.activeHerbIssuedAt')}: {formatDateTime(p.issuedAtUtc, language)}
                </Typography>
              )}
              {p.herbs.length > 0 && (
                <Box component="ul" sx={{ m: 0, mt: 0.5, ps: 2.5 }}>
                  {p.herbs.map((h, j) => (
                    <Typography key={h.herbId ?? `${h.herbName}-${j}`} component="li" variant="body2">
                      {[
                        resolveHerbName ? resolveHerbName(h) : h.herbName,
                        h.dosage,
                        h.frequency,
                        h.durationDays !== null && h.durationDays !== undefined
                          ? t('consultation.detail.herbDuration', { days: h.durationDays })
                          : null,
                      ]
                        .filter(Boolean)
                        .join(' · ')}
                    </Typography>
                  ))}
                </Box>
              )}
            </Box>
          ))}
        </Stack>
      )}
    </Box>
  );
}
