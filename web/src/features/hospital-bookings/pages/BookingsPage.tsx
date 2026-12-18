import { useEffect, useMemo, useState } from 'react';
import {
  Autocomplete,
  MenuItem,
  Tab,
  Tabs,
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Link as MuiLink,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useMutation, useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterSelect } from '@/shared/components/FilterSelect';
import FlagOutlined from '@mui/icons-material/FlagOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import { PageHeader } from '@/shared/components/PageHeader';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useAuthStore } from '@/app/store/authStore';
import { useToast } from '@/shared/components/toastContext';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatFee, formatMoney, shortId } from '@/shared/utils/format';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { billingApi, billingKeys, type PriceQuoteQuery } from '@/features/billing/api/billingApi';
import { frontDeskApi } from '@/features/front-desk/api/frontDeskApi';
import { saveBlob } from '@/features/reports/api/reportsApi';
import PrintOutlined from '@mui/icons-material/PrintOutlined';
import { bookingsApi, deskOpsKeys } from '../api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '../api/directoryApi';
import { firstTenantHospital, tenantHospitals } from '../api/hospitalScope';
import { useTenantStaff } from '@/features/admin/hooks/useTenantStaff';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import { PersonCell } from '@/shared/components/PersonCell';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import { FormDialogHeader, FormDialogNote, FormSectionRow } from '@/shared/components/FormDialogParts';
import { patientKeys, patientRegistryApi, type PatientRegistryCard } from '@/features/patients/api/patientRegistryApi';
import type {
  BookingListQuery,
  BookingPaymentStatus,
  BookingPriority,
  BookingResponse,
  BookingStatus,
  BookingType,
  HospitalCenterResponse,
  ScheduleSlotResponse,
  WalkInBookingRequest,
  WalkInPaymentMethod,
} from '../api/types';

const PAGE_SIZE = 20;

/**
 * Live updates for the Doctor (Adel, 2026-12-09: Reception's changes
 * must show up on the Doctor's already-open pages without a manual
 * refresh). Only the Doctor's bookings list refetches on this
 * interval — Reception makes the change herself, and the merged
 * "all my hospitals" query is TenantAdmin/Reception only, so it
 * never polls.
 */
const DOCTOR_LIVE_REFETCH_MS = 30_000;

/**
 * The status filter chips: exactly the backend `BookingStatus` enum.
 * `InProgress` is a frontend-only label (there is no start-visit
 * endpoint), so filtering by it would be a 400 — it is not offered.
 */
const BOOKING_STATUSES: BookingStatus[] = [
  'PendingPayment',
  'Confirmed',
  'CheckedIn',
  'Completed',
  'Cancelled',
  'NoShow',
];

const BOOKING_TYPES: BookingType[] = ['Online', 'WalkIn'];

/** Backend `BookingPaymentStatus` (the `paymentStatus` filter of `GET /bookings`, exact match). */
const PAYMENT_STATUSES: BookingPaymentStatus[] = ['Paid', 'Pending', 'RefundPending', 'Refunded', 'RefundedAtDesk'];

/**
 * Status → tone + shape. The shape carries the meaning on its own
 * (colour-blind safe); red is kept for nothing here — a no-show is a
 * caution, not an alarm.
 */
const STATUS_LOOK: Record<BookingStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  PendingPayment: { tone: 'warning', shape: 'diamond' },
  Confirmed: { tone: 'info', shape: 'ring' },
  CheckedIn: { tone: 'info', shape: 'dot' },
  InProgress: { tone: 'info', shape: 'dot' },
  Completed: { tone: 'success', shape: 'dot' },
  Cancelled: { tone: 'neutral', shape: 'square' },
  NoShow: { tone: 'warning', shape: 'square' },
};

const PAYMENT_LOOK: Record<BookingPaymentStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  Paid: { tone: 'success', shape: 'dot' },
  Pending: { tone: 'warning', shape: 'diamond' },
  RefundPending: { tone: 'warning', shape: 'ring' },
  Refunded: { tone: 'neutral', shape: 'square' },
  RefundedAtDesk: { tone: 'neutral', shape: 'square' },
};

/** Booking status as a shape-coded badge — shared with the detail page and dashboards. */
export function BookingStatusChip({ status }: { status: BookingStatus }) {
  const { t } = useTranslation();
  const look = STATUS_LOOK[status] ?? { tone: 'neutral' as const, shape: 'dot' as const };
  return (
    <span data-testid={`booking-status-${status}`}>
      <StatusBadge tone={look.tone} indicator={look.shape} label={t(`hospitalBookings.status.${status}`)} />
    </span>
  );
}

/** Payment status as a shape-coded badge. */
export function PaymentStatusBadge({ status }: { status: BookingPaymentStatus }) {
  const { t } = useTranslation();
  const look = PAYMENT_LOOK[status] ?? { tone: 'neutral' as const, shape: 'dot' as const };
  return (
    <span data-testid={`payment-status-${status}`}>
      <StatusBadge tone={look.tone} indicator={look.shape} label={t(`hospitalBookings.paymentStatus.${status}`)} />
    </span>
  );
}

type StatusFilter = BookingStatus | 'all';
type TypeFilter = BookingType | 'all';
type PaymentFilter = BookingPaymentStatus | 'all';

/** URL-synced filters (`?status=Confirmed&payment=RefundPending…`). Paging stays local state. */
const FILTER_DEFAULTS = {
  from: '',
  to: '',
  hospital: 'all',
  doctor: '',
  type: 'all',
  status: 'all',
  payment: 'all',
};

function oneOf<T extends string>(value: string, allowed: readonly T[]): T | 'all' {
  return (allowed as readonly string[]).includes(value) ? (value as T) : 'all';
}

/** Backend `HospitalFrontDeskWrite` (walk-in, follow-up eligibility) = TenantAdmin, Reception — no SuperAdmin. */
const FRONT_DESK_ROLES = ['TenantAdmin', 'Reception'];

/**
 * Bookings list — spec §6.2 + walk-in creation (§6.1).
 *
 * The backend owns the order (`scheduledStartUtc` asc, then priority
 * desc, then `bookedAtUtc` asc — spec A15): the table has NO sortable
 * column and NO default sort, so the rows stay in server order. The
 * filters map 1:1 to the §6.2 query params; a Doctor has NO
 * hospital or doctor filter control — his list is forced to self
 * (`doctorUserId` = session id) and pinned to his first tenant
 * hospital by state, so a control he cannot change would be clutter
 * (Adel, 2026-12-09: filters must be logical and few). The hospital filter is
 * scoped for EVERY role that can reach this page (TenantAdmin,
 * Reception, Doctor — the route is those three roles only): the
 * directory endpoint returns every tenant's hospitals, so the page
 * only ever shows the caller's own tenant's hospitals
 * (hospitalScope.ts, fail-closed on a null tenantId) and there is no
 * "all tenants" option anywhere. The backend does NOT scope
 * `GET /bookings` by tenant for TenantAdmin/Reception, so the list
 * query must never run without a hospital of the caller's tenant:
 * exactly one hospital → pinned to it; several → "all my hospitals"
 * (the default), which fetches every page of each of his hospitals
 * (pageSize 100, the ReportsPage precedent) and merges the rows
 * client-side in server order (`scheduledStartUtc` asc, priority
 * desc, `bookedAtUtc` asc — spec A15), with client-side pagination.
 * Omitting the id and filtering client-side was rejected: it would
 * pull every tenant's bookings across the wire. The list query stays
 * disabled until the directory resolves (no unfiltered first fetch
 * while it loads); a tenant with no hospitals makes no bookings call
 * at all and shows the no-tenant note. A Doctor is the one exception
 * to the pinning: his list stays forced to self (the backend does
 * the same when no `doctorUserId` is sent) and his default stays the
 * first tenant hospital — no "all my hospitals" for him.
 *
 * Reception's doctor filter is a dropdown, not a free-text id
 * input: its doctors come from the Available slots of the selected
 * hospital (`GET /schedules/slots`, which any authenticated role may
 * call — the staff list is TenantAdmin-only and Reception gets 403
 * there). Only doctors with a future Available slot appear, so a
 * doctor whose slots are all booked or past cannot be picked here.
 * TenantAdmin's doctor filter is likewise a dropdown, from the staff
 * list (`GET /api/tenant/staff`, TenantAdmin-only) — no role types a
 * raw doctor id anywhere on this page. A Doctor has no doctor filter
 * control at all — the query always carries his id (the backend
 * forces it anyway).
 *
 * Walk-in is front-desk only (`HospitalFrontDeskWrite` = TenantAdmin,
 * Reception — SuperAdmin and Doctor cannot create walk-ins) and is
 * refused while the module is read-only, so the button is disabled
 * then. The dialog offers the slot path (an Available slot from §4.7)
 * and the ad-hoc path (free time window, no slot row). The patient
 * field takes a patient PROFILE id. The fee is validated client-side
 * (`fee >= 0`, the backend validator answers 400 `INVALID_AMOUNT`); a 0
 * fee shows an explicit warning before submit.
 */
