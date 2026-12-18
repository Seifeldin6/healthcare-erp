import type { ReactNode } from 'react';
import {
  Box,
  Button,
  Link as MuiLink,
  Stack,
  Typography,
} from '@mui/material';
import AssignmentOutlined from '@mui/icons-material/AssignmentOutlined';
import BusinessOutlined from '@mui/icons-material/BusinessOutlined';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import GroupsOutlined from '@mui/icons-material/GroupsOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import CalendarMonthOutlined from '@mui/icons-material/CalendarMonthOutlined';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useQuery } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatCard } from '@/shared/components/StatCard';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { tenantPaymentApi, tenantPaymentKeys } from '@/features/admin/api/tenantPaymentApi';
import { tenantStaffApi, tenantStaffKeys } from '@/features/admin/api/tenantStaffApi';
import { bookingsApi } from '../api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '../api/directoryApi';
import type { BookingResponse, HospitalCenterResponse } from '../api/types';
import { BookingStatusChip } from './BookingsPage';
import type { Tone } from '@/features/consultation/components/detailUi';
import { TimeTile } from '@/shared/components/TimeTile';
import { numericSx, tokens } from '@/shared/theme/theme';
import { WorkSection } from '../components/WorkSection';

/** Egypt is the product's market — times are entered and shown in Cairo, posted as UTC (spec §1). */
export const EGYPT_TIME_ZONE = 'Africa/Cairo';

/**
 * Cairo wall time → UTC. Same algorithm as `wallTimeToUtc` in
 * `features/consultation/utils/slots.ts` (Intl offset, two passes so
 * it converges across a DST transition) — copied here so the
 * dashboards do not pull the consultation WeeklySchedule component
 * in (same precedent as SlotsPage's local copy).
 */
function timeZoneOffsetMs(timeZone: string, date: Date): number {
  const dtf = new Intl.DateTimeFormat('en-US', {
    timeZone,
    hour12: false,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
  const parts = dtf.formatToParts(date);
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
  const hour = get('hour') === 24 ? 0 : get('hour');
  const asUtc = Date.UTC(get('year'), get('month') - 1, get('day'), hour, get('minute'), get('second'));
  return asUtc - date.getTime();
}

function cairoWallToUtc(
  year: number,
  month: number,
  day: number,
  hour: number,
  minute: number,
): Date {
  const wallAsUtc = Date.UTC(year, month - 1, day, hour, minute);
  let utcMs = wallAsUtc - timeZoneOffsetMs(EGYPT_TIME_ZONE, new Date(wallAsUtc));
  utcMs = wallAsUtc - timeZoneOffsetMs(EGYPT_TIME_ZONE, new Date(utcMs));
  return new Date(utcMs);
}

/**
 * UTC bounds of "today" in Cairo (`scheduledStartUtc >= from` and
 * `<= to`, spec §6.2), for the dashboards' today queries. `to` is the
 * last millisecond of the Cairo day (start of the next Cairo day
 * minus 1 ms), so a booking at 23:59 still counts and a booking at
 * next-day 00:00 does not. The bounds are computed from the `now`
 * passed in so tests can pin them.
 */
export function cairoTodayBounds(now: Date = new Date()): { from: string; to: string } {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone: EGYPT_TIME_ZONE,
    year: 'numeric',
    month: 'numeric',
    day: 'numeric',
  }).formatToParts(now);
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
  const year = get('year');
  const month = get('month');
  const day = get('day');
  const start = cairoWallToUtc(year, month, day, 0, 0);
  const nextDay = new Date(Date.UTC(year, month - 1, day) + 24 * 60 * 60 * 1000);
  const nextStart = cairoWallToUtc(
    nextDay.getUTCFullYear(),
    nextDay.getUTCMonth() + 1,
    nextDay.getUTCDate(),
    0,
    0,
  );
  return { from: start.toISOString(), to: new Date(nextStart.getTime() - 1).toISOString() };
}

/**
 * Surface the server message + code when a dashboard query fails
 * (e.g. `FORBIDDEN` / `RESOURCE_NOT_FOUND`), instead of only the
 * generic error title — same pattern as DoctorHistoryPage (spec A20).
 */
export function apiErrorDescription(error: unknown): string | undefined {
  if (error instanceof ApiError) {
    return error.code ? `${error.code} — ${error.message}` : error.message;
  }
  return undefined;
}

/**
 * Stat tile — the consultant dashboard's `StatCard` (DashboardPage):
 * icon + label on top, big value below, the whole tile links to the
 * page where those rows live. Shared by the three role dashboards so
 * they stay visually identical.
 */
