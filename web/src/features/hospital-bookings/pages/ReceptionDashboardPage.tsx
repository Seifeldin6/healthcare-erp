import { Box, Button, Stack, Typography } from '@mui/material';
import LocalHospitalOutlined from '@mui/icons-material/LocalHospitalOutlined';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import HowToRegOutlined from '@mui/icons-material/HowToRegOutlined';
import PersonAddAltOutlined from '@mui/icons-material/PersonAddAltOutlined';
import EventBusyOutlined from '@mui/icons-material/EventBusyOutlined';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { bookingsApi } from '../api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '../api/directoryApi';
import { tenantHospitals } from '../api/hospitalScope';
import { doctorDisplayName, doctorsFromSlots, type DoctorSummary } from '../api/doctorDirectory';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import type { ScheduleSlotResponse } from '../api/types';
import { useMemo } from 'react';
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

const PAGE_SIZE = 100;
const LIST_SHOWN = 5;

/**
 * Reception dashboard — today's front-desk queue: today's bookings,
 * the check-ins still pending, today's no-shows, and the walk-in
 * quick action.
 *
 * Scoping (spec A8 — `GET /bookings` has no tenant scoping for
 * Reception, and it takes only a single `hospitalCenterId`, so it
 * cannot server-filter to all of the tenant's hospitals at once):
 * the TenantDashboardPage precedent — fetch one page of 100 per
 * metric and filter client-side to the session tenant's hospitals
 * (`hospitalScope.ts`, fail-closed on a null tenantId). The counts
 * are the filtered lengths, NOT the server `totalCount` (that counts
 * every tenant), and the lists keep the server order (spec A15:
 * `scheduledStartUtc` asc, then priority desc) — the next check-ins
 * are the top of the queue, not re-sorted client-side. Caveat, same
 * as the tenant dashboard: a day with more than 100 bookings across
 * all tenants truncates the page before filtering.
 *
 * All three numbers come from `GET /bookings` with `from`/`to` =
 * today in Cairo (spec §6.2), each with its own status filter:
 * - Today's bookings: no status filter.
 * - Pending check-ins: `status=Confirmed` — a booking still waiting
 *   to be checked in. (Check-in itself accepts any non-terminal
 *   status, spec A2, but the queue shown here is the `Confirmed`
 *   one.)
 * - Today's no-shows: `status=NoShow`.
 *
 * The walk-in action is a link to the bookings page, where the
 * walk-in dialog lives (BookingsPage) — the dialog is NOT rebuilt
 * here.
 */