export function BookingsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role, isReadOnly, profile } = useAccess();
  const userId = useAuthStore((s) => s.user?.id);
  const sessionTenantId = useAuthStore((s) => s.user?.tenantId);
  const navigate = useNavigate();
  const walkInReadOnly = isReadOnly?.('hospitalBookings') ?? false;

  const { filters, setFilter, setFilters } = useUrlFilters(FILTER_DEFAULTS);
  const from = filters.from;
  const to = filters.to;
  const hospitalId = filters.hospital || 'all';
  const doctorId = filters.doctor;
  const bookingType: TypeFilter = oneOf(filters.type, BOOKING_TYPES);
  const status: StatusFilter = oneOf(filters.status, BOOKING_STATUSES);
  const paymentStatus: PaymentFilter = oneOf(filters.payment, PAYMENT_STATUSES);
  const setFrom = (value: string) => setFilter('from', value);
  const setTo = (value: string) => setFilter('to', value);
  const setHospitalId = (value: string) => setFilter('hospital', value);
  const setDoctorId = (value: string) => setFilter('doctor', value);
  const setBookingType = (value: TypeFilter) => setFilter('type', value);
  const setStatus = (value: StatusFilter) => setFilter('status', value);
  const setPaymentStatus = (value: PaymentFilter) => setFilter('payment', value);
  const [pageNumber, setPageNumber] = useState(1);
  const [walkInOpen, setWalkInOpen] = useState(false);

  const isDoctor = role === 'Doctor';
  const isReception = role === 'Reception';
  const isTenantAdmin = role === 'TenantAdmin';
  // Every role that can reach this page (TenantAdmin, Reception,
  // Doctor) only ever sees their own tenant's hospitals — the
  // directory endpoint has no tenant filter.
  const isScoped = isDoctor || isReception || isTenantAdmin;
  const canWalkIn = role !== null && FRONT_DESK_ROLES.includes(role);
  // A Doctor always queries their own bookings — the backend would do
  // the same when no doctorUserId param is sent (§6.2).
  const effectiveDoctorId = isDoctor ? (userId ?? undefined) : doctorId.trim() || undefined;

  const hospitals = useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    // The hospital filter needs the whole directory, not the server
    // default first 10 — same pageSize-100 precedent as the tenant
    // settings centers list.
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
  });

  const hospitalList: HospitalCenterResponse[] = hospitals.data?.items ?? [];
  // The directory endpoint has no tenant filter, so scope client-side
  // (hospitalScope.ts, fail-closed on a null tenantId). Every role
  // here is scoped — there is no full-directory view on this page.
  const hospitalOptions = tenantHospitals(hospitalList, sessionTenantId);
  const myHospitalIds = hospitalOptions.map((h) => h.id);

  // Scoped default: once the directory loads, a Doctor pins to the
  // first hospital of his tenant (unchanged); Reception/TenantAdmin
  // pin to it when it is the only one, and keep 'all' — "all MY
  // hospitals" — when there are several. A tenant with no hospitals
  // leaves hospitalId at 'all' and the list stays unfetched (see
  // listReady below).
  useEffect(() => {
    if (!isScoped || !hospitals.isSuccess) return;
    if (hospitalId !== 'all') return;
    if (hospitalOptions.length === 1) {
      const only = hospitalOptions[0];
      if (only) setHospitalId(only.id);
    } else if (isDoctor && hospitalOptions.length > 1) {
      const first = firstTenantHospital(hospitalList, sessionTenantId);
      if (first) setHospitalId(first.id);
    }
  }, [isScoped, isDoctor, hospitals.isSuccess, hospitalList, hospitalOptions, sessionTenantId, hospitalId]);

  // "All my hospitals" is a real selection (not "unscoped"): the
  // endpoint takes a single hospitalCenterId, so it resolves to one
  // merged fetch per hospital below. A Doctor never gets it — his
  // default stays the first hospital.
  const isMultiHospital =
    !isDoctor && hospitalId === 'all' && hospitalOptions.length > 1;
  // The list must never query unscoped: a Doctor is safe from mount
  // (the backend forces doctorUserId to self), every other role
  // waits until the directory resolves to at least one tenant
  // hospital AND the default has settled — with exactly one hospital
  // the pin effect runs one render after the directory loads, and a
  // query in that gap would carry no hospitalCenterId. With several
  // hospitals 'all' IS the settled default. While the directory is
  // still loading the page shows the loading state; once it loads
  // with no tenant hospitals the query stays disabled and the
  // no-tenant note shows instead of the table.
  const listReady =
    isDoctor ||
    (hospitals.isSuccess &&
      hospitalOptions.length > 0 &&
      (hospitalOptions.length > 1 || hospitalId !== 'all'));
  const scopedUnscoped =
    !isDoctor && hospitals.isSuccess && hospitalOptions.length === 0;

  const query: BookingListQuery = {
    pageNumber,
    pageSize: PAGE_SIZE,
    from: from ? `${from}T00:00:00.000Z` : undefined,
    to: to ? `${to}T23:59:59.999Z` : undefined,
    hospitalCenterId: hospitalId === 'all' ? undefined : hospitalId,
    doctorUserId: effectiveDoctorId,
    bookingType: bookingType === 'all' ? undefined : bookingType,
    status: status === 'all' ? undefined : status,
    paymentStatus: paymentStatus === 'all' ? undefined : paymentStatus,
  };

  // One hospital (or a picked one): the normal server-paginated
  // query. For a Doctor with no tenant hospitals hospitalId stays
  // 'all' and no hospitalCenterId is sent — safe, his bookings stay
  // forced to self. The Doctor's list refetches every
  // DOCTOR_LIVE_REFETCH_MS so Reception's reschedule/swap/check-in/
  // no-show shows up live; the merged query below is
  // TenantAdmin/Reception only and never polls.
  const singleList = useQuery({
    queryKey: [...hospitalBookingsKeys.bookings(), query],
    queryFn: () => bookingsApi.listBookings(query),
    enabled: listReady && !isMultiHospital,
    refetchInterval: isDoctor ? DOCTOR_LIVE_REFETCH_MS : false,
  });

  // "All my hospitals": one fetch-all-pages call per hospital, merged
  // and sorted in server order, with client-side pagination (the
  // ReportsPage precedent — the endpoint takes a single
  // hospitalCenterId, so there is no server-side "all my hospitals").
  const mergedList = useQuery({
    queryKey: [
      ...hospitalBookingsKeys.bookings(),
      'all-hospitals',
      { ...query, pageNumber: undefined, pageSize: undefined },
      myHospitalIds,
    ],
    queryFn: async (): Promise<BookingResponse[]> => {
      const rows: BookingResponse[] = [];
      for (const hospitalCenterId of myHospitalIds) {
        rows.push(
          ...(await fetchAllBookings({ ...query, hospitalCenterId })),
        );
      }
      rows.sort(compareBookings);
      return rows;
    },
    enabled: listReady && isMultiHospital,
  });

  const activeList = isMultiHospital ? mergedList : singleList;
  const mergedRows: BookingResponse[] = mergedList.data ?? [];
  const items: BookingResponse[] = isMultiHospital
    ? mergedRows.slice((pageNumber - 1) * PAGE_SIZE, pageNumber * PAGE_SIZE)
    : (singleList.data?.items ?? []);
  const totalCount = isMultiHospital
    ? mergedRows.length
    : (singleList.data?.totalCount ?? 0);
  const totalPages = isMultiHospital
    ? Math.ceil(mergedRows.length / PAGE_SIZE)
    : (singleList.data?.totalPages ?? 0);
  const displayPage = isMultiHospital
    ? pageNumber
    : (singleList.data?.pageNumber ?? pageNumber);
  const hasNext = displayPage < totalPages;
  const hasPrev = displayPage > 1;

  // A Doctor's bookings page is his own: same name source as the
  // Slots page — his rows carry the doctorName he typed at slot
  // creation; the session has no display name. With no bookings yet
  // there is no name to show and the title falls back to "حجوزاتي"
  // (Adel, 2026-12-09).
  const doctorDisplayName = isDoctor
    ? (items.find((b) => b.doctorName.trim() !== '')?.doctorName ?? null)
    : null;
  // Known patients for the walk-in picker, from the bookings
  // already loaded on this page (scoped to the role by the list).
  const knownPatients = useMemo(() => knownPatientsFromBookings(items), [items]);
  const bookingsTitle = isDoctor
    ? doctorDisplayName
      ? t('hospitalBookings.bookings.myTitleNamed', { name: doctorDisplayName })
      : t('hospitalBookings.bookings.myTitle')
    : t('hospitalBookings.bookings.title');

  // Reception's doctor filter comes from the Available slots of the
  // selected hospital(s) — the staff list is TenantAdmin-only, so
  // this is the only Reception-readable doctor source. Only doctors
  // with a future Available slot appear (slots endpoint §4.7). With
  // "all my hospitals" one slots query runs per hospital and the
  // doctors merge — never an unfiltered slots call across tenants.
  const receptionSlotHospitalIds: string[] = !isReception
    ? []
    : isMultiHospital
      ? myHospitalIds
      : hospitalId === 'all'
        ? []
        : [hospitalId];
  const receptionSlotQueries = useQueries({
    queries: receptionSlotHospitalIds.map((id) => ({
      queryKey: [
        ...hospitalBookingsKeys.slots({ hospitalCenterId: id }),
        'reception-doctor-filter',
      ],
      queryFn: () =>
        directoryApi.listSlots({
          hospitalCenterId: id,
          from: new Date().toISOString(),
          pageSize: 100,
        }),
      enabled: isReception,
    })),
  });
  const receptionDoctors = doctorsFromSlots(
    receptionSlotQueries.flatMap((q) => q.data?.items ?? []),
  );
  const receptionSlotsPending = receptionSlotQueries.some((q) => q.isPending);

  const scopedDefaultHospitalId = () => {
    if (isDoctor) return firstTenantHospital(hospitalList, sessionTenantId)?.id ?? 'all';
    // One hospital → pin it; several → "all my hospitals".
    return hospitalOptions.length === 1
      ? (hospitalOptions[0]?.id ?? 'all')
      : 'all';
  };

  const resetPage = () => setPageNumber(1);
  const clearFilters = () => {
    // One URL write, so the list refetches once with the scoped default
    // hospital (a Doctor stays pinned; several hospitals → "all mine").
    setFilters({ ...FILTER_DEFAULTS, hospital: isScoped ? scopedDefaultHospitalId() : 'all' });
    setPageNumber(1);
  };
  const filtersActive =
    from !== '' || to !== '' || doctorId !== '' || bookingType !== 'all' || status !== 'all' || paymentStatus !== 'all' ||
    (!isDoctor && hospitalId !== (isScoped ? scopedDefaultHospitalId() : 'all'));

  const columns: Column<BookingResponse>[] = [
    {
      id: 'number',
      header: t('hospitalBookings.list.columns.number'),
      nowrap: true,
      render: (b) => (
        <MuiLink
          component={RouterLink}
          to={`/app/hospital-bookings/bookings/${b.id}`}
          aria-label={t('hospitalBookings.list.openBooking', { id: shortId(b.id) })}
          sx={{
            ...numericSx,
            fontWeight: 600,
            textDecoration: 'none',
            '&:hover': { textDecoration: 'underline' },
          }}
        >
          <Box component="span" dir="ltr" sx={ltrIsolateSx}>{b.bookingNumber}</Box>
        </MuiLink>
      ),
    },
    {
      id: 'patient',
      header: t('hospitalBookings.list.columns.patient'),
      nowrap: true,
      render: (b) => (
        <PersonCell name={b.patientName}>{b.patientName ?? t('hospitalBookings.list.patientId', { id: shortId(b.patientId) })}</PersonCell>
      ),
    },
    // A Doctor never sees a doctor column — every row here is his
    // own, so it would repeat his name on every row (Adel, 2026-12-09).
    ...(isDoctor
      ? []
      : [
          {
            id: 'doctor',
            header: t('hospitalBookings.list.columns.doctor'),
            nowrap: true,
            render: (b) => b.doctorName,
          } as Column<BookingResponse>,
        ]),
    {
      id: 'hospital',
      header: t('hospitalBookings.list.columns.hospital'),
      render: (b) => (b.departmentName ? `${b.hospitalName} — ${b.departmentName}` : b.hospitalName),
    },
    {
      id: 'scheduledStart',
      header: t('hospitalBookings.list.columns.scheduledStart'),
      nowrap: true,
      render: (b) => (
        <Box component="span" sx={numericSx}>{formatDateTime(b.scheduledStartUtc, language)}</Box>
      ),
    },
    {
      id: 'type',
      header: t('hospitalBookings.list.columns.type'),
      nowrap: true,
      render: (b) => t(`hospitalBookings.type.${b.bookingType}`),
    },
    {
      id: 'priority',
      header: t('hospitalBookings.list.columns.priority'),
      nowrap: true,
      render: (b) => t(`hospitalBookings.priority.${b.priority}`),
    },
    {
      id: 'status',
      header: t('hospitalBookings.list.columns.status'),
      nowrap: true,
      render: (b) => <BookingStatusChip status={b.status} />,
    },
    {
      id: 'payment',
      header: t('hospitalBookings.detail.fields.paymentStatus'),
      nowrap: true,
      render: (b) => <PaymentStatusBadge status={b.paymentStatus} />,
    },
    {
      id: 'fee',
      header: t('hospitalBookings.list.columns.fee'),
      nowrap: true,
      numeric: true,
      render: (b) => formatFee(b.paidAmount, language),
    },
  ];

  const pagination = activeList.isSuccess && totalPages > 0 && (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || activeList.isFetching}
        onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
      >
        {t('hospitalBookings.list.previous')}
      </Button>
      <Typography
        variant="body2"
        aria-live="polite"
        sx={{ ...numericSx, color: 'text.secondary', fontSize: 13, flex: 1, minWidth: 0, display: 'flex', flexWrap: 'wrap', justifyContent: 'center', columnGap: 2 }}
      >
        <span>{t('hospitalBookings.list.pageOf', { page: displayPage, pages: totalPages })}</span>
        <span>{t('hospitalBookings.list.total', { count: totalCount })}</span>
      </Typography>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasNext || activeList.isFetching}
        onClick={() => setPageNumber((p) => p + 1)}
      >
        {t('hospitalBookings.list.next')}
      </Button>
    </Box>
  );

  return (
    <>
      <PageHeader
        title={bookingsTitle}
        subtitle={t('hospitalBookings.bookings.subtitle')}
        tabs={
          <Tabs
            value={bookingType}
            onChange={(_, v: TypeFilter) => { setBookingType(v); resetPage(); }}
            aria-label={t('hospitalBookings.filters.type')}
          >
            <Tab value="all" label={t('hospitalBookings.filters.all')} data-testid="bookings-type-all" />
            {BOOKING_TYPES.map((bt) => (
              <Tab key={bt} value={bt} label={t(`hospitalBookings.type.${bt}`)} data-testid={`bookings-type-${bt}`} />
            ))}
          </Tabs>
        }
        actions={
          canWalkIn ? (
            <Button
              variant="contained"
              data-testid="walk-in-open"
              disabled={walkInReadOnly}
              title={walkInReadOnly ? t('frontDesk.common.readOnly') : undefined}
              onClick={() => setWalkInOpen(true)}
            >
              {t('hospitalBookings.bookings.walkIn')}
            </Button>
          ) : undefined
        }
      />

      <FilterBar
        sx={{ gap: 1.5 }}
        onClear={clearFilters}
        canClear={filtersActive}
        clearLabel={t('hospitalBookings.filters.clear')}
      >
        <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: { sm: 'flex-start' } }}>
          <TextField
            size="small"
            type="date"
            label={t('hospitalBookings.filters.from')}
            value={from}
            onChange={(e) => { setFrom(e.target.value); resetPage(); }}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { 'data-testid': 'bookings-filter-from' } }}
            sx={{ minWidth: 170 }}
          />
          <TextField
            size="small"
            type="date"
            label={t('hospitalBookings.filters.to')}
            value={to}
            onChange={(e) => { setTo(e.target.value); resetPage(); }}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { 'data-testid': 'bookings-filter-to' } }}
            sx={{ minWidth: 170 }}
          />
          {/* A Doctor never gets a hospital filter — his query stays
              pinned to his first tenant hospital by state (see the
              pin effect above); a scoped role whose tenant has no
              hospital gets none either — Reception's/TenantAdmin's
              list stays unfetched (see listReady). */}
          {!isDoctor && !(isScoped && hospitals.isSuccess && hospitalOptions.length === 0) && (
            <TextField
              size="small"
              select
              label={t('hospitalBookings.filters.hospital')}
              value={hospitalId}
              onChange={(e) => {
                setHospitalId(e.target.value);
                // Reception's doctor list follows the selected hospital.
                if (isReception) setDoctorId('');
                resetPage();
              }}
              slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true, inputProps: { 'data-testid': 'bookings-filter-hospital' } } }}
              sx={{ minWidth: 200 }}
            >
              {/* "All MY hospitals" — only when the tenant has several,
                  never for a Doctor, never all tenants. */}
              {!isDoctor && hospitalOptions.length > 1 && (
                <MenuItem value="all">{t('hospitalBookings.reports.filters.allHospitals')}</MenuItem>
              )}
              {hospitalOptions.map((h) => (
                <MenuItem key={h.id} value={h.id}>{h.name}</MenuItem>
              ))}
            </TextField>
          )}
          {isReception ? (
            <TextField
              size="small"
              select
              label={t('hospitalBookings.filters.doctor')}
              value={doctorId}
              onChange={(e) => { setDoctorId(e.target.value); resetPage(); }}
              disabled={receptionSlotsPending}
              sx={{ minWidth: 220 }}
              slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true, inputProps: { 'data-testid': 'bookings-filter-doctor' } } }}
            >
              <MenuItem value="">{t('hospitalBookings.filters.all')}</MenuItem>
              {receptionDoctors.map((d) => (
                <MenuItem key={d.id} value={d.id}>{`${d.name} — ${d.specialty}`}</MenuItem>
              ))}
            </TextField>
          ) : (
            // A Doctor has no doctor filter — the query is forced to
            // self, so a disabled single-option select would be
            // clutter (Adel, 2026-12-09). TenantAdmin is the only
            // remaining role here.
            !isDoctor && (
              <TenantAdminDoctorFilter
                value={doctorId}
                onChange={(value) => { setDoctorId(value); resetPage(); }}
              />
            )
          )}
          <FilterSelect
            label={t('hospitalBookings.filters.statusLabel')}
            icon={<FlagOutlined />}
            value={status}
            allValue="all"
            testId="bookings-status"
            options={[
              { value: 'all', label: t('hospitalBookings.filters.all') },
              ...BOOKING_STATUSES.map((s) => ({ value: s, label: t(`hospitalBookings.status.${s}`), tone: STATUS_LOOK[s].tone, shape: STATUS_LOOK[s].shape })),
            ]}
            onChange={(v) => { setStatus(v); resetPage(); }}
          />
          <FilterSelect
            label={t('hospitalBookings.detail.fields.paymentStatus')}
            icon={<PaymentsOutlined />}
            value={paymentStatus}
            allValue="all"
            testId="bookings-payment"
            options={[
              { value: 'all', label: t('hospitalBookings.filters.all') },
              ...PAYMENT_STATUSES.map((ps) => ({ value: ps, label: t(`hospitalBookings.paymentStatus.${ps}`), tone: PAYMENT_LOOK[ps].tone, shape: PAYMENT_LOOK[ps].shape })),
            ]}
            onChange={(v) => { setPaymentStatus(v); resetPage(); }}
          />
        </Stack>
      </FilterBar>

      {!isDoctor && !listReady && scopedUnscoped && (
        <Alert severity="info" data-testid="bookings-no-tenant">
          {t('hospitalBookings.dashboards.reception.noTenant')}
        </Alert>
      )}
      {!isDoctor && !listReady && !scopedUnscoped && (
        hospitals.isError ? (
          <ErrorState onRetry={() => void hospitals.refetch()} />
        ) : (
          <LoadingState minHeight={220} />
        )
      )}
      {listReady && activeList.isLoading && <LoadingState minHeight={220} />}
      {listReady && activeList.isError && <ErrorState onRetry={() => void activeList.refetch()} />}
      {listReady && activeList.isSuccess && (
        <DataTable
          columns={columns}
          rows={items}
          getRowId={(b) => b.id}
          fetching={activeList.isFetching}
          caption={bookingsTitle}
          onRowClick={(b) => navigate(`/app/hospital-bookings/bookings/${b.id}`)}
          renderCard={(b) => (
            <Card variant="outlined" data-testid={`booking-card-${b.id}`}>
              <CardContent>
                <Stack sx={{ gap: 0.5 }}>
                  <Typography variant="subtitle1" sx={{ ...numericSx, fontWeight: 600, alignSelf: 'flex-start' }} dir="ltr">{b.bookingNumber}</Typography>
                  <Typography variant="body2">{b.patientName ?? shortId(b.patientId)}</Typography>
                  {!isDoctor && (
                    <Typography variant="body2" sx={{ color: 'text.secondary' }}>{b.doctorName}</Typography>
                  )}
                  <Typography variant="body2" sx={{ ...numericSx, color: 'text.secondary' }}>{formatDateTime(b.scheduledStartUtc, language)}</Typography>
                  <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap' }}>
                    <BookingStatusChip status={b.status} />
                    <PaymentStatusBadge status={b.paymentStatus} />
                  </Stack>
                </Stack>
              </CardContent>
            </Card>
          )}
          footer={pagination}
          emptyTitle={t('hospitalBookings.list.empty')}
          emptyDescription={filtersActive ? t('uiBookings.list.emptyFiltered') : canWalkIn ? t('uiBookings.list.emptyWalkIn') : undefined}
          emptyAction={
            filtersActive ? (
              <Button variant="outlined" size="small" onClick={clearFilters}>{t('hospitalBookings.filters.clear')}</Button>
            ) : undefined
          }
        />
      )}

      {walkInOpen && (
        <WalkInDialog
          hospitals={hospitalOptions}
          isReception={isReception}
          knownPatients={knownPatients}
          initialHospitalId={
            // The session branch first (a branch is a hospital center);
            // otherwise Reception defaults to her first tenant hospital.
            profile?.branchId && hospitalOptions.some((h) => h.id === profile.branchId)
              ? profile.branchId
              : isReception
                ? (firstTenantHospital(hospitalList, sessionTenantId)?.id ?? '')
                : ''
          }
          onClose={() => setWalkInOpen(false)}
        />
      )}
    </>
  );
}