export function DashboardStatCard({
  icon,
  label,
  value,
  tone,
  to,
}: {
  icon: ReactNode;
  label: string;
  value: number;
  tone: Tone;
  to: string;
}) {
  return <StatCard testId="stat-card" icon={icon} label={label} value={value} tone={tone} to={to} />;
}

/**
 * The dashboards' figures as one readout strip in the faceplate: cells
 * separated by hairlines (StatCard draws the inline-start rule), 2 per
 * row on phones, all in one row from md.
 */
export function DashboardStatStrip({ children, columns }: { children: ReactNode; columns: number }) {
  return (
    <Box
      sx={{
        display: 'grid',
        gridTemplateColumns: { xs: 'repeat(2, minmax(0, 1fr))', md: `repeat(${columns}, minmax(0, 1fr))` },
        mt: 1.5,
        mx: { xs: 0, md: '-16px' },
      }}
    >
      {children}
    </Box>
  );
}

/** Today's date and time in Cairo, set beside the dashboard title. */
export function DashboardDate({ language }: { language: 'ar' | 'en' }) {
  return (
    <Box
      component="span"
      sx={{ ...numericSx, display: 'inline-flex', alignItems: 'center', gap: 0.75, fontSize: 13, color: 'text.secondary', '& svg': { fontSize: 17, color: 'text.disabled' } }}
    >
      <CalendarMonthOutlined aria-hidden />
      {formatDateTime(new Date().toISOString(), language, EGYPT_TIME_ZONE)}
    </Box>
  );
}

/** A "view all" link for a dashboard section heading. */
export function DashboardViewAll({ to, children }: { to: string; children: ReactNode }) {
  return (
    <MuiLink component={RouterLink} to={to} variant="body2" sx={{ fontWeight: 600 }}>
      {children}
    </MuiLink>
  );
}

/**
 * One booking row for the dashboard lists: booking number (links to
 * the detail page), patient + doctor, hospital — department, Cairo
 * start time, status chip. Shared by the tenant and reception
 * dashboards. The caller owns the order — the "today" lists pass the
 * rows through in server order (spec A15: `scheduledStartUtc` asc,
 * then priority desc), never re-sorted here.
 */
export function DashboardBookingRow({ booking }: { booking: BookingResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'center',
        flexWrap: { xs: 'wrap', sm: 'nowrap' },
        gap: 1.75,
        py: 1.25,
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 0 },
      }}
    >
      <TimeTile iso={booking.scheduledStartUtc} language={language} timeZone={EGYPT_TIME_ZONE} />
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <MuiLink
          component={RouterLink}
          to={`/app/hospital-bookings/bookings/${booking.id}`}
          sx={{ ...numericSx, fontWeight: 600, fontSize: 14, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
        >
          <Box component="span" dir="ltr">{booking.bookingNumber}</Box>
        </MuiLink>
        <Typography variant="body2" sx={{ mt: 0.25, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
          <span>{booking.patientName ?? t('hospitalBookings.list.patientId', { id: shortId(booking.patientId) })}</span>
          <Box component="span" sx={{ color: 'text.secondary' }}>{booking.doctorName}</Box>
        </Typography>
        <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
          <span>{booking.departmentName ? `${booking.hospitalName} — ${booking.departmentName}` : booking.hospitalName}</span>
          <Box component="span" sx={numericSx}>{formatDateTime(booking.scheduledStartUtc, language, EGYPT_TIME_ZONE)}</Box>
        </Typography>
      </Box>
      <BookingStatusChip status={booking.status} />
    </Box>
  );
}

/** Empty-list note inside a dashboard section (optionally with the next action). */
export function DashboardEmpty({ text, action }: { text: string; action?: ReactNode }) {
  return (
    <Stack sx={{ alignItems: 'flex-start', gap: 1, py: 2 }}>
      <Typography variant="body2" sx={{ color: 'text.secondary' }}>{text}</Typography>
      {action}
    </Stack>
  );
}

/** Two dashboard sections side by side from md, stacked on phones. */
export function DashboardColumns({ children }: { children: ReactNode }) {
  return (
    <Box
      sx={{
        display: 'grid',
        gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))' },
        columnGap: 4,
        rowGap: tokens.sectionGap,
      }}
    >
      {children}
    </Box>
  );
}

const TODAY_PAGE_SIZE = 100;
const RECENT_PAGE_SIZE = 50;
const RECENT_SHOWN = 5;