export function ReceptionDashboardPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const tenantId = useAuthStore((s) => s.user?.tenantId);
  const { from, to } = cairoTodayBounds();

  // The session branch (hospital center) she works in — chosen at sign-in
  // or with the branch switcher (`/core/me`). Without one: tenant-wide view.
  const { profile } = useAccess();
  const myHospitalId = profile?.branchId ?? null;
  const nowIso = useMemo(() => new Date().toISOString(), []);
  const freeSlots = useQuery({
    queryKey: [...hospitalBookingsKeys.all, 'reception-free-slots', myHospitalId, nowIso],
    queryFn: () =>
      directoryApi.listSlots({ hospitalCenterId: myHospitalId ?? undefined, from: nowIso, pageNumber: 1, pageSize: 100 }),
    enabled: myHospitalId !== null,
    retry: false,
    refetchInterval: 30_000,
  });
  const hospitals = useQuery({
    queryKey: [...hospitalBookingsKeys.hospitals(), 'reception-dashboard'],
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
    enabled: Boolean(tenantId),
  });
  const todayBookings = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'reception-today', from, to],
    queryFn: () => bookingsApi.listBookings({ from, to, pageNumber: 1, pageSize: PAGE_SIZE }),
    enabled: Boolean(tenantId),
  });
  const pendingCheckIns = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'reception-checkins', from, to],
    queryFn: () =>
      bookingsApi.listBookings({ from, to, status: 'Confirmed', pageNumber: 1, pageSize: PAGE_SIZE }),
    enabled: Boolean(tenantId),
  });
  const noShows = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'reception-noshows', from, to],
    queryFn: () =>
      bookingsApi.listBookings({ from, to, status: 'NoShow', pageNumber: 1, pageSize: PAGE_SIZE }),
    enabled: Boolean(tenantId),
  });

  const isLoading =
    hospitals.isPending || todayBookings.isPending || pendingCheckIns.isPending || noShows.isPending;
  const isError =
    hospitals.isError || todayBookings.isError || pendingCheckIns.isError || noShows.isError;
  const refetchAll = () => {
    void hospitals.refetch();
    void todayBookings.refetch();
    void pendingCheckIns.refetch();
    void noShows.refetch();
  };

  // Only the session tenant's hospitals count — the server returns
  // every tenant's bookings, so filter here (never trust the server
  // totalCount for a scoped role).
  // With a profile she works at exactly ONE hospital; without one, all of the tenant's.
  const myHospitalIds = new Set(
    myHospitalId
      ? [myHospitalId]
      : tenantHospitals(hospitals.data?.items ?? [], tenantId).map((h) => h.id),
  );
  const todayMine = (todayBookings.data?.items ?? []).filter((b) => myHospitalIds.has(b.hospitalCenterId));
  const checkInsMine = (pendingCheckIns.data?.items ?? []).filter((b) =>
    myHospitalIds.has(b.hospitalCenterId),
  );
  const noShowsMine = (noShows.data?.items ?? []).filter((b) => myHospitalIds.has(b.hospitalCenterId));

  const todayItems = todayMine.slice(0, LIST_SHOWN);
  const checkInItems = checkInsMine.slice(0, LIST_SHOWN);

  if (!tenantId) {
    return (
      <Box>
        <PageHeader
          title={t('hospitalBookings.dashboards.reception.title')}
          subtitle={t('hospitalBookings.dashboards.reception.subtitle')}
        />
        <Typography variant="body1">{t('hospitalBookings.dashboards.reception.noTenant')}</Typography>
      </Box>
    );
  }

  const ready = !isLoading && !isError;

  return (
    <Box>
      <PageHeader
        title={t('hospitalBookings.dashboards.reception.title')}
        subtitle={
          profile ? (
            <Box component="span" data-testid="reception-welcome" sx={{ display: 'inline-flex', flexWrap: 'wrap', alignItems: 'center', columnGap: 1.5, rowGap: 0.25 }}>
              <span>{t('hospitalBookings.dashboards.reception.welcome', { name: profile.fullName })}</span>
              <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.5, '& svg': { fontSize: 16 } }}>
                <LocalHospitalOutlined aria-hidden />
                {profile.branchName ?? profile.tenantName ?? '—'}
              </Box>
            </Box>
          ) : (
            t('hospitalBookings.dashboards.reception.subtitle')
          )
        }
        titleAdornment={<DashboardDate language={language} />}
        actions={
          <Button
            component={RouterLink}
            to="/app/hospital-bookings/bookings"
            variant="contained"
            startIcon={<PersonAddAltOutlined />}
            data-testid="reception-walk-in"
          >
            {t('hospitalBookings.dashboards.reception.walkInButton')}
          </Button>
        }
        instrument={
          ready ? (
            <DashboardStatStrip columns={3}>
              <DashboardStatCard
                icon={<EventAvailableOutlined />} tone="success" to="/app/hospital-bookings/bookings"
                label={t('hospitalBookings.dashboards.reception.todayBookings')}
                value={todayMine.length}
              />
              <DashboardStatCard
                icon={<HowToRegOutlined />} tone="info" to="/app/hospital-bookings/bookings"
                label={t('hospitalBookings.dashboards.reception.pendingCheckIns')}
                value={checkInsMine.length}
              />
              <DashboardStatCard
                icon={<EventBusyOutlined />} tone="warning" to="/app/hospital-bookings/bookings"
                label={t('hospitalBookings.dashboards.reception.noShows')}
                value={noShowsMine.length}
              />
            </DashboardStatStrip>
          ) : undefined
        }
      />

      {isLoading && <LoadingState minHeight={220} />}
      {isError && (
        <ErrorState
          description={apiErrorDescription(
            hospitals.error ?? todayBookings.error ?? pendingCheckIns.error ?? noShows.error,
          )}
          onRetry={refetchAll}
        />
      )}

      {ready && (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <DashboardColumns>
            <WorkSection
              title={t('hospitalBookings.dashboards.reception.checkInsTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/bookings">
                  {t('hospitalBookings.dashboards.reception.viewAll')}
                </DashboardViewAll>
              }
            >
              {checkInItems.length === 0 && (
                <DashboardEmpty text={t('hospitalBookings.dashboards.reception.checkInsEmpty')} />
              )}
              {checkInItems.length > 0 && (
                <Box>
                  {checkInItems.map((b) => (
                    <DashboardBookingRow key={b.id} booking={b} />
                  ))}
                </Box>
              )}
            </WorkSection>
            <WorkSection
              title={t('hospitalBookings.dashboards.reception.todayTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/bookings">
                  {t('hospitalBookings.dashboards.reception.viewAll')}
                </DashboardViewAll>
              }
            >
              {todayItems.length === 0 && (
                <DashboardEmpty
                  text={t('hospitalBookings.dashboards.reception.todayEmpty')}
                  action={
                    <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                      {t('hospitalBookings.dashboards.reception.walkInBody')}
                    </Typography>
                  }
                />
              )}
              {todayItems.length > 0 && (
                <Box>
                  {todayItems.map((b) => (
                    <DashboardBookingRow key={b.id} booking={b} />
                  ))}
                </Box>
              )}
            </WorkSection>
          </DashboardColumns>

          {myHospitalId && (
            <WorkSection
              title={t('hospitalBookings.dashboards.reception.doctorsTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/slots">
                  {t('hospitalBookings.dashboards.reception.viewAll')}
                </DashboardViewAll>
              }
            >
              <DoctorsAvailability
                doctors={doctorsFromSlots(freeSlots.data?.items ?? [])}
                slots={freeSlots.data?.items ?? []}
                loading={freeSlots.isPending}
                language={language}
              />
            </WorkSection>
          )}
        </Stack>
      )}
    </Box>
  );
}

interface DoctorAvailability {
  doctor: DoctorSummary;
  nextSlot: ScheduleSlotResponse | null;
  freeCount: number;
}

/** Her hospital's active doctors with their nearest free slot, those with a free slot first. */
export function buildDoctorAvailability(doctors: DoctorSummary[], slots: ScheduleSlotResponse[]): DoctorAvailability[] {
  const byDoctor = new Map<string, ScheduleSlotResponse[]>();
  for (const slot of slots) {
    if (slot.status !== 'Available') continue;
    byDoctor.set(slot.doctorUserId, [...(byDoctor.get(slot.doctorUserId) ?? []), slot]);
  }
  return doctors
    .map((doctor) => {
      const mine = (byDoctor.get(doctor.userId) ?? []).sort((a, b) => Date.parse(a.startAtUtc) - Date.parse(b.startAtUtc));
      return { doctor, nextSlot: mine[0] ?? null, freeCount: mine.length };
    })
    .sort((a, b) => {
      if (a.nextSlot && b.nextSlot) return Date.parse(a.nextSlot.startAtUtc) - Date.parse(b.nextSlot.startAtUtc);
      if (a.nextSlot) return -1;
      if (b.nextSlot) return 1;
      return a.doctor.fullName.localeCompare(b.doctor.fullName);
    });
}

function DoctorsAvailability({
  doctors,
  slots,
  loading,
  language,
}: {
  doctors: DoctorSummary[];
  slots: ScheduleSlotResponse[];
  loading: boolean;
  language: 'ar' | 'en';
}) {
  const { t } = useTranslation();
  const rows = useMemo(() => buildDoctorAvailability(doctors, slots), [doctors, slots]);
  if (loading) return <LoadingState minHeight={80} />;
  if (rows.length === 0) return <DashboardEmpty text={t('hospitalBookings.dashboards.reception.doctorsEmpty')} />;
  return (
    <Box
      component="ul"
      data-testid="reception-doctors"
      sx={{ listStyle: 'none', m: 0, p: 0, display: 'grid', gridTemplateColumns: { xs: '1fr', lg: 'repeat(2, minmax(0, 1fr))' }, columnGap: 4 }}
    >
      {rows.map(({ doctor, nextSlot, freeCount }) => (
        <Stack
          component="li"
          key={doctor.userId}
          direction="row"
          spacing={1.5}
          sx={{ py: 1.25, alignItems: 'center', borderBottom: '1px solid', borderColor: 'surface.line2' }}
        >
          <Box aria-hidden sx={{ display: 'grid', placeItems: 'center', width: 16 }}>
            <StatusIndicator tone={nextSlot ? 'success' : 'neutral'} shape={nextSlot ? 'dot' : 'square'} />
          </Box>
          <Box sx={{ flex: 1, minWidth: 0 }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>
              {doctorDisplayName(doctor.fullName, language)}
            </Typography>
            <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
              <span>{doctor.specialty ?? '—'}</span>
              {doctor.consultationFee !== null && <Box component="span" sx={numericSx}>{formatFee(doctor.consultationFee, language)}</Box>}
            </Typography>
          </Box>
          <Stack sx={{ alignItems: 'flex-end', gap: 0.5, textAlign: 'end' }}>
            {nextSlot ? (
              <>
                <Typography variant="body2" sx={{ ...numericSx, fontWeight: 600 }}>
                  {t('hospitalBookings.dashboards.reception.nextSlot', {
                    time: formatDateTime(nextSlot.startAtUtc, language, EGYPT_TIME_ZONE),
                  })}
                </Typography>
                <StatusBadge tone="success" indicator="none" label={t('hospitalBookings.dashboards.reception.freeSlots', { count: freeCount })} />
              </>
            ) : (
              <StatusBadge tone="neutral" indicator="none" label={t('hospitalBookings.dashboards.reception.noFreeSlots')} />
            )}
          </Stack>
        </Stack>
      ))}
    </Box>
  );
}