/**
 * Doctor filter for a TenantAdmin — the staff list
 * (`GET /api/tenant/staff`, TenantAdmin-only). Own component so the
 * endpoint is never called for Reception or a Doctor. Disabled while
 * the list loads; a failed or empty list leaves only the "all"
 * option, never a free-text id input.
 */
function TenantAdminDoctorFilter({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useTranslation();
  const doctors = useTenantStaff({ role: 'Doctor', isActive: true, pageSize: 50 });
  const doctorList: TenantStaffResponse[] = doctors.data?.items ?? [];
  return (
    <TextField
      size="small"
      select
      label={t('hospitalBookings.filters.doctor')}
      value={value}
      onChange={(e) => onChange(e.target.value)}
      disabled={doctors.isPending}
      sx={{ minWidth: 220 }}
      slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true, inputProps: { 'data-testid': 'bookings-filter-doctor' } } }}
    >
      <MenuItem value="">{t('hospitalBookings.filters.all')}</MenuItem>
      {doctorList.map((d) => (
        <MenuItem key={d.id} value={d.id}>{d.fullName}</MenuItem>
      ))}
    </TextField>
  );
}

/** One doctor as derived from slots — id, display name, specialty. */
export interface SlotDoctor {
  id: string;
  name: string;
  specialty: string;
}

