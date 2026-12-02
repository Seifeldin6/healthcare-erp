import type { ReactNode } from 'react';
import {
  Box,
  Button,
  Card,
  CardContent,
  Grid,
  Link as MuiLink,
  Stack,
  Typography,
} from '@mui/material';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import ForumOutlined from '@mui/icons-material/ForumOutlined';
import HourglassEmptyOutlined from '@mui/icons-material/HourglassEmptyOutlined';
import InboxOutlined from '@mui/icons-material/InboxOutlined';
import InsightsOutlined from '@mui/icons-material/InsightsOutlined';
import MarkEmailUnreadOutlined from '@mui/icons-material/MarkEmailUnreadOutlined';
import PowerSettingsNew from '@mui/icons-material/PowerSettingsNew';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { useUiStore } from '@/app/store/uiStore';
import { formatFee } from '@/shared/utils/format';
import { useDashboard } from '../hooks/useDashboard';
import { ConsultationRow } from '../components/ConsultationRow';

/**
 * Pharmacist dashboard — the console home at /app (Step 8, replaces the
 * Step 3 Soon placeholder). Pharmacist-only: the route is guarded on
 * module + role Pharmacist + `consultation.dashboard.view` (registry), so
 * this page never renders for a patient.
 *
 * Honesty rules (contract §3.7, BACKEND_FIXES.md § Step 8):
 * - The 4 real stats (waiting, inProgress, completedToday,
 *   unreadMessages) show the backend's numbers as-is.
 * - The 3 placeholder stats (awaitingPatient, rating, pendingEarnings)
 *   are ALWAYS null in the backend — they render as "—" in a dedicated
 *   "not available yet" card with a note, NEVER as 0 and NEVER hidden.
 *   If the backend ever returns a real value for one of them, that value
 *   is shown instead (and the note disappears once all three are real).
 * - The patient is shown as a SHORTENED ID, labelled as an id — the DTO
 *   has no patient name (same rule as the consultations list, Step 5).
 *
 * A 403 here means "no permission OR no profile" — the endpoint returns
 * `Forbid` with no body for both (contract §3.7, no 404 in the live
 * swagger), so the UI cannot tell them apart and shows one honest note
 * covering both, pointing at the availability page (where a missing
 * profile is created and a pending one shows its status).
 */
