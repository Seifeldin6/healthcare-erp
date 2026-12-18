import type { ReactNode } from 'react';
import { Box, Button, Link as MuiLink, Stack, Typography } from '@mui/material';
import AssignmentOutlined from '@mui/icons-material/AssignmentOutlined';
import ForumOutlined from '@mui/icons-material/ForumOutlined';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { StatusIndicator } from '@/shared/components/StatusBadge';
import type { Language } from '@/shared/types/common';
import { useUiStore } from '@/app/store/uiStore';
import { formatFee } from '@/shared/utils/format';
import { numericSx, readoutSx, tokens } from '@/shared/theme/theme';
import { useDashboard } from '../hooks/useDashboard';
import { ConsultationRow } from '../components/ConsultationRow';
import { SectionCard } from '../components/detailUi';
import { PageSection } from '@/shared/components/PageSection';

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
  const fullName = dashboard.data?.fullName ?? null;
  const allPlaceholdersNull =
    stats != null &&
    stats.awaitingPatient == null &&
    stats.rating == null &&
    stats.pendingEarnings == null;

  return (
    <>
      <Header
        fullName={fullName}
        instrument={
          dashboard.isSuccess && stats ? (
            // The page's instrument: the four live counts, each label a link
            // to the list it counts.
            <ReadoutStrip variant="inline" aria-label={t('consultation.dashboard.title')}>
              <Readout
                testId="stat-card"
                size="lg"
                label={<StatLink to="/app/consultations">{t('consultation.dashboard.waiting')}</StatLink>}
                value={stats.waiting}
              />
              <Readout
                testId="stat-card"
                size="lg"
                label={<StatLink to="/app/consultations">{t('consultation.dashboard.inProgress')}</StatLink>}
                value={stats.inProgress}
              />
              <Readout
                testId="stat-card"
                size="lg"
                label={<StatLink to="/app/history">{t('consultation.dashboard.completedToday')}</StatLink>}
                value={stats.completedToday}
              />
              <Readout
                testId="stat-card"
                size="lg"
                label={<StatLink to="/app/messages">{t('consultation.dashboard.unreadMessages')}</StatLink>}
                value={stats.unreadMessages}
              />
            </ReadoutStrip>
          ) : undefined
        }
      />

      {dashboard.isLoading && <LoadingState minHeight={220} />}

      {dashboard.isError && notAvailable && (
        <EmptyState
          title={t('consultation.dashboard.notAvailable')}
          action={
            <Button component={RouterLink} to="/app/availability" variant="contained">
              {t('consultation.dashboard.availabilityLink')}
            </Button>
          }
        />
      )}
      {dashboard.isError && !notAvailable && <ErrorState onRetry={() => void dashboard.refetch()} />}

      {dashboard.isSuccess && stats && (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <Box
            sx={{
              display: 'grid',
              gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))' },
              gap: 2.5,
              // Two cards side by side: same top, same height.
              '& > section': { mt: '0 !important' },
            }}
          >
            <SectionCard title={t('consultation.availability.title')}>
              <AvailabilityStatus available={isAvailable} />
              <Box>
                <Button component={RouterLink} to="/app/availability" variant="outlined">
                  {t('consultation.dashboard.availabilityLink')}
                </Button>
              </Box>
            </SectionCard>
            <SectionCard title={t('consultation.dashboard.notYetTitle')}>
              <Box component="dl" sx={{ m: 0 }}>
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
              </Box>
              {allPlaceholdersNull && (
                <Box sx={{ display: 'flex', gap: 1, alignItems: 'flex-start', color: 'text.secondary' }}>
                  <InfoOutlined aria-hidden sx={{ fontSize: 18, mt: 0.25 }} />
                  <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                    {t('consultation.dashboard.notComputedNote')}
                  </Typography>
                </Box>
              )}
            </SectionCard>
          </Box>

          <PageSection
            title={t('consultation.dashboard.recentCases')}
            actions={
              <MuiLink component={RouterLink} to="/app/consultations" variant="body2" sx={{ fontWeight: 600 }}>
                {t('consultation.dashboard.viewAll')}
              </MuiLink>
            }
          >
            {cases.length === 0 && (
              <EmptyState
                title={t('consultation.dashboard.noRecentCases')}
                description={t(
                  isAvailable ? 'consultExtra.ui.dashboard.noRecentAvailable' : 'consultExtra.ui.dashboard.noRecentOffline',
                )}
                minHeight={180}
                action={
                  isAvailable ? undefined : (
                    <Button component={RouterLink} to="/app/availability" variant="outlined">
                      {t('consultExtra.ui.dashboard.goOnline')}
                    </Button>
                  )
                }
              />
            )}
            {cases.length > 0 && (
              <Box>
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
              </Box>
            )}
          </PageSection>
        </Stack>
      )}
    </>
  );
}