/**
 * Distinct doctors from a slot list, by `doctorUserId`, sorted by
 * name. The slots endpoint is the only Reception-readable doctor
 * source (the staff list is TenantAdmin-only), so both Reception's
 * doctor filter and the walk-in ad-hoc doctor picker derive from it.
 * Only doctors with a slot in the list appear — a doctor with no
 * future Available slot is missing by construction.
 */
export function doctorsFromSlots(slots: readonly ScheduleSlotResponse[]): SlotDoctor[] {
  const byId = new Map<string, SlotDoctor>();
  for (const s of slots) {
    if (!byId.has(s.doctorUserId)) {
      byId.set(s.doctorUserId, { id: s.doctorUserId, name: s.doctorName, specialty: s.specialty });
    }
  }
  return [...byId.values()].sort((a, b) => a.name.localeCompare(b.name));
}

export interface KnownPatient {
  patientId: string;
  patientName: string | null;
}

/**
 * Known patients for the walk-in picker (Adel, 2026-12-09): the
 * bookings already loaded on the page, deduplicated by patientId,
 * sorted by name (unknown names last). The page's list is already
 * scoped to the role, so Reception only ever sees her hospital's
 * patients. The manual ID field stays as the new-patient fallback.
 */
export function knownPatientsFromBookings(bookings: readonly BookingResponse[]): KnownPatient[] {
  const byId = new Map<string, KnownPatient>();
  for (const b of bookings) {
    if (!byId.has(b.patientId)) {
      byId.set(b.patientId, { patientId: b.patientId, patientName: b.patientName });
    }
  }
  return [...byId.values()].sort((a, b) => {
    if (a.patientName && !b.patientName) return -1;
    if (!a.patientName && b.patientName) return 1;
    return (a.patientName ?? '').localeCompare(b.patientName ?? '');
  });
}

