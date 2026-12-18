import { useMemo } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { bookingsApi } from '../api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '../api/directoryApi';
import { visitsApi } from '../api/visitsApi';
import { TimeTile } from '@/shared/components/TimeTile';
import { WorkSection } from '../components/WorkSection';
import {
  DashboardBookingRow,
  DashboardColumns,
  DashboardDate,
  DashboardEmpty,
  DashboardStatCard,
  DashboardStatStrip,
  DashboardViewAll,
  EGYPT_TIME_ZONE,
  apiErrorDescription,
  cairoTodayBounds,
} from './TenantDashboardPage';

const PAGE_SIZE = 5;

/**
 * Live updates for the Doctor (Adel, 2026-12-09: Reception's changes
 * must show up on the Doctor's already-open pages without a manual
 * refresh). Only today's bookings refetch on this interval —
 * completed visits and upcoming slots do not poll.
 */
const DOCTOR_LIVE_REFETCH_MS = 30_000;

/**
 * Doctor dashboard — the doctor's own day: today's bookings,
 * completed visits and upcoming slots.
 *
 * NOTE: consultation cases are deliberately NOT shown here.
 * `GET /api/consultations` returns 404 `CONSULTANT_NOT_FOUND`
 * for a doctor with no consultant profile (e.g. the seeded
 * doctor@erp.local), and a failed cases query used to fail the
 * whole page. Restoring cases needs a backend change.
 *
 * Scoping is the backend's own (spec §6.2, §8.7): a Doctor calling
 * `GET /bookings` or `GET /reports/visits` with NO `doctorUserId`
 * param sees only their own rows. The page still passes
 * `doctorUserId` explicitly (same pattern as BookingsPage) so the
 * intent is visible in the query and the tests can assert it.
 * `GET /schedules/slots` has no such rule — the `doctorUserId`
 * filter is what scopes the upcoming slots to the doctor.
 *
 * - Today's bookings: `GET /bookings` with `doctorUserId=self` and
 *   `from`/`to` = today in Cairo; `totalCount` is the count, the
 *   first 5 rows keep the server order (spec A15).
 * - Completed visits: `GET /reports/visits` with
 *   `doctorUserId=self` + `status=Completed`; `totalCount` is the
 *   count. A report row is one row per booking and a `Completed`
 *   booking always has a visit (completing the visit is what sets
 *   the booking `Completed`, spec §8.1), so the count is the
 *   completed-visits count.
 * - Upcoming slots: `GET /schedules/slots` with
 *   `doctorUserId=self` and `from=now` — only `Available` future
 *   slots are ever returned (spec §4.7).
 */
/**
 * Doctor banner name (Adel, 2026-12-09): "د/ {name}" / "Dr. {name}".
 * The only name the session can know is the stored doctorName on his
 * own bookings/slots (login/JWT carry no display name; the staff
 * list is TenantAdmin-only). Stored names sometimes already carry a
 * prefix (typed at creation before this patch) — strip it first so
 * it is never doubled. Returns null when no name is known.
 */
function doctorBannerName(name: string | null | undefined, language: string): string | null {
  const raw = name?.trim();
  if (!raw) return null;
  const bare = raw.replace(/^(د\/|دكتور|Dr\.?)\s*/i, '').trim();
  if (!bare) return null;
  return language === 'ar' ? `د/ ${bare}` : `Dr. ${bare}`;
}