/**
 * TenantAdmin dashboard — the tenant's hospitals, staff, today's
 * bookings and pending refunds (spec §4.1, §6.2, §9).
 *
 * Scoping (spec A8 — the read endpoints have NO tenant scoping, so
 * the dashboard filters client-side and never claims the server
 * scoped it):
 * - "My hospitals" = `GET /hospitals` rows whose `tenantId` equals
 *   the session tenant claim (hospitals with `tenantId: null` —
 *   SuperAdmin-created without a tenant — are nobody's).
 * - Today's bookings = `GET /bookings` for today (one page of 100 —
 *   a full day's bookings across all tenants), kept only when the
 *   booking's `hospitalCenterId` is one of my hospitals. The count
 *   is the filtered length, NOT the server `totalCount` (that counts
 *   every tenant). The "next few" keep the server order (A15).
 * - Staff = `GET /api/tenant/staff?isActive=true` — the server DOES
 *   scope this one to the caller's tenant; `totalCount` is the active
 *   staff count (pageSize 1 — count only, no rows needed).
 * - Pending refunds = `GET /api/tenant/payments` with
 *   `statusFilter: 'RefundPending'` — server-scoped to the tenant and
 *   to `ReferenceModule == "HospitalBookings"`; `totalCount` is the
 *   count. Only `RefundPending` is counted here, not the default
 *   queue (which also includes `RequiresManualReview`).
 * - Recent bookings = `GET /bookings` (latest page, 50 rows),
 *   filtered to my hospitals and sorted client-side by `bookedAtUtc`
 *   desc — this is a "latest" view, not a queue, so the A15 server
 *   order does not apply to it.
 */