/** Server order for `GET /bookings` (spec A15): `scheduledStartUtc`
 * asc, then priority desc (Emergency first), then `bookedAtUtc` asc.
 * The merged "all my hospitals" list re-applies it client-side after
 * fetching each hospital's pages. */
const PRIORITY_RANK: Record<BookingPriority, number> = {
  Normal: 1,
  Urgent: 2,
  Emergency: 3,
};

export function compareBookings(a: BookingResponse, b: BookingResponse): number {
  const byStart = Date.parse(a.scheduledStartUtc) - Date.parse(b.scheduledStartUtc);
  if (byStart !== 0) return byStart;
  const byPriority = PRIORITY_RANK[b.priority] - PRIORITY_RANK[a.priority];
  if (byPriority !== 0) return byPriority;
  return Date.parse(a.bookedAtUtc) - Date.parse(b.bookedAtUtc);
}

const FETCH_ALL_PAGE_SIZE = 100;

/**
 * Every page of `GET /bookings` for one hospital, in server order —
 * the per-hospital leg of the "all my hospitals" merge (the
 * `fetchAllVisitReports` precedent in AnalyticsPage). The caller
 * passes the shared filters plus one `hospitalCenterId`; pagination
 * params are overridden here.
 */
export async function fetchAllBookings(
  query: BookingListQuery,
): Promise<BookingResponse[]> {
  const rows: BookingResponse[] = [];
  let pageNumber = 1;
  let totalPages = 1;
  let totalCount = 0;
  do {
    const page = await bookingsApi.listBookings({
      ...query,
      pageNumber,
      pageSize: FETCH_ALL_PAGE_SIZE,
    });
    rows.push(...(page.items ?? []));
    totalPages = page.totalPages;
    totalCount = page.totalCount;
    pageNumber += 1;
  } while (pageNumber <= totalPages && rows.length < totalCount);
  return rows;
}

/**
 * Canonical GUID: 8-4-4-4-12 hex, with or without braces. The
 * backend's walk-in PatientId is a Guid — a short number such as
 * "4432435" cannot bind → 400 "The submitted data format is
 * invalid." — so the dialog validates the typed ID first (§20.2).
 */
const GUID_PATTERN = /^\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}?$/;

function isGuid(value: string): boolean {
  return GUID_PATTERN.test(value);
}

/** Walk-in 409/403/404/400 codes, by backend code (spec §6.1, §7). */
function walkInErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 409 && e.code === 'FOLLOW_UP_NOT_ELIGIBLE') {
      return 'deskOps.followUp.notEligible';
    }
    if (e.status === 400 && e.code === 'INVALID_AMOUNT') {
      return 'hospitalBookings.walkIn.feeNegative';
    }
    if (e.status === 409 && e.code === 'ONLINE_PAID_SLOT_PROTECTED') {
      return 'hospitalBookings.errors.onlinePaidSlotProtected';
    }
    if (e.status === 409 && e.code === 'SLOT_UNAVAILABLE') {
      return 'hospitalBookings.errors.slotUnavailable';
    }
    if (e.status === 403 && e.code === 'SUBSCRIPTION_INACTIVE') {
      return 'hospitalBookings.errors.subscriptionInactive';
    }
    if (e.status === 404 && e.code === 'PATIENT_NOT_FOUND') {
      return 'hospitalBookings.errors.patientNotFound';
    }
    if (e.status === 409 && e.code === 'PATIENT_MERGED') {
      return 'refundCodes.patientMerged';
    }
    if (e.status === 404 && e.code === 'SLOT_NOT_FOUND') {
      return 'deskOps.walkInErrors.slotNotFound';
    }
    if (e.status === 404 && e.code === 'DEPARTMENT_NOT_FOUND') {
      return 'deskOps.walkInErrors.departmentNotFound';
    }
    if (e.status === 404 && e.code === 'DOCTOR_NOT_FOUND') {
      return 'deskOps.walkInErrors.doctorNotFound';
    }
    if (e.status === 404 && e.code === 'HOSPITAL_NOT_FOUND') {
      return 'frontDesk.errors.HOSPITAL_NOT_FOUND';
    }
    // Any other 400 from the walk-in create is the Guid model-binding
    // rejection (§20.2: the client validates the ID format first,
    // so this is the fallback for anything that slips through) —
    // never show the raw English backend message. The dialog
    // validates fee/dates client-side, so a 400 here is the
    // patient-ID format.
    if (e.status === 400) {
      return 'hospitalBookings.errors.patientIdFormat';
    }
  }
  return null;
}

const WALK_IN_PAYMENTS: WalkInPaymentMethod[] = ['Cash', 'Card', 'POS'];
const PRIORITIES: BookingPriority[] = ['Normal', 'Urgent', 'Emergency'];
const REFERRAL_SOURCES = ['WalkIn', 'Phone', 'OtherDoctor', 'Other'] as const;

type WalkInMode = 'slot' | 'adhoc';

/**
 * Walk-in create dialog (§6.1). Two paths: an Available slot (the slot
 * path — doctor/department/times come from the slot) or a free time
 * window (the ad-hoc path — hospital/department/doctor/times are
 * entered, no slot row is created). Slot path (§20.4): the fee is the
 * doctor's, set on the slot — shown read-only, never typed. The
 * ad-hoc path has no slot, so the fee stays a typed input there,
 * validated client-side (`>= 0`, backend 400 `INVALID_AMOUNT`); a 0
 * fee shows a warning but is still submittable (the backend creates a
 * free, still-`Paid` booking). Above the ad-hoc fee the dialog shows
 * the system list price (`GET /billing/price-quote`,
 * `OutpatientExamination` at the chosen branch for the doctor and
 * department — the same query the backend prices with). The typed fee
 * is never overwritten: an empty fee charges the list price (no list
 * price → recorded as Unpriced at 0), a different fee is an audited
 * override.
 *
 * Free follow-up: once a patient and a doctor are chosen the dialog
 * asks `GET /patients/{id}/follow-up-eligibility` (at the slot or
 * ad-hoc start time) and, when eligible, says until when and offers
 * `useFreeFollowUp` — the backend still requires a Cash/Card/POS
 * method, waives the fee and stores `FreeFollowUp` itself.
 *
 * After a successful create the dialog switches to a done view with
 * "Print receipt" (`GET /bookings/{id}/receipt.pdf`; a walk-in is
 * created paid, so the receipt exists). Every select in this dialog forces its
 * label shrunk (§20.4 addition): in RTL the outlined-label notch
 * can fail to cut around a floating label and the border strikes
 * through the text — a permanently shrunk label always sits
 * cleanly in its notch.
 *
 * Reception scoping: `hospitals` is already the caller's tenant
 * hospitals only (the parent scopes it), the hospital defaults to
 * the first one, and the ad-hoc doctor field is a dropdown of the
 * doctors of the chosen hospital derived from its Available slots
 * (`doctorsFromSlots`) — Reception gets 403 on the staff list, so
 * slots are the only readable doctor source. A doctor with no future
 * Available slot cannot be picked for an ad-hoc walk-in. Other
 * roles keep the free-text doctor id input. The dialog makes zero
 * `/api/tenant/staff` calls for any role.
 *
 * The dialog stays open on a failed submit so the error toast stays
 * visible next to the form (same pattern as CancelConsultationDialog).
 */