export function DoctorDashboardPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const userId = useAuthStore((s) => s.user?.id);
  const { from, to } = cairoTodayBounds();
  // Pinned once per mount: a fresh `new Date().toISOString()` on
  // every render would change the slots query key every render and
  // refetch forever.
  const nowIso = useMemo(() => new Date().toISOString(), []);

  const todayBookings = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'doctor-today', userId, from, to],
    queryFn: () =>
      bookingsApi.listBookings({ doctorUserId: userId, from, to, pageNumber: 1, pageSize: PAGE_SIZE }),
    enabled: Boolean(userId),
    // Live updates (Adel, 2026-12-09): Reception's reschedule/swap/
    // check-in/no-show shows up on the Doctor's already-open
    // dashboard within seconds.
    refetchInterval: DOCTOR_LIVE_REFETCH_MS,
  });
  const completedVisits = useQuery({
    queryKey: ['hospital-bookings', 'doctor-completed', userId],
    queryFn: () =>
      visitsApi.listVisitReports({ doctorUserId: userId, status: 'Completed', pageNumber: 1, pageSize: 1 }),
    enabled: Boolean(userId),
  });
  const slots = useQuery({
    queryKey: [...hospitalBookingsKeys.slots({ doctorUserId: userId, from: nowIso }), 'doctor-dashboard'],
    queryFn: () =>
      directoryApi.listSlots({ doctorUserId: userId, from: nowIso, pageNumber: 1, pageSize: PAGE_SIZE }),
    enabled: Boolean(userId),
  });

  const isLoading =
    todayBookings.isPending || completedVisits.isPending || slots.isPending;
  const isError =
    todayBookings.isError || completedVisits.isError || slots.isError;
  const refetchAll = () => {
    void todayBookings.refetch();
    void completedVisits.refetch();
    void slots.refetch();
  };

  const todayItems = todayBookings.data?.items ?? [];
  const slotItems = slots.data?.items ?? [];
  // Banner name: today's bookings first, then his upcoming slots —
  // both carry the stored doctorName (what was typed at creation,
  // or the session name for slots created after this patch).
  const bannerName = doctorBannerName(
    todayItems.find((b) => b.doctorName)?.doctorName ??
      slotItems.find((s) => s.doctorName)?.doctorName,
    language,
  );

  if (!userId) {
    return (
      <Box>
        <PageHeader
          title={t('hospitalBookings.dashboards.doctor.title')}
          subtitle={t('hospitalBookings.dashboards.doctor.subtitle')}
        />
        <Typography variant="body1">{t('hospitalBookings.dashboards.doctor.noSession')}</Typography>
      </Box>
    );
  }

  const ready = !isLoading && !isError;

  return (
    <Box>
      <PageHeader
        title={t('hospitalBookings.dashboards.doctor.title')}
        subtitle={
          bannerName ? (
            <Box component="span" sx={{ display: 'inline-flex', flexWrap: 'wrap', columnGap: 1.5 }}>
              <Box component="span" data-testid="doctor-banner-name" sx={{ fontWeight: 600, color: 'text.primary' }}>
                {bannerName}
              </Box>
              <span>{t('hospitalBookings.dashboards.doctor.subtitle')}</span>
            </Box>
          ) : (
            t('hospitalBookings.dashboards.doctor.subtitle')
          )
        }
        titleAdornment={<DashboardDate language={language} />}
        instrument={
          ready ? (
            <DashboardStatStrip columns={3}>
              <DashboardStatCard
                icon={<EventAvailableOutlined />} tone="success" to="/app/hospital-bookings/bookings"
                label={t('hospitalBookings.dashboards.doctor.todayBookings')}
                value={todayBookings.data?.totalCount ?? 0}
              />
              <DashboardStatCard
                icon={<CheckCircleOutlined />} tone="primary" to="/app/hospital-bookings/doctor-history"
                label={t('hospitalBookings.dashboards.doctor.completedVisits')}
                value={completedVisits.data?.totalCount ?? 0}
              />
              <DashboardStatCard
                icon={<ScheduleOutlined />} tone="warning" to="/app/hospital-bookings/slots"
                label={t('hospitalBookings.dashboards.doctor.upcomingSlots')}
                value={slots.data?.totalCount ?? 0}
              />
            </DashboardStatStrip>
          ) : undefined
        }
      />

      {isLoading && <LoadingState minHeight={220} />}
      {isError && (
        <ErrorState
          description={apiErrorDescription(
            todayBookings.error ?? completedVisits.error ?? slots.error,
          )}
          onRetry={refetchAll}
        />
      )}

      {ready && (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <DashboardColumns>
            <WorkSection
              title={t('hospitalBookings.dashboards.doctor.todayTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/bookings">
                  {t('hospitalBookings.dashboards.doctor.viewAll')}
                </DashboardViewAll>
              }
            >
              {todayItems.length === 0 && (
                <DashboardEmpty text={t('hospitalBookings.dashboards.doctor.todayEmpty')} />
              )}
              {todayItems.length > 0 && (
                <Box>
                  {todayItems.map((b) => (
                    <DashboardBookingRow key={b.id} booking={b} />
                  ))}
                </Box>
              )}
            </WorkSection>
            <WorkSection
              title={t('hospitalBookings.dashboards.doctor.slotsTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/slots">
                  {t('hospitalBookings.dashboards.doctor.viewAll')}
                </DashboardViewAll>
              }
            >
              {slotItems.length === 0 && (
                <DashboardEmpty text={t('hospitalBookings.dashboards.doctor.slotsEmpty')} />
              )}
              {slotItems.length > 0 && (
                <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
                  {slotItems.map((s) => (
                    <Box
                      component="li"
                      key={s.id}
                      sx={{ display: 'flex', alignItems: 'center', gap: 1.75, py: 1.25, borderBottom: '1px solid', borderColor: 'surface.line2', '&:last-of-type': { borderBottom: 0 } }}
                    >
                      <TimeTile iso={s.startAtUtc} language={language} timeZone={EGYPT_TIME_ZONE} tone="warning" />
                      <Box sx={{ flex: 1, minWidth: 0 }}>
                        <Typography variant="body2" sx={{ ...numericSx, fontWeight: 600 }}>
                          {formatDateTime(s.startAtUtc, language, EGYPT_TIME_ZONE)}
                          {' – '}
                          {formatDateTime(s.endAtUtc, language, EGYPT_TIME_ZONE)}
                        </Typography>
                        <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
                          <span>{s.specialty}</span>
                          <Box component="span" sx={numericSx}>{formatFee(s.consultationFee, language)}</Box>
                        </Typography>
                      </Box>
                    </Box>
                  ))}
                </Box>
              )}
            </WorkSection>
          </DashboardColumns>
        </Stack>
      )}
    </Box>
  );
}