/** A readout label that opens the list it counts. */
function StatLink({ to, children }: { to: string; children: string }) {
  return (
    <MuiLink component={RouterLink} to={to} underline="hover" sx={{ color: 'inherit' }}>
      {children}
    </MuiLink>
  );
}

/**
 * The consultant's display name in the dashboard banner: "د/<name>" in
 * Arabic, "Dr. <name>" in English. A stored name that already carries a
 * title ("د/", "د.", "دكتور"/"دكتورة", "Dr."/"Doctor") is stripped first
 * so the prefix never doubles ("د/د/أحمد" is never rendered). A null or
 * blank name stays null — the banner shows no name line at all rather
 * than an invented one.
 */
export function formatDoctorName(
  fullName: string | null | undefined,
  language: Language,
): string | null {
  const raw = fullName?.trim();
  if (!raw) return null;
  const stripped = raw.replace(/^(?:د\s*\/|د\.|(?:ال)?دكتورة|(?:ال)?دكتور|Dr\.?|Doctor)\s*/i, '').trim();
  if (!stripped) return null;
  return language === 'ar' ? `د/${stripped}` : `Dr. ${stripped}`;
}

/** The faceplate: title, the consultant's name and today's date, quick links, and the live counts. */
function Header({ fullName, instrument }: { fullName: string | null; instrument?: ReactNode }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const doctorName = formatDoctorName(fullName, language);
  const today = new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', {
    weekday: 'long',
    day: 'numeric',
    month: 'long',
    year: 'numeric',
  }).format(new Date());

  return (
    <PageHeader
      title={t('consultation.dashboard.title')}
      subtitle={
        <Box component="span" sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 2, rowGap: 0.25 }}>
          {doctorName && (
            <Box component="span" sx={{ fontWeight: 600, color: 'text.primary' }}>
              {doctorName}
            </Box>
          )}
          <Box component="span" sx={numericSx}>
            {today}
          </Box>
        </Box>
      }
      actions={
        <>
          <Button component={RouterLink} to="/app/consultations" variant="contained" startIcon={<AssignmentOutlined />}>
            {t('nav.cases')}
          </Button>
          <Button component={RouterLink} to="/app/messages" variant="outlined" startIcon={<ForumOutlined />}>
            {t('nav.messages')}
          </Button>
        </>
      }
      instrument={instrument}
    />
  );
}

function AvailabilityStatus({ available }: { available: boolean }) {
  const { t } = useTranslation();
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25 }}>
      <StatusIndicator tone={available ? 'success' : 'neutral'} shape={available ? 'dot' : 'square'} size={12} />
      <Typography variant="body1" sx={{ fontWeight: 600, color: available ? 'status.ok' : 'text.secondary' }}>
        {t(`consultation.availability.status.${available ? 'available' : 'offline'}`)}
      </Typography>
    </Box>
  );
}

/** One ruled label/figure line of the "not available yet" list. */
function PlaceholderRow({ label, display }: { label: string; display: string }) {
  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'baseline',
        gap: 1.5,
        py: 1,
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 0 },
      }}
    >
      <Typography component="dt" variant="body2" sx={{ flex: 1, color: 'text.secondary' }}>
        {label}
      </Typography>
      <Typography component="dd" sx={{ ...readoutSx, m: 0, fontSize: 20, color: display === '—' ? 'text.disabled' : 'text.primary' }}>
        {display}
      </Typography>
    </Box>
  );
}