function WalkInDialog({
  hospitals,
  isReception,
  knownPatients,
  initialHospitalId = '',
  onClose,
}: {
  hospitals: HospitalCenterResponse[];
  isReception: boolean;
  knownPatients: KnownPatient[];
  initialHospitalId?: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const queryClient = useQueryClient();
  const { notify } = useToast();

  const [patientId, setPatientId] = useState('');
  // Reception finds the patient by name, phone, national id or file
  // number (GET /core/patients/search) — nobody knows the profile UUID.
  const [patientInput, setPatientInput] = useState('');
  const [pickedPatient, setPickedPatient] = useState<PatientRegistryCard | null>(null);
  const [patientTerm, setPatientTerm] = useState('');
  useEffect(() => {
    const id = window.setTimeout(() => setPatientTerm(patientInput.trim()), 400);
    return () => window.clearTimeout(id);
  }, [patientInput]);
  const patientSearchable =
    pickedPatient === null && !isGuid(patientTerm) && (patientTerm.length >= 2 || /^\d$/.test(patientTerm));
  const patientSearch = useQuery({
    queryKey: patientKeys.search(patientTerm, '', 1),
    queryFn: () => patientRegistryApi.search(patientTerm, { pageSize: 20 }),
    enabled: patientSearchable,
    staleTime: 30_000,
  });
  const [knownPatientId, setKnownPatientId] = useState('');
  const [paymentMethod, setPaymentMethod] = useState<WalkInPaymentMethod>('Cash');
  const [priority, setPriority] = useState<BookingPriority>('Normal');
  const [mode, setMode] = useState<WalkInMode>('slot');
  const [hospitalId, setHospitalId] = useState(initialHospitalId);
  const [departmentId, setDepartmentId] = useState('');
  const [slotId, setSlotId] = useState('');
  const [doctorId, setDoctorId] = useState('');
  const [doctorName, setDoctorName] = useState('');
  const [specialty, setSpecialty] = useState('');
  const [start, setStart] = useState('');
  const [end, setEnd] = useState('');
  const [fee, setFee] = useState('');
  const [referralSource, setReferralSource] = useState('');
  const [referralNotes, setReferralNotes] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [patientIdError, setPatientIdError] = useState<string | null>(null);
  // The patient|doctor pair the desk ticked "use the free follow-up"
  // for — a later change of patient or doctor drops the choice.
  const [followUpChoice, setFollowUpChoice] = useState<string | null>(null);
  const [created, setCreated] = useState<BookingResponse | null>(null);

  const selectedHospital = hospitals.find((h) => h.id === hospitalId);
  const departments = selectedHospital?.departments ?? [];

  // Available slots in the chosen hospital (spec §4.7 — only
  // Available + future slots are ever listed here). Reception also
  // needs them in ad-hoc mode: the doctor dropdown derives from
  // them, so the query runs for Reception in both modes.
  const slots = useQuery({
    queryKey: [...hospitalBookingsKeys.slots({ hospitalCenterId: hospitalId }), 'walk-in'],
    queryFn: () =>
      directoryApi.listSlots({
        hospitalCenterId: hospitalId || undefined,
        from: new Date().toISOString(),
        pageSize: isReception ? 100 : 50,
      }),
    enabled: (mode === 'slot' || isReception) && Boolean(hospitalId),
  });
  const slotList: ScheduleSlotResponse[] = slots.data?.items ?? [];
  const slotDoctors = doctorsFromSlots(slotList);

  const create = useMutation({
    mutationFn: (request: WalkInBookingRequest) => bookingsApi.createWalkIn(request),
    onSuccess: (booking) => {
      void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.bookings() });
      notify(t('hospitalBookings.toast.walkInCreated'));
      setCreated(booking);
    },
    onError: (e) => {
      // The eligibility changed since it was read — re-ask the backend.
      if (e instanceof ApiError && e.code === 'FOLLOW_UP_NOT_ELIGIBLE') {
        void queryClient.invalidateQueries({ queryKey: ['hospital-bookings', 'follow-up-eligibility'] });
      }
      const key = walkInErrorKey(e);
      notify(key ? t(key) : apiErrorMessage(e, t), 'error');
    },
  });

  const feeNumber = fee.trim() === '' ? undefined : Number(fee);
  // Slot path (§20.4): the fee is the doctor's, set on the slot —
  // Reception never types it. The ad-hoc path has no slot, so the
  // fee stays a typed input there.
  const selectedSlot = slotList.find((s) => s.id === slotId) ?? null;

  // Free follow-up eligibility (backend HospitalFrontDeskWrite, same
  // roles as the walk-in itself): the patient as it would be posted,
  // the slot's doctor + start, or the ad-hoc doctor + start.
  const postedPatientId = patientId.trim() || knownPatientId;
  const eligibilityPatientId = isGuid(postedPatientId) ? postedPatientId.replace(/[{}]/g, '') : null;
  const adhocDoctorId = isGuid(doctorId.trim()) ? doctorId.trim().replace(/[{}]/g, '') : null;
  const followUpDoctorId = mode === 'slot' ? (selectedSlot?.doctorUserId ?? null) : adhocDoctorId;
  const followUpAt = mode === 'slot' ? (selectedSlot?.startAtUtc ?? null) : localToIso(start);
  const eligibility = useQuery({
    queryKey: deskOpsKeys.followUpEligibility(eligibilityPatientId ?? '', followUpDoctorId ?? '', followUpAt),
    queryFn: () => bookingsApi.followUpEligibility(eligibilityPatientId as string, followUpDoctorId as string, followUpAt),
    enabled: Boolean(eligibilityPatientId && followUpDoctorId),
  });
  const followUp = eligibilityPatientId && followUpDoctorId ? eligibility.data : undefined;
  const followUpPair = eligibilityPatientId && followUpDoctorId ? `${eligibilityPatientId}|${followUpDoctorId}` : null;
  const wantsFollowUp = followUpPair !== null && followUpChoice === followUpPair;
  const followUpApplies = wantsFollowUp && followUp?.eligible === true;

  // List price of the ad-hoc visit — the backend prices an ad-hoc
  // walk-in with exactly this query (branch = the chosen hospital).
  const quoteQuery: PriceQuoteQuery | null =
    mode === 'adhoc' && hospitalId && departmentId && adhocDoctorId
      ? { serviceType: 'OutpatientExamination', branchId: hospitalId, doctorUserId: adhocDoctorId, departmentId }
      : null;
  const quote = useQuery({
    queryKey: billingKeys.quote(quoteQuery ?? {}),
    queryFn: async () => {
      try {
        return await billingApi.quote(quoteQuery as PriceQuoteQuery);
      } catch (e) {
        if (e instanceof ApiError && e.code === 'PRICE_NOT_SET') return null;
        throw e;
      }
    },
    enabled: quoteQuery !== null,
  });

  const effectiveFee = mode === 'slot' ? selectedSlot?.consultationFee : feeNumber;
  const feeInvalid =
    mode === 'adhoc' &&
    !followUpApplies &&
    feeNumber !== undefined &&
    (Number.isNaN(feeNumber) || feeNumber < 0);
  const feeIsZero = !followUpApplies && effectiveFee === 0;
  const feeOverridesList =
    quoteQuery !== null && quote.data && feeNumber !== undefined && !Number.isNaN(feeNumber) && feeNumber !== quote.data.unitPrice;

  const submit = () => {
    // A known patient from the picker, or a new patient's ID typed
    // by hand — the manual field wins when both are set. Either one
    // is required.
    const effectivePatientId = patientId.trim() || knownPatientId;
    if (effectivePatientId === '') {
      setFormError(t('hospitalBookings.walkIn.patientRequired'));
      return;
    }
    // The manual field must be a full patient profile ID (GUID).
    // A short number (e.g. "4432435") cannot bind to the backend's
    // Guid PatientId → 400 — catch it here with an inline error
    // instead of the raw English server message (§20.2). The
    // picker path always carries a valid ID, so only the typed
    // value is checked; the manual value wins when both are set,
    // so a malformed manual value blocks even with a valid pick.
    const typedPatientId = patientId.trim();
    if (typedPatientId !== '' && !isGuid(typedPatientId)) {
      setPatientIdError(t('hospitalBookings.errors.patientIdFormat'));
      return;
    }
    if (feeInvalid) {
      setFormError(t('hospitalBookings.walkIn.feeNegative'));
      return;
    }
    if (mode === 'slot') {
      if (!slotId) {
        setFormError(t('hospitalBookings.walkIn.slotRequired'));
        return;
      }
    } else {
      if (!hospitalId || !departmentId || doctorId.trim() === '' || !start || !end) {
        setFormError(t('hospitalBookings.walkIn.adhocRequired'));
        return;
      }
      if (new Date(start).getTime() >= new Date(end).getTime()) {
        setFormError(t('hospitalBookings.walkIn.endAfterStart'));
        return;
      }
    }
    setFormError(null);
    const request: WalkInBookingRequest = {
      patientId: effectivePatientId,
      paymentMethod,
      priority,
      currency: 'EGP',
      // A free follow-up waives the fee server-side; an ad-hoc walk-in
      // then posts no typed fee at all.
      fee: followUpApplies && mode === 'adhoc' ? null : (effectiveFee ?? null),
      ...(followUpApplies ? { useFreeFollowUp: true } : {}),
      referralSourceType: referralSource || null,
      referralNotes: referralNotes.trim() || null,
      ...(mode === 'slot'
        ? { scheduleSlotId: slotId }
        : {
            hospitalCenterId: hospitalId,
            departmentId,
            doctorUserId: doctorId.trim(),
            doctorName: doctorName.trim() || null,
            specialty: specialty.trim() || null,
            scheduledStartUtc: new Date(start).toISOString(),
            scheduledEndUtc: new Date(end).toISOString(),
          }),
    };
    create.mutate(request);
  };

  const pickDepartment = (next: string) => {
    setDepartmentId(next);
    const dept = departments.find((d) => d.id === next);
    if (dept) setSpecialty(dept.specialty);
  };

  if (created) {
    return <WalkInDoneDialog booking={created} onClose={onClose} />;
  }

  return (
    <Dialog open onClose={create.isPending ? undefined : onClose} fullWidth maxWidth="md" data-testid="walk-in-dialog">
      <FormDialogHeader
        icon={<EventAvailableOutlined />}
        title={t('hospitalBookings.walkIn.title')}
        subtitle={t('uiBookings.walkIn.subtitle')}
        onClose={onClose}
        closeDisabled={create.isPending}
      />
      <DialogContent>
        <Stack sx={{ gap: 0 }}>
          {formError && (
            <Alert severity="error" data-testid="walk-in-form-error">{formError}</Alert>
          )}
          <FormSectionRow first title={t('uiBookings.walkIn.sectionPatient')} hint={t('uiBookings.walkIn.hintPatient')}>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.knownPatient')}
            value={knownPatientId}
            onChange={(e) => setKnownPatientId(e.target.value)}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-known-patient' } }, inputLabel: { shrink: true } }}
          >
            <MenuItem value="">{t('hospitalBookings.walkIn.knownPatientNone')}</MenuItem>
            {knownPatients.map((p) => (
              <MenuItem key={p.patientId} value={p.patientId}>
                {p.patientName ?? shortId(p.patientId)}
              </MenuItem>
            ))}
          </TextField>
          <Autocomplete<PatientRegistryCard, false, false, true>
            freeSolo
            options={patientSearch.data?.items ?? []}
            filterOptions={(x) => x}
            getOptionLabel={(p) => (typeof p === 'string' ? p : p.fullName)}
            isOptionEqualToValue={(a, b) => typeof b !== 'string' && a.patientId === b.patientId}
            loading={patientSearch.isFetching}
            value={pickedPatient}
            inputValue={patientInput}
            onInputChange={(_, v, reason) => {
              if (reason !== 'input' && reason !== 'clear') return;
              setPatientInput(v);
              setPickedPatient(null);
              // A pasted full patient ID still works as before.
              setPatientId(isGuid(v.trim()) ? v : v.trim() === '' ? '' : v);
              setPatientIdError(null);
            }}
            onChange={(_, v) => {
              if (v && typeof v !== 'string') {
                setPickedPatient(v);
                setPatientId(v.patientId);
                setPatientInput(v.fullName);
                setPatientIdError(null);
              }
            }}
            renderOption={(props, p) => (
              <Box component="li" {...props} key={p.patientId}>
                <Box sx={{ minWidth: 0 }}>
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>{p.fullName}</Typography>
                  <Box sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 1.5, fontSize: 12, color: 'text.secondary' }}>
                    {p.fileNumber !== null && <span>{`${t('patients.fields.fileNumber')} ${p.fileNumber}`}</span>}
                    {p.phone && <Box component="span" sx={{ direction: 'ltr', unicodeBidi: 'isolate' }}>{p.phone}</Box>}
                  </Box>
                </Box>
              </Box>
            )}
            noOptionsText={t('patients.picker.noResults')}
            renderInput={(params) => (
              <TextField
                {...params}
                fullWidth
                label={t('hospitalBookings.walkIn.newPatientId')}
                helperText={patientIdError ?? undefined}
                error={patientIdError !== null}
                slotProps={{ ...params.slotProps, htmlInput: { ...params.slotProps.htmlInput, dir: 'auto', 'data-testid': 'walk-in-patient-id' } }}
              />
            )}
          />
          </FormSectionRow>
          <FormSectionRow title={t('uiBookings.walkIn.sectionPayment')} hint={t('uiBookings.walkIn.hintPayment')}>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.paymentMethod')}
            value={paymentMethod}
            onChange={(e) => setPaymentMethod(e.target.value as WalkInPaymentMethod)}
            disabled={followUpApplies}
            helperText={followUpApplies ? t('deskOps.followUp.useHint') : undefined}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-payment-method' } }, inputLabel: { shrink: true } }}
          >
            {WALK_IN_PAYMENTS.map((m) => (
              <MenuItem key={m} value={m}>{t(`hospitalBookings.payment.${m}`)}</MenuItem>
            ))}
          </TextField>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.priority')}
            value={priority}
            onChange={(e) => setPriority(e.target.value as BookingPriority)}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-priority' } }, inputLabel: { shrink: true } }}
          >
            {PRIORITIES.map((p) => (
              <MenuItem key={p} value={p}>{t(`hospitalBookings.priority.${p}`)}</MenuItem>
            ))}
          </TextField>
          </FormSectionRow>
          <FormSectionRow title={t('uiBookings.walkIn.sectionAppointment')} hint={t('uiBookings.walkIn.hintAppointment')}>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.mode')}
            value={mode}
            onChange={(e) => { setMode(e.target.value as WalkInMode); setSlotId(''); }}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-mode' } }, inputLabel: { shrink: true } }}
          >
            <MenuItem value="slot">{t('hospitalBookings.walkIn.modeSlot')}</MenuItem>
            <MenuItem value="adhoc">{t('hospitalBookings.walkIn.modeAdhoc')}</MenuItem>
          </TextField>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.hospital')}
            value={hospitalId}
            onChange={(e) => {
              setHospitalId(e.target.value);
              setDepartmentId('');
              setSlotId('');
              // A Reception doctor belongs to one hospital — a stale
              // pick from the previous hospital must not be posted.
              if (isReception) {
                setDoctorId('');
                setDoctorName('');
                setSpecialty('');
              }
            }}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-hospital' } }, inputLabel: { shrink: true } }}
          >
            <MenuItem value="">{t('hospitalBookings.walkIn.hospitalPlaceholder')}</MenuItem>
            {hospitals.map((h) => (
              <MenuItem key={h.id} value={h.id}>{h.name}</MenuItem>
            ))}
          </TextField>
          {mode === 'slot' && (
            <TextField
              fullWidth
              select
              label={t('hospitalBookings.walkIn.slot')}
              sx={{ gridColumn: '1 / -1' }}
              value={slotId}
              onChange={(e) => setSlotId(e.target.value)}
              slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-slot' } }, inputLabel: { shrink: true } }}
              disabled={!hospitalId || slots.isPending}
            >
              <MenuItem value="">{t('hospitalBookings.walkIn.slotPlaceholder')}</MenuItem>
              {slotList.map((s) => (
                <MenuItem key={s.id} value={s.id}>
                  {`${s.doctorName} — ${formatDateTime(s.startAtUtc, language)} — ${formatFee(s.consultationFee, language)}`}
                </MenuItem>
              ))}
            </TextField>
          )}
          {mode === 'slot' && hospitalId && slotList.length === 0 && !slots.isPending && (
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>
              {t('hospitalBookings.walkIn.slotNone')}
            </Typography>
          )}
          {mode === 'adhoc' && (
            <>
              <TextField
                fullWidth
                select
                label={t('hospitalBookings.walkIn.department')}
                value={departmentId}
                onChange={(e) => pickDepartment(e.target.value)}
                slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-department' } }, inputLabel: { shrink: true } }}
                disabled={!hospitalId}
              >
                <MenuItem value="">{t('hospitalBookings.walkIn.departmentPlaceholder')}</MenuItem>
                {departments.map((d) => (
                  <MenuItem key={d.id} value={d.id}>{`${d.name} (${d.specialty})`}</MenuItem>
                ))}
              </TextField>
              {isReception ? (
                <TextField
                  fullWidth
                  select
                  label={t('hospitalBookings.walkIn.doctorId')}
                  value={doctorId}
                  onChange={(e) => {
                    const next = e.target.value;
                    setDoctorId(next);
                    // Picking a doctor prefills name + specialty from
                    // the slot — both stay editable, since the backend
                    // stores them as free text.
                    const picked = slotDoctors.find((d) => d.id === next);
                    if (picked) {
                      setDoctorName(picked.name);
                      setSpecialty(picked.specialty);
                    }
                  }}
                  disabled={!hospitalId || slots.isPending}
                  slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-doctor-id' } }, inputLabel: { shrink: true } }}
                >
                  <MenuItem value="">{t('hospitalBookings.walkIn.doctorPlaceholder')}</MenuItem>
                  {slotDoctors.map((d) => (
                    <MenuItem key={d.id} value={d.id}>{`${d.name} — ${d.specialty}`}</MenuItem>
                  ))}
                </TextField>
              ) : (
                <TextField
                  fullWidth
                  label={t('hospitalBookings.walkIn.doctorId')}
                  value={doctorId}
                  onChange={(e) => setDoctorId(e.target.value)}
                  slotProps={{ htmlInput: { dir: 'ltr', 'data-testid': 'walk-in-doctor-id' } }}
                />
              )}
              <TextField
                fullWidth
                label={t('hospitalBookings.walkIn.doctorName')}
                value={doctorName}
                onChange={(e) => setDoctorName(e.target.value)}
                slotProps={{ htmlInput: { maxLength: 256, dir: 'auto', 'data-testid': 'walk-in-doctor-name' } }}
              />
              <TextField
                fullWidth
                select
                label={t('hospitalBookings.walkIn.specialty')}
                value={specialty}
                onChange={(e) => setSpecialty(e.target.value)}
                disabled={!hospitalId}
                slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-specialty' } }, inputLabel: { shrink: true } }}
              >
                <MenuItem value="" />
                {[...new Set([specialty, ...departments.map((d) => d.specialty)].filter(Boolean))].map((sp) => (
                  <MenuItem key={sp} value={sp}>{sp}</MenuItem>
                ))}
              </TextField>
              <TextField
                fullWidth
                type="datetime-local"
                label={t('hospitalBookings.walkIn.start')}
                value={start}
                onChange={(e) => setStart(e.target.value)}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { 'data-testid': 'walk-in-start' } }}
              />
              <TextField
                fullWidth
                type="datetime-local"
                label={t('hospitalBookings.walkIn.end')}
                value={end}
                onChange={(e) => setEnd(e.target.value)}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { 'data-testid': 'walk-in-end' } }}
              />
            </>
          )}
          {mode === 'slot' ? (
            selectedSlot ? (
              <Typography variant="body2" data-testid="walk-in-fee-from-slot" sx={numericSx}>
                {t('hospitalBookings.walkIn.feeFromSlot', {
                  fee: formatFee(selectedSlot.consultationFee, language),
                })}
              </Typography>
            ) : null
          ) : (
            <>
              {quoteQuery !== null && !followUpApplies && (
                <WalkInListPrice
                  loading={quote.isPending}
                  error={quote.isError}
                  price={quote.data ? formatMoney(quote.data.unitPrice, quote.data.currency, language) : null}
                  notSet={quote.isSuccess && quote.data === null}
                />
              )}
              <TextField
                fullWidth
                type="number"
                label={t('hospitalBookings.walkIn.fee')}
                value={followUpApplies ? '' : fee}
                onChange={(e) => setFee(e.target.value)}
                disabled={followUpApplies}
                error={feeInvalid}
                helperText={
                  followUpApplies
                    ? t('deskOps.price.waived')
                    : feeInvalid
                      ? t('hospitalBookings.walkIn.feeNegative')
                      : feeOverridesList
                        ? t('deskOps.price.overrideNote')
                        : undefined
                }
                slotProps={{ htmlInput: { min: 0, step: 'any', dir: 'ltr', 'data-testid': 'walk-in-fee' } }}
              />
            </>
          )}
          {followUp?.eligible && (
            <Alert severity="info" data-testid="walk-in-follow-up">
              <Typography variant="body2">
                {followUp.windowEndsAtUtc
                  ? t('deskOps.followUp.available', {
                      date: formatDate(followUp.windowEndsAtUtc, language),
                      days: followUp.windowDays,
                    })
                  : t('deskOps.followUp.method')}
              </Typography>
              <FormControlLabel
                control={
                  <Checkbox
                    checked={wantsFollowUp}
                    onChange={(e) => setFollowUpChoice(e.target.checked ? followUpPair : null)}                  />
                }
                label={t('deskOps.followUp.use')}
              />
            </Alert>
          )}
          {feeIsZero && (
            <Alert severity="warning" data-testid="walk-in-fee-zero-warning">
              {t('hospitalBookings.walkIn.feeZeroWarning')}
            </Alert>
          )}
          </FormSectionRow>
          <FormSectionRow title={t('uiBookings.walkIn.sectionReferral')} hint={t('uiBookings.walkIn.hintReferral')}>
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.walkIn.referralSource')}
            value={referralSource}
            onChange={(e) => setReferralSource(e.target.value)}
            slotProps={{ select: { displayEmpty: true, inputProps: { 'data-testid': 'walk-in-referral-source' } }, inputLabel: { shrink: true } }}
          >
            <MenuItem value="">{t('hospitalBookings.walkIn.referralSourcePlaceholder')}</MenuItem>
            {REFERRAL_SOURCES.map((r) => (
              <MenuItem key={r} value={r}>{t(`hospitalBookings.walkIn.referral.${r}`)}</MenuItem>
            ))}
          </TextField>
          <TextField
            fullWidth
            label={t('hospitalBookings.walkIn.referralNotes')}
            value={referralNotes}
            onChange={(e) => setReferralNotes(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 1024, dir: 'auto', 'data-testid': 'walk-in-referral-notes' } }}
          />
          </FormSectionRow>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, py: 1.75 }}>
        <FormDialogNote>{t('uiBookings.walkIn.requiredNote')}</FormDialogNote>
        <Button variant="outlined" onClick={onClose} disabled={create.isPending}>
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          onClick={submit}
          disabled={create.isPending || feeInvalid}
          data-testid="walk-in-submit"
        >
          {create.isPending ? t('common.loading') : t('hospitalBookings.walkIn.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** A `datetime-local` value (wall time in the browser's zone) as an ISO UTC instant, or null while incomplete. */
function localToIso(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/**
 * The system list price of an ad-hoc walk-in, for information only — the
 * desk's typed fee is never changed. `notSet` = 404 `PRICE_NOT_SET`.
 */
function WalkInListPrice({
  loading,
  error,
  price,
  notSet,
}: {
  loading: boolean;
  error: boolean;
  price: string | null;
  notSet: boolean;
}) {
  const { t } = useTranslation();
  if (loading) {
    return <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('deskOps.price.loading')}</Typography>;
  }
  if (error) {
    return <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('deskOps.price.unavailable')}</Typography>;
  }
  if (notSet) {
    return (
      <Alert severity="warning" data-testid="walk-in-price-not-set">
        {t('deskOps.price.notSet')}
      </Alert>
    );
  }
  if (!price) return null;
  return (
    <Alert severity="info" data-testid="walk-in-list-price">
      <Typography variant="body2" sx={{ fontWeight: 600 }}>
        {t('deskOps.price.listPrice', { price })}
      </Typography>
      <Typography variant="body2">{t('deskOps.price.adhocHint')}</Typography>
    </Alert>
  );
}

