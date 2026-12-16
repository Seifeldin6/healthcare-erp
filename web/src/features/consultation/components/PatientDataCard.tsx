import { Alert, Box, Grid, Skeleton, Typography } from '@mui/material';
import CakeOutlined from '@mui/icons-material/CakeOutlined';
import CalendarMonthOutlined from '@mui/icons-material/CalendarMonthOutlined';
import WcOutlined from '@mui/icons-material/WcOutlined';
import Bloodtype from '@mui/icons-material/Bloodtype';
import MonitorWeightOutlined from '@mui/icons-material/MonitorWeightOutlined';
import Height from '@mui/icons-material/Height';
import EmailOutlined from '@mui/icons-material/EmailOutlined';
import PhoneOutlined from '@mui/icons-material/PhoneOutlined';
import BadgeOutlined from '@mui/icons-material/BadgeOutlined';
import ContactPhoneOutlined from '@mui/icons-material/ContactPhoneOutlined';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { useUiStore } from '@/app/store/uiStore';
import { numericSx } from '@/shared/theme/theme';
import {
  calculateAge,
  formatBloodType,
  formatDate,
  formatGender,
  shortId,
} from '@/shared/utils/format';
import type { PatientProfileResponse } from '../api/consultationApi';
import { useClinicalSummary } from '../hooks/useConsultations';
import { GroupLabel, InfoRow, InfoTile, SectionCard } from './detailUi';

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
    // SectionCard fills its grid row (row 1 pairs it with the case-info
    // card — both end on the same edge).
    <SectionCard title={t('consultation.detail.patientData')}>
      {summary.isLoading && <Skeleton variant="rounded" height={160} aria-label={t('common.loading')} />}
      {summary.isError && isUnavailable(summary.error) && (
        <Alert severity="info" variant="outlined">
          {t('consultation.detail.summaryUnavailable')}
        </Alert>
      )}
      {summary.isError && !isUnavailable(summary.error) && (
        <ErrorState onRetry={() => void summary.refetch()} minHeight={100} />
      )}
      {summary.data && <PatientBody patient={summary.data.patient} />}
    </SectionCard>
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
  const hasEmergency = Boolean(patient.emergencyContactName ?? patient.emergencyContactPhone);

  return (
    <>
      {/* Identity: the name as the panel heading, the short id under it (no avatar, no tint). */}
      <Box sx={{ minWidth: 0, pb: 1.5, borderBottom: '1px solid', borderColor: 'surface.line2' }}>
        <Typography component="p" dir="auto" sx={{ fontSize: 18, fontWeight: 600, lineHeight: 1.35, overflowWrap: 'anywhere' }}>
          {patient.fullName ?? t('consultation.detail.patientId', { id: patient.id })}
        </Typography>
        <Typography variant="body2" sx={{ color: 'text.secondary', ...numericSx }}>
          {t('consultation.detail.patientId', { id: shortId(patient.id) })}
        </Typography>
      </Box>

      <Box>
        <GroupLabel>{t('consultation.detail.sections.basics')}</GroupLabel>
        <Grid container spacing={1.5}>
          <Tile icon={<CakeOutlined />} label={t('consultation.detail.patientAge')}
            value={age !== null ? t('consultation.detail.ageValue', { age }) : '—'} />
          <Tile icon={<CalendarMonthOutlined />} label={t('consultation.detail.dateOfBirth')}
            value={formatDate(patient.dateOfBirth, language)} />
          <Tile icon={<WcOutlined />} label={t('consultation.detail.gender')}
            value={formatGender(patient.gender, language)} />
          <Tile icon={<Bloodtype />} tone="error" label={t('consultation.detail.bloodType')}
            value={formatBloodType(patient.bloodType, language)} ltr />
          <Tile icon={<MonitorWeightOutlined />} label={t('consultation.detail.weight')}
            value={t('consultation.detail.weightValue', { kg: patient.weightKg })} />
          <Tile icon={<Height />} label={t('consultation.detail.height')}
            value={t('consultation.detail.heightValue', { cm: patient.heightCm })} />
        </Grid>
      </Box>

      <Box>
        <GroupLabel>{t('consultation.detail.sections.contact')}</GroupLabel>
        <Grid container spacing={2}>
          {/* Always rendered: a dash when the backend did not return a phone
              (no consent / not the treating pharmacist / older server) —
              never an invented number. */}
          <Grid size={{ xs: 12, sm: 6 }}>
            <InfoRow icon={<PhoneOutlined />} label={t('consultation.detail.patientPhone')}
              value={patient.phoneNumber ?? '—'} ltr />
          </Grid>
          {patient.email && (
            <Grid size={{ xs: 12, sm: 6 }}>
              <InfoRow icon={<EmailOutlined />} label={t('consultation.detail.email')} value={patient.email} ltr />
            </Grid>
          )}
          {patient.nationalId && (
            <Grid size={{ xs: 12, sm: 6 }}>
              <InfoRow icon={<BadgeOutlined />} label={t('consultation.detail.nationalId')} value={patient.nationalId} ltr />
            </Grid>
          )}
          {hasEmergency && (
            <Grid size={{ xs: 12, sm: 6 }}>
              <InfoRow
                icon={<ContactPhoneOutlined />}
                tone="warning"
                label={t('consultation.detail.emergencyContact')}
                value={[patient.emergencyContactName, patient.emergencyContactPhone].filter(Boolean).join(' · ')}
              />
            </Grid>
          )}
        </Grid>
      </Box>
    </>
  );
}

function Tile(props: Parameters<typeof InfoTile>[0]) {
  return (
    <Grid size={{ xs: 6, sm: 4 }}>
      <InfoTile {...props} />
    </Grid>
  );
}