export function TenantDashboardPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const tenantId = useAuthStore((s) => s.user?.tenantId);
  const { from, to } = cairoTodayBounds();

  const hospitals = useQuery({
    queryKey: [...hospitalBookingsKeys.hospitals(), 'tenant-dashboard'],
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
    enabled: Boolean(tenantId),
  });
  const staff = useQuery({
    queryKey: [...tenantStaffKeys.list, { isActive: true, pageNumber: 1, pageSize: 1 }],
    queryFn: () => tenantStaffApi.listTenantStaff({ isActive: true, pageNumber: 1, pageSize: 1 }),
    enabled: Boolean(tenantId),
  });
  const payments = useQuery({
    queryKey: tenantPaymentKeys.list({ status: 'RefundPending', pageNumber: 1, pageSize: 1 }),
    queryFn: () => tenantPaymentApi.listPayments({ statusFilter: 'RefundPending', pageNumber: 1, pageSize: 1 }),
    enabled: Boolean(tenantId),
  });
  const todayBookings = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'tenant-today', from, to],
    queryFn: () => bookingsApi.listBookings({ from, to, pageNumber: 1, pageSize: TODAY_PAGE_SIZE }),
    enabled: Boolean(tenantId),
  });
  const recentBookings = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), 'tenant-recent'],
    queryFn: () => bookingsApi.listBookings({ pageNumber: 1, pageSize: RECENT_PAGE_SIZE }),
    enabled: Boolean(tenantId),
  });

  const isLoading =
    hospitals.isPending || staff.isPending || payments.isPending || todayBookings.isPending || recentBookings.isPending;
  const isError =
    hospitals.isError || staff.isError || payments.isError || todayBookings.isError || recentBookings.isError;
  const refetchAll = () => {
    void hospitals.refetch();
    void staff.refetch();
    void payments.refetch();
    void todayBookings.refetch();
    void recentBookings.refetch();
  };

  const myHospitals: HospitalCenterResponse[] = (hospitals.data?.items ?? []).filter(
    (h) => h.tenantId !== null && h.tenantId === tenantId,
  );
  const myHospitalIds = new Set(myHospitals.map((h) => h.id));
  const todayMine = (todayBookings.data?.items ?? []).filter((b) => myHospitalIds.has(b.hospitalCenterId));
  const recentMine = (recentBookings.data?.items ?? [])
    .filter((b) => myHospitalIds.has(b.hospitalCenterId))
    .sort((a, b) => b.bookedAtUtc.localeCompare(a.bookedAtUtc))
    .slice(0, RECENT_SHOWN);

  if (!tenantId) {
    return (
      <Box>
        <PageHeader
          title={t('hospitalBookings.dashboards.tenant.title')}
          subtitle={t('hospitalBookings.dashboards.tenant.subtitle')}
        />
        <Typography variant="body1">{t('hospitalBookings.dashboards.tenant.noTenant')}</Typography>
      </Box>
    );
  }

  const ready = !isLoading && !isError;

  return (
    <Box>
      <PageHeader
        title={t('hospitalBookings.dashboards.tenant.title')}
        subtitle={t('hospitalBookings.dashboards.tenant.subtitle')}
        titleAdornment={<DashboardDate language={language} />}
        instrument={
          ready ? (
            <DashboardStatStrip columns={4}>
              <DashboardStatCard
                icon={<BusinessOutlined />} tone="primary" to="/app/hospital-bookings/hospitals"
                label={t('hospitalBookings.dashboards.tenant.hospitals')} value={myHospitals.length}
              />
              <DashboardStatCard
                icon={<GroupsOutlined />} tone="info" to="/app/tenant/staff"
                label={t('hospitalBookings.dashboards.tenant.activeStaff')} value={staff.data?.totalCount ?? 0}
              />
              <DashboardStatCard
                icon={<EventAvailableOutlined />} tone="success" to="/app/hospital-bookings/bookings"
                label={t('hospitalBookings.dashboards.tenant.todayBookings')} value={todayMine.length}
              />
              <DashboardStatCard
                icon={<PaymentsOutlined />} tone="warning" to="/app/tenant/payments"
                label={t('hospitalBookings.dashboards.tenant.pendingRefunds')} value={payments.data?.totalCount ?? 0}
              />
            </DashboardStatStrip>
          ) : undefined
        }
      />

      {isLoading && <LoadingState minHeight={220} />}
      {isError && (
        <ErrorState
          description={apiErrorDescription(
            hospitals.error ?? staff.error ?? payments.error ?? todayBookings.error ?? recentBookings.error,
          )}
          onRetry={refetchAll}
        />
      )}

      {ready && (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <DashboardColumns>
            <WorkSection
              title={t('hospitalBookings.dashboards.tenant.myHospitals')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/hospitals">
                  {t('hospitalBookings.dashboards.tenant.viewAll')}
                </DashboardViewAll>
              }
            >
              {myHospitals.length === 0 && (
                <DashboardEmpty
                  text={t('hospitalBookings.dashboards.tenant.hospitalsEmpty')}
                  action={
                    <Button component={RouterLink} to="/app/hospital-bookings/hospitals" variant="outlined" size="small">
                      {t('hospitalBookings.dashboards.tenant.viewAll')}
                    </Button>
                  }
                />
              )}
              {myHospitals.length > 0 && (
                <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
                  {myHospitals.map((h) => (
                    <Box
                      component="li"
                      key={h.id}
                      sx={{ py: 1.25, borderBottom: '1px solid', borderColor: 'surface.line2', '&:last-of-type': { borderBottom: 0 } }}
                    >
                      <Typography variant="body1" sx={{ fontWeight: 600 }}>{h.name}</Typography>
                      <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
                        <span>{t(`hospitalBookings.directory.types.${h.centerType}`)}</span>
                        {h.departments.length > 0 && (
                          <span>{t('hospitalBookings.dashboards.tenant.departments', { count: h.departments.length })}</span>
                        )}
                        {h.address && <span>{h.address}</span>}
                      </Typography>
                    </Box>
                  ))}
                </Box>
              )}
            </WorkSection>
            <WorkSection
              title={t('hospitalBookings.dashboards.tenant.todayTitle')}
              action={
                <DashboardViewAll to="/app/hospital-bookings/bookings">
                  {t('hospitalBookings.dashboards.tenant.viewAll')}
                </DashboardViewAll>
              }
            >
              {todayMine.length === 0 && (
                <DashboardEmpty text={t('hospitalBookings.dashboards.tenant.todayEmpty')} />
              )}
              {todayMine.length > 0 && (
                <Box>
                  {todayMine.slice(0, RECENT_SHOWN).map((b) => (
                    <DashboardBookingRow key={b.id} booking={b} />
                  ))}
                </Box>
              )}
            </WorkSection>
          </DashboardColumns>

          <WorkSection
            title={t('hospitalBookings.dashboards.tenant.recentTitle')}
            action={
              <DashboardViewAll to="/app/hospital-bookings/bookings">
                {t('hospitalBookings.dashboards.tenant.viewAll')}
              </DashboardViewAll>
            }
          >
            {recentMine.length === 0 && (
              <DashboardEmpty text={t('hospitalBookings.dashboards.tenant.recentEmpty')} />
            )}
            {recentMine.length > 0 && (
              <Box>
                {recentMine.map((b) => (
                  <DashboardBookingRow key={b.id} booking={b} />
                ))}
              </Box>
            )}
            <Box sx={{ display: 'flex', gap: 1, mt: 1.5 }}>
              <Button component={RouterLink} to="/app/hospital-bookings/bookings" variant="outlined" startIcon={<AssignmentOutlined />}>
                {t('hospitalBookings.dashboards.tenant.viewAllBookings')}
              </Button>
            </Box>
          </WorkSection>
        </Stack>
      )}
    </Box>
  );
}