/**
 * Done view after a successful walk-in: the booking number + queue
 * number and the receipt PDF (`GET /bookings/{id}/receipt.pdf`, backend
 * `HospitalReceiptRead` — the same desk roles that create walk-ins).
 */
function WalkInDoneDialog({ booking, onClose }: { booking: BookingResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const receipt = useApiMutation({
    mutationFn: () => frontDeskApi.receiptPdf(booking.id),
    errorCodes: { RECEIPT_NOT_AVAILABLE: 'frontDesk.errors.RECEIPT_NOT_AVAILABLE', BOOKING_NOT_FOUND: 'frontDesk.errors.BOOKING_NOT_FOUND' },
    onSuccess: (blob) => saveBlob(blob, `receipt-${booking.bookingNumber}.pdf`),
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="sm" data-testid="walk-in-done">
      <DialogTitle>{t('deskOps.walkInDone.title')}</DialogTitle>
      <DialogContent>
        <Alert severity="success" sx={{ mt: 1 }}>
          <Box component="span" dir="auto">
            {/* LRI…PDI keep the Latin booking number intact inside Arabic text. */}
            {t('deskOps.walkInDone.message', { number: `⁦${booking.bookingNumber}⁩`, queue: booking.queueNumber })}
          </Box>
        </Alert>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button
          variant="outlined"
          startIcon={<PrintOutlined />}
          disabled={receipt.isPending}
          onClick={() => receipt.mutate()}
          data-testid="walk-in-receipt"
        >
          {t('deskOps.receipt.print')}
        </Button>
        <Button variant="contained" onClick={onClose} data-testid="walk-in-done-close">
          {t('deskOps.walkInDone.close')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
