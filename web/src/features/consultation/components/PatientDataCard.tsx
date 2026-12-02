import { Alert, Box, Card, CardContent, Grid, Skeleton, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { useUiStore } from '@/app/store/uiStore';
import {
  calculateAge,
  formatBloodType,
  formatDate,
  formatGender,
  shortId,
} from '@/shared/utils/format';
import type { PatientProfileResponse } from '../api/consultationApi';
import { useClinicalSummary } from '../hooks/useConsultations';

/**
 * Patient identity card (overview tab, first card in the patient column).
 *
 * Everything shown comes from the clinical-summary endpoint's `patient`
 * object (contract §3.2, ClinicalStaff + consent) — the SAME query the
 * summary card uses, so this adds no network request. Age is computed
 * from the returned `dateOfBirth`; gender / blood type are the backend
 * enum values shown localized.
 *
 * The patient's own phone IS in that DTO now (BACKEND_FIXES.md #24:
 * `phoneNumber` from the linked user account, treating pharmacist +
 * consent only). It is always rendered — a dash when the backend did
 * not return it — never invented. The emergency contact's phone stays
 * under its own label, clearly separate.
 */
export function PatientDataCard({ patientId }: { patientId: string }) {
  const { t } = useTranslation();
  const summary = useClinicalSummary(patientId, true);

  return (
    // Height 100% so the card fills its grid row (row 1 pairs it with
    // the case-info card — both end on the same edge).
    <Card sx={{ height: '100%' }}>
      <CardContent>
        <Stack sx={{ gap: 1.5 }}>
          <Typography variant="h6">{t('consultation.detail.patientData')}</Typography>
          {summary.isLoading && <Skeleton height={120} />}
          {summary.isError && isUnavailable(summary.error) && (
            <Alert severity="info" variant="outlined">
              {t('consultation.detail.summaryUnavailable')}
            </Alert>
          )}
          {summary.isError && !isUnavailable(summary.error) && (
            <ErrorState onRetry={() => void summary.refetch()} minHeight={100} />
          )}
          {summary.data && <PatientBody patient={summary.data.patient} />}
        </Stack>
      </CardContent>
    </Card>
  );
}

/** 403 (no consent on the server side) and 404 (no summary) are "not available", not crashes. */
function isUnavailable(e: unknown): boolean {
  return e instanceof ApiError && (e.status === 403 || e.status === 404);
}

function PatientBody({ patient }: { patient: PatientProfileResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const age = calculateAge(patient.dateOfBirth);

  return (
    <>
      <Box>
        <Typography variant="body1" dir="auto" sx={{ fontWeight: 600 }}>
          {patient.fullName ?? t('consultation.detail.patientId', { id: patient.id })}
        </Typography>
        <Typography variant="body2" color="text.secondary">
          {t('consultation.detail.patientId', { id: shortId(patient.id) })}
        </Typography>
      </Box>
      <Grid container spacing={1.5}>
        <PatientField
          label={t('consultation.detail.patientAge')}
          value={age !== null ? t('consultation.detail.ageValue', { age }) : '—'}
        />
        <PatientField
          label={t('consultation.detail.dateOfBirth')}
          value={formatDate(patient.dateOfBirth, language)}
        />
        <PatientField
          label={t('consultation.detail.gender')}
          value={formatGender(patient.gender, language)}
        />
        <PatientField
          label={t('consultation.detail.bloodType')}
          value={formatBloodType(patient.bloodType, language)}
        />
        <PatientField
          label={t('consultation.detail.weight')}
          value={t('consultation.detail.weightValue', { kg: patient.weightKg })}
        />
        <PatientField
          label={t('consultation.detail.height')}
          value={t('consultation.detail.heightValue', { cm: patient.heightCm })}
        />
      </Grid>
      {patient.email && (
        <PatientField label={t('consultation.detail.email')} value={patient.email} ltr />
      )}
      {patient.nationalId && (
        <PatientField label={t('consultation.detail.nationalId')} value={patient.nationalId} ltr />
      )}
      {/* Always rendered: a dash when the backend did not return a phone
          (no consent / not the treating pharmacist / older server) —
          never an invented number. */}
      <PatientField
        label={t('consultation.detail.patientPhone')}
        value={patient.phoneNumber ?? '—'}
        ltr
      />
      {(patient.emergencyContactName ?? patient.emergencyContactPhone) && (
        <PatientField
          label={t('consultation.detail.emergencyContact')}
          value={[patient.emergencyContactName, patient.emergencyContactPhone]
            .filter(Boolean)
            .join(' · ')}
        />
      )}
    </>
  );
}

function PatientField({
  label,
  value,
  ltr = false,
}: {
  label: string;
  value: string;
  ltr?: boolean;
}) {
  return (
    <Grid size={{ xs: 6 }}>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      <Typography variant="body2" dir={ltr ? 'ltr' : 'auto'} sx={{ mt: 0.25, overflowWrap: 'anywhere' }}>
        {value}
      </Typography>
    </Grid>
  );
}