export function DashboardPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const dashboard = useDashboard();

  const notAvailable =
    dashboard.error instanceof ApiError &&
    (dashboard.error.status === 403 || dashboard.error.status === 404);

  const stats = dashboard.data?.stats;
  const cases = dashboard.data?.recentCases ?? [];
  const isAvailable = dashboard.data?.isAvailableForRequests ?? false;
  const allPlaceholdersNull =
    stats != null &&
    stats.awaitingPatient == null &&
    stats.rating == null &&
    stats.pendingEarnings == null;

  return (
    <>
      <PageHeader
        title={t('consultation.dashboard.title')}
        subtitle={t('consultation.dashboard.subtitle')}
      />

      {dashboard.isLoading && <LoadingState minHeight={220} />}

      {dashboard.isError && notAvailable && (
        <Card>
          <CardContent>
            <Typography variant="body1" sx={{ mb: 1 }}>
              {t('consultation.dashboard.notAvailable')}
            </Typography>
            <MuiLink component={RouterLink} to="/app/availability">
              {t('consultation.dashboard.availabilityLink')}
            </MuiLink>
          </CardContent>
        </Card>
      )}
      {dashboard.isError && !notAvailable && <ErrorState onRetry={() => void dashboard.refetch()} />}

      {dashboard.isSuccess && stats && (
        <Stack sx={{ gap: 2.5 }}>
          <Grid container spacing={2.5}>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatCard
                icon={<HourglassEmptyOutlined />}
                label={t('consultation.dashboard.waiting')}
                value={stats.waiting}
              />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatCard
                icon={<ForumOutlined />}
                label={t('consultation.dashboard.inProgress')}
                value={stats.inProgress}
              />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatCard
                icon={<CheckCircleOutlined />}
                label={t('consultation.dashboard.completedToday')}
                value={stats.completedToday}
              />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatCard
                icon={<MarkEmailUnreadOutlined />}
                label={t('consultation.dashboard.unreadMessages')}
                value={stats.unreadMessages}
              />
            </Grid>
          </Grid>

          <Grid container spacing={2.5}>
            <Grid size={{ xs: 12, md: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
                  <Typography variant="h6" sx={{ mb: 1.5 }}>
                    {t('consultation.availability.title')}
                  </Typography>
                  <Box
                    sx={{
                      display: 'flex',
                      alignItems: 'center',
                      gap: 1.5,
                      p: 2,
                      mb: 1.5,
                      borderRadius: '12px',
                      bgcolor: isAvailable ? 'success.light' : 'action.hover',
                    }}
                  >
                    {isAvailable ? (
                      <CheckCircleOutlined sx={{ fontSize: 38, color: 'success.main', flexShrink: 0 }} />
                    ) : (
                      <PowerSettingsNew sx={{ fontSize: 38, color: 'text.secondary', flexShrink: 0 }} />
                    )}
                    <Typography variant="body1" sx={{ fontWeight: 700, lineHeight: 1.4 }}>
                      {t(`consultation.availability.status.${isAvailable ? 'available' : 'offline'}`)}
                    </Typography>
                  </Box>
                  <Box sx={{ mt: 'auto', pt: 1.5 }}>
                    <Button component={RouterLink} to="/app/availability" variant="outlined">
                      {t('consultation.dashboard.availabilityLink')}
                    </Button>
                  </Box>
                </CardContent>
              </Card>
            </Grid>
            <Grid size={{ xs: 12, md: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
                  <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, mb: 1 }}>
                    <InsightsOutlined sx={{ color: 'primary.main' }} />
                    <Typography variant="h6">{t('consultation.dashboard.notYetTitle')}</Typography>
                  </Box>
                  <PlaceholderRow
                    label={t('consultation.dashboard.awaitingPatient')}
                    display={stats.awaitingPatient == null ? '—' : String(stats.awaitingPatient)}
                  />
                  <PlaceholderRow
                    label={t('consultation.dashboard.rating')}
                    display={stats.rating == null ? '—' : stats.rating.toFixed(1)}
                  />
                  <PlaceholderRow
                    label={t('consultation.dashboard.pendingEarnings')}
                    display={stats.pendingEarnings == null ? '—' : formatFee(stats.pendingEarnings, language)}
                  />
                  {allPlaceholdersNull && (
                    <Typography variant="body2" color="text.secondary" sx={{ mt: 'auto', pt: 1 }}>
                      {t('consultation.dashboard.notComputedNote')}
                    </Typography>
                  )}
                </CardContent>
              </Card>
            </Grid>
          </Grid>

          <Box>
            <Box sx={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', gap: 2, mb: 1.5 }}>
              <Typography variant="h6">{t('consultation.dashboard.recentCases')}</Typography>
              <MuiLink component={RouterLink} to="/app/consultations" variant="body2">
                {t('consultation.dashboard.viewAll')}
              </MuiLink>
            </Box>
            {cases.length === 0 && (
              <Card>
                <CardContent>
                  <Stack sx={{ alignItems: 'center', textAlign: 'center', gap: 1, py: 4 }}>
                    <InboxOutlined sx={{ fontSize: 44, color: 'primary.light' }} />
                    <Typography color="text.secondary">{t('consultation.dashboard.noRecentCases')}</Typography>
                  </Stack>
                </CardContent>
              </Card>
            )}
            {cases.length > 0 && (
              <Stack sx={{ gap: 1.5 }}>
                {cases.map((c) => (
                  <ConsultationRow
                    key={c.id}
                    id={c.id}
                    patientId={c.patientId}
                    status={c.status}
                    chiefComplaintAndSymptoms={c.chiefComplaintAndSymptoms}
                    requestedAtUtc={c.requestedAtUtc}
                  />
                ))}
              </Stack>
            )}
          </Box>
        </Stack>
      )}
    </>
  );
}

function StatCard({ icon, label, value, hint }: { icon: ReactNode; label: string; value: number; hint?: string }) {
  // Old-project tile: icon + label on top, big value below (with an
  // optional hint). The value sits at the bottom via `mt: auto`, so all
  // four values share one baseline even when a label wraps. The Grid
  // stretches the row and each card is height 100%, so all four are
  // exactly equal height.
  return (
    <Card data-testid="stat-card" sx={{ height: '100%' }}>
      <CardContent sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, mb: 0.75 }}>
          <Box
            sx={{
              display: 'grid',
              placeItems: 'center',
              width: 36,
              height: 36,
              borderRadius: 2,
              bgcolor: 'action.hover',
              color: 'primary.main',
              flexShrink: 0,
            }}
          >
            {icon}
          </Box>
          <Typography variant="body2" color="text.secondary">
            {label}
          </Typography>
        </Box>
        <Typography variant="h4" sx={{ fontWeight: 700, lineHeight: 1.2, mt: 'auto' }}>
          {value}
        </Typography>
        {hint && (
          <Typography variant="caption" color="text.secondary">
            {hint}
          </Typography>
        )}
      </CardContent>
    </Card>
  );
}

function PlaceholderRow({ label, display }: { label: string; display: string }) {
  return (
    <Box sx={{ display: 'flex', justifyContent: 'space-between', gap: 2, py: 0.75 }}>
      <Typography variant="body2">{label}</Typography>
      <Typography variant="body2" sx={{ fontWeight: 700 }}>
        {display}
      </Typography>
    </Box>
  );
}
