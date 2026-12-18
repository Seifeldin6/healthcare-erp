import { useEffect, useMemo, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import {
  Box,
  Button,
  FormControl,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { FilterBar } from '@/shared/components/FilterBar';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { useAuthStore } from '@/app/store/authStore';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import { directoryApi, hospitalBookingsKeys } from '@/features/hospital-bookings/api/directoryApi';
import { firstTenantHospital, tenantHospitals } from '@/features/hospital-bookings/api/hospitalScope';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import { useTenantStaff } from '@/features/admin/hooks/useTenantStaff';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import type {
  BookingStatus,
  BookingType,
  HospitalCenterResponse,
  VisitReportItemResponse,
  VisitReportQuery,
} from '@/features/hospital-bookings/api/types';
import { fetchAllVisitReports } from '../api/visitReports';
import { BookingStatusChip, PaymentStatusBadge, doctorsFromSlots } from './BookingsPage';

const PAGE_SIZE = 20;

const BOOKING_TYPES: readonly string[] = ['Online', 'WalkIn'];
/** Backend `BookingStatus` (the frontend-only `InProgress` would be a 400). */
const BOOKING_STATUSES: readonly string[] = [
  'PendingPayment',
  'Confirmed',
  'CheckedIn',
  'Completed',
  'Cancelled',
  'NoShow',
];

/** Row type inferred from the API return — the report item type is not a pinned export. */
type ReportRow = NonNullable<
  Awaited<ReturnType<typeof visitsApi.listVisitReports>>['items']
>[number];

interface ReportFilters {
  from: string;
  to: string;
  /** '' = all of the caller's own hospitals — never "unscoped". */
  hospitalCenterId: string;
  doctorUserId: string;
  specialty: string;
  bookingType: BookingType | '';
  status: BookingStatus | '';
}

const EMPTY_FILTERS: ReportFilters = {
  from: '',
  to: '',
  hospitalCenterId: '',
  doctorUserId: '',
  specialty: '',
  bookingType: '',
  status: '',
};

/** Date input (YYYY-MM-DD) -> ISO instant; `to` covers the whole day. */
function toIso(date: string, endOfDay: boolean): string | undefined {
  if (!date) return undefined;
  return endOfDay ? `${date}T23:59:59.999Z` : `${date}T00:00:00.000Z`;
}

function toReportQuery(
  filters: ReportFilters,
  pageNumber: number,
  hospitalCenterId: string | undefined,
): VisitReportQuery {
  return {
    pageNumber,
    pageSize: PAGE_SIZE,
    from: toIso(filters.from, false),
    to: toIso(filters.to, true),
    hospitalCenterId,
    doctorUserId: filters.doctorUserId.trim() || undefined,
    specialty: filters.specialty.trim() || undefined,
    bookingType: filters.bookingType || undefined,
    status: filters.status || undefined,
  };
}

/**
 * Doctor filter for a TenantAdmin — the staff list
 * (`GET /api/tenant/staff`) is TenantAdmin-only. Own component so the
 * endpoint is never called for a Nurse (403 there). Like SlotsPage's
 * doctor filter, no dropdown renders until the list loads — the
 * filter is optional ("all doctors" is the default), so a missing
 * list degrades to no doctor filter rather than a broken page.
 */
function StaffDoctorFilter({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useTranslation();
  const doctors = useTenantStaff({ role: 'Doctor', isActive: true, pageSize: 50 });
  const doctorList: TenantStaffResponse[] = doctors.data?.items ?? [];
  if (!doctors.isSuccess || doctorList.length === 0) return null;
  return (
    <FormControl fullWidth size="small">
      <InputLabel id="reports-doctor-label">
        {t('hospitalBookings.reports.filters.doctor')}
      </InputLabel>
      <Select
        labelId="reports-doctor-label"
        label={t('hospitalBookings.reports.filters.doctor')}
        value={value}
        onChange={(e) => onChange(e.target.value)}
      >
        <MenuItem value="">{t('hospitalBookings.reports.filters.all')}</MenuItem>
        {doctorList.map((d) => (
          <MenuItem key={d.id} value={d.id}>
            {d.fullName}
          </MenuItem>
        ))}
      </Select>
    </FormControl>
  );
}

/**
 * Doctor filter for a Nurse — she gets 403 on the staff list, so her
 * doctors come from the Available slots (`GET /schedules/slots`,
 * any authenticated user), the same source as Reception's doctor
 * filter on BookingsPage. Only doctors with a future Available slot
 * appear. With "all my hospitals" the slots query carries no hospital
 * filter (the endpoint has no tenant scoping either), so slots of
 * other tenants are dropped client-side; only the first 100 slots
 * are read, so a doctor whose slots fall past that window is missing
 * until a single hospital is picked.
 */
function SlotsDoctorFilter({
  value,
  onChange,
  hospitalCenterId,
  myHospitalIds,
}: {
  value: string;
  onChange: (value: string) => void;
  hospitalCenterId: string;
  myHospitalIds: readonly string[];
}) {
  const { t } = useTranslation();
  const slots = useQuery({
    queryKey: [
      ...hospitalBookingsKeys.slots({ hospitalCenterId: hospitalCenterId || undefined }),
      'reports-doctor-filter',
    ],
    queryFn: () =>
      directoryApi.listSlots({
        hospitalCenterId: hospitalCenterId || undefined,
        from: new Date().toISOString(),
        pageSize: 100,
      }),
  });
  const slotList = slots.data?.items ?? [];
  const doctors = useMemo(
    () =>
      doctorsFromSlots(
        hospitalCenterId
          ? slotList
          : slotList.filter((s) => myHospitalIds.includes(s.hospitalCenterId)),
      ),
    [slotList, hospitalCenterId, myHospitalIds],
  );
  if (!slots.isSuccess || doctors.length === 0) return null;
  return (
    <FormControl fullWidth size="small">
      <InputLabel id="reports-doctor-label">
        {t('hospitalBookings.reports.filters.doctor')}
      </InputLabel>
      <Select
        labelId="reports-doctor-label"
        label={t('hospitalBookings.reports.filters.doctor')}
        value={value}
        onChange={(e) => onChange(e.target.value)}
      >
        <MenuItem value="">{t('hospitalBookings.reports.filters.all')}</MenuItem>
        {doctors.map((d) => (
          <MenuItem key={d.id} value={d.id}>
            {`${d.name} — ${d.specialty}`}
          </MenuItem>
        ))}
      </Select>
    </FormControl>
  );
}

/**
 * Doctor filter — TenantAdmin reads the staff list, Nurse reads the
 * Available slots. The staff endpoint is never called for a Nurse.
 */
function DoctorFilterField({
  value,
  onChange,
  hospitalCenterId,
  myHospitalIds,
}: {
  value: string;
  onChange: (value: string) => void;
  hospitalCenterId: string;
  myHospitalIds: readonly string[];
}) {
  const role = useAuthStore((s) => s.user?.role);
  if (role === 'TenantAdmin') {
    return <StaffDoctorFilter value={value} onChange={onChange} />;
  }
  return (
    <SlotsDoctorFilter
      value={value}
      onChange={onChange}
      hospitalCenterId={hospitalCenterId}
      myHospitalIds={myHospitalIds}
    />
  );
}

/**
 * Visits report (spec §8.7, HospitalStaff policy).
 *
 * One row per BOOKING, not per visit — a booking with no visit yet
 * still appears, with visitId / diagnosis / completedAtUtc null.
 * Rows are ordered by scheduledStartUtc descending server-side.
 * Filters: date range (on scheduledStartUtc), hospital, doctor,
 * specialty (exact match, case-insensitive — §13 A13, so free text
 * must be the full specialty string), booking type, status.
 *
 * Hospital scoping: `GET /reports/visits` has NO tenant scoping —
 * with no hospitalCenterId it returns bookings across ALL tenants —
 * so this page never sends an unscoped query. The hospital filter is
 * a dropdown of the caller's own tenant hospitals only
 * (`GET /hospitals`, client-side scoped via hospitalScope.ts,
 * fail-closed on a null tenantId). The endpoint takes a single
 * hospitalCenterId, so "all my hospitals" (the default when the
 * tenant has several) fetches every page of each of his hospitals
 * (pageSize 100, the AnalyticsPage doctor-branch precedent) and
 * merges the rows client-side, sorted by scheduledStartUtc desc with
 * client-side pagination. One hospital (or a picked one) keeps the
 * normal server-paginated query. A tenant with no hospitals makes no
 * report call at all and shows the empty state.
 */
export function ReportsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const sessionTenantId = useAuthStore((s) => s.user?.tenantId);
  const [draft, setDraft] = useState<ReportFilters>(EMPTY_FILTERS);
  const [applied, setApplied] = useState<ReportFilters>(EMPTY_FILTERS);
  const [pageNumber, setPageNumber] = useState(1);

  // The hospital filter needs the whole directory, not the server
  // default first 10 — same pageSize-100 precedent as the tenant
  // settings centers list and BookingsPage. Any authenticated user
  // may call it, so it works for Nurse too.
  const hospitals = useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
  });
  const hospitalList: HospitalCenterResponse[] = hospitals.data?.items ?? [];
  const myHospitals = useMemo(
    () => tenantHospitals(hospitalList, sessionTenantId),
    [hospitalList, sessionTenantId],
  );
  const myHospitalIds = useMemo(() => myHospitals.map((h) => h.id), [myHospitals]);

  // Default hospital: exactly one → pin it; several → "all my
  // hospitals" (''), resolved per hospital below. Runs once, when the
  // directory loads — the report queries stay disabled until then.
  const defaultsApplied = useRef(false);
  useEffect(() => {
    if (defaultsApplied.current || !hospitals.isSuccess) return;
    defaultsApplied.current = true;
    if (myHospitals.length === 1) {
      const id = firstTenantHospital(hospitalList, sessionTenantId)?.id;
      if (!id) return;
      setDraft((d) => ({ ...d, hospitalCenterId: id }));
      setApplied((a) => ({ ...a, hospitalCenterId: id }));
    }
  }, [hospitals.isSuccess, myHospitals]);

  // The hospitals the applied filter resolves to: the picked one, or
  // all of the caller's own when "all my hospitals" is selected.
  // Empty while the directory loads, and empty for a tenant with no
  // hospitals — both cases make no report call. A picked id that is
  // no longer among the caller's hospitals (directory changed under
  // the session) resolves to nothing rather than leaking a query for
  // a hospital outside the tenant.
  const appliedHospitalIds = useMemo(() => {
    if (!hospitals.isSuccess) return [];
    if (applied.hospitalCenterId) {
      return myHospitalIds.includes(applied.hospitalCenterId)
        ? [applied.hospitalCenterId]
        : [];
    }
    return myHospitalIds;
  }, [hospitals.isSuccess, applied.hospitalCenterId, myHospitalIds]);

  // The draft hospital shown in the dropdown: a stale id (directory
  // changed, session dropped) falls back to "all my hospitals"
  // instead of an out-of-range select value.
  const hospitalSelectValue =
    draft.hospitalCenterId && !myHospitalIds.includes(draft.hospitalCenterId)
      ? ''
      : draft.hospitalCenterId;

  const isMultiHospital = appliedHospitalIds.length > 1;
  const singleHospitalId =
    appliedHospitalIds.length === 1 ? appliedHospitalIds[0] : undefined;

  const singleReport = useQuery({
    queryKey: ['hospital-bookings', 'visit-reports', applied, pageNumber],
    queryFn: () =>
      visitsApi.listVisitReports(toReportQuery(applied, pageNumber, singleHospitalId)),
    enabled: hospitals.isSuccess && appliedHospitalIds.length === 1,
  });

  const mergedReports = useQuery({
    queryKey: [
      'hospital-bookings',
      'visit-reports',
      'all-hospitals',
      applied,
      appliedHospitalIds,
    ],
    queryFn: async (): Promise<VisitReportItemResponse[]> => {
      const base = toReportQuery(applied, 1, undefined);
      const rows: VisitReportItemResponse[] = [];
      for (const hospitalCenterId of appliedHospitalIds) {
        rows.push(
          ...(await fetchAllVisitReports({
            from: base.from,
            to: base.to,
            hospitalCenterId,
            doctorUserId: base.doctorUserId,
            specialty: base.specialty,
            bookingType: base.bookingType,
            status: base.status,
          })),
        );
      }
      rows.sort(
        (a, b) => Date.parse(b.scheduledStartUtc) - Date.parse(a.scheduledStartUtc),
      );
      return rows;
    },
    enabled: hospitals.isSuccess && isMultiHospital,
  });

  const activeReport = isMultiHospital ? mergedReports : singleReport;
  const listIsLoading =
    hospitals.isPending || (appliedHospitalIds.length > 0 && activeReport.isLoading);
  const listIsError =
    hospitals.isError || (appliedHospitalIds.length > 0 && activeReport.isError);
  const listIsSuccess =
    hospitals.isSuccess &&
    (appliedHospitalIds.length === 0 || activeReport.isSuccess);
  const refetch = () => {
    if (hospitals.isError) void hospitals.refetch();
    else void activeReport.refetch();
  };

  const mergedRows: ReportRow[] = mergedReports.data ?? [];
  const items: ReportRow[] = isMultiHospital
    ? mergedRows.slice((pageNumber - 1) * PAGE_SIZE, pageNumber * PAGE_SIZE)
    : (singleReport.data?.items ?? []);
  const totalCount = isMultiHospital
    ? mergedRows.length
    : (singleReport.data?.totalCount ?? 0);
  const totalPages = isMultiHospital
    ? Math.ceil(mergedRows.length / PAGE_SIZE)
    : (singleReport.data?.totalPages ?? 0);
  const displayPage = isMultiHospital
    ? pageNumber
    : (singleReport.data?.pageNumber ?? pageNumber);
  const hasNext = displayPage < totalPages;
  const hasPrev = displayPage > 1;

  const defaultHospitalId =
    myHospitals.length === 1
      ? (firstTenantHospital(hospitalList, sessionTenantId)?.id ?? '')
      : '';

  const apply = () => {
    setApplied(draft);
    setPageNumber(1);
  };
  const reset = () => {
    const defaults = { ...EMPTY_FILTERS, hospitalCenterId: defaultHospitalId };
    setDraft(defaults);
    setApplied(defaults);
    setPageNumber(1);
  };

  const columns: Column<ReportRow>[] = [
    {
      id: 'bookingNumber',
      header: t('hospitalBookings.reports.columns.bookingNumber'),
      nowrap: true,
      render: (r) => <Box component="span" dir="ltr" sx={numericSx}>{r.bookingNumber || '—'}</Box>,
    },
    {
      id: 'hospital',
      header: t('hospitalBookings.reports.columns.hospital'),
      render: (r) => [r.hospitalName, r.departmentName].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'patient',
      header: t('hospitalBookings.reports.columns.patient'),
      render: (r) => r.patientName ?? '—',
    },
    {
      id: 'doctor',
      header: t('hospitalBookings.reports.columns.doctor'),
      render: (r) => [r.doctorName, r.specialty].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'type',
      header: t('hospitalBookings.reports.columns.bookingType'),
      nowrap: true,
      render: (r) => (r.bookingType ? t(`hospitalBookings.type.${r.bookingType}`) : '—'),
    },
    {
      id: 'status',
      header: t('hospitalBookings.reports.columns.status'),
      nowrap: true,
      render: (r) => (r.status ? <BookingStatusChip status={r.status} /> : '—'),
    },
    {
      id: 'payment',
      header: t('hospitalBookings.reports.columns.payment'),
      nowrap: true,
      render: (r) => (r.paymentStatus ? <PaymentStatusBadge status={r.paymentStatus} /> : '—'),
    },
    {
      id: 'paid',
      header: t('hospitalBookings.detail.fields.paidAmount'),
      nowrap: true,
      numeric: true,
      render: (r) => formatFee(r.paidAmount, language),
    },
    {
      id: 'scheduled',
      header: t('hospitalBookings.reports.columns.scheduledAt'),
      nowrap: true,
      sortValue: (r) => Date.parse(r.scheduledStartUtc),
      render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.scheduledStartUtc, language)}</Box>,
    },
    {
      id: 'diagnosis',
      header: t('hospitalBookings.reports.columns.diagnosis'),
      render: (r) => (
        <Typography
          variant="body2"
          sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 240 }}
        >
          {r.diagnosis ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'completedAt',
      header: t('hospitalBookings.reports.columns.completedAt'),
      nowrap: true,
      render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.completedAtUtc, language)}</Box>,
    },
  ];

  const pagination = listIsSuccess && totalPages > 0 && (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || activeReport.isFetching}
        onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
      >
        {t('consultation.list.previous')}
      </Button>
      <Typography
        variant="body2"
        aria-live="polite"
        sx={{ ...numericSx, color: 'text.secondary', fontSize: 13, flex: 1, minWidth: 0, display: 'flex', flexWrap: 'wrap', justifyContent: 'center', columnGap: 2 }}
      >
        <span>{t('consultation.list.pageOf', { page: displayPage, pages: totalPages })}</span>
        <span>{t('consultation.list.total', { count: totalCount })}</span>
      </Typography>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasNext || activeReport.isFetching}
        onClick={() => setPageNumber((p) => p + 1)}
      >
        {t('consultation.list.next')}
      </Button>
    </Box>
  );

  return (
    <>
      <PageHeader
        title={t('hospitalBookings.reports.title')}
        subtitle={t('hospitalBookings.reports.subtitle')}
      />

      <FilterBar>
          <Grid container spacing={1.5}>
            <Grid size={{ xs: 6, sm: 4, md: 2 }}>
              <TextField
                size="small"
                label={t('hospitalBookings.reports.filters.from')}
                type="date"
                fullWidth
                value={draft.from}
                onChange={(e) => setDraft((d) => ({ ...d, from: e.target.value }))}
                slotProps={{ inputLabel: { shrink: true } }}
              />
            </Grid>
            <Grid size={{ xs: 6, sm: 4, md: 2 }}>
              <TextField
                size="small"
                label={t('hospitalBookings.reports.filters.to')}
                type="date"
                fullWidth
                value={draft.to}
                onChange={(e) => setDraft((d) => ({ ...d, to: e.target.value }))}
                slotProps={{ inputLabel: { shrink: true } }}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 4, md: 3 }}>
              <FormControl fullWidth size="small">
                <InputLabel id="reports-hospital-label">
                  {t('hospitalBookings.reports.filters.hospital')}
                </InputLabel>
                <Select
                  labelId="reports-hospital-label"
                  label={t('hospitalBookings.reports.filters.hospital')}
                  value={hospitalSelectValue}
                  disabled={hospitals.isPending}
                  onChange={(e) =>
                    setDraft((d) => ({ ...d, hospitalCenterId: e.target.value }))
                  }
                >
                  {myHospitals.length > 1 && (
                    <MenuItem value="">
                      {t('hospitalBookings.reports.filters.allHospitals')}
                    </MenuItem>
                  )}
                  {myHospitals.map((h) => (
                    <MenuItem key={h.id} value={h.id}>
                      {h.name}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            </Grid>
            <Grid size={{ xs: 12, sm: 4, md: 3 }}>
              <DoctorFilterField
                value={draft.doctorUserId}
                onChange={(value) => setDraft((d) => ({ ...d, doctorUserId: value }))}
                hospitalCenterId={draft.hospitalCenterId}
                myHospitalIds={myHospitalIds}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 4, md: 2 }}>
              <TextField
                size="small"
                label={t('hospitalBookings.reports.filters.specialty')}
                fullWidth
                value={draft.specialty}
                onChange={(e) => setDraft((d) => ({ ...d, specialty: e.target.value }))}
              />
            </Grid>
            <Grid size={{ xs: 6, sm: 4, md: 2 }}>
              <FormControl fullWidth size="small">
                <InputLabel id="reports-booking-type-label">
                  {t('hospitalBookings.reports.filters.bookingType')}
                </InputLabel>
                <Select
                  labelId="reports-booking-type-label"
                  label={t('hospitalBookings.reports.filters.bookingType')}
                  value={draft.bookingType}
                  onChange={(e) =>
                    setDraft((d) => ({ ...d, bookingType: e.target.value as BookingType | '' }))
                  }
                >
                  <MenuItem value="">{t('hospitalBookings.reports.filters.all')}</MenuItem>
                  {BOOKING_TYPES.map((type) => (
                    <MenuItem key={type} value={type}>
                      {t(`hospitalBookings.type.${type}`)}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            </Grid>
            <Grid size={{ xs: 6, sm: 4, md: 2 }}>
              <FormControl fullWidth size="small">
                <InputLabel id="reports-status-label">
                  {t('hospitalBookings.reports.filters.status')}
                </InputLabel>
                <Select
                  labelId="reports-status-label"
                  label={t('hospitalBookings.reports.filters.status')}
                  value={draft.status}
                  onChange={(e) =>
                    setDraft((d) => ({ ...d, status: e.target.value as BookingStatus | '' }))
                  }
                >
                  <MenuItem value="">{t('hospitalBookings.reports.filters.all')}</MenuItem>
                  {BOOKING_STATUSES.map((status) => (
                    <MenuItem key={status} value={status}>
                      {t(`hospitalBookings.status.${status}`)}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            </Grid>
            <Grid size={{ xs: 12, md: 8 }}>
              <Stack direction="row" className="filter-actions" sx={{ gap: 1, justifyContent: 'flex-end' }}>
                <Button variant="outlined" onClick={reset}>
                  {t('hospitalBookings.reports.filters.reset')}
                </Button>
                <Button variant="contained" onClick={apply}>
                  {t('hospitalBookings.reports.filters.apply')}
                </Button>
              </Stack>
            </Grid>
          </Grid>
      </FilterBar>

      {listIsLoading && <LoadingState minHeight={220} />}
      {listIsError && <ErrorState onRetry={refetch} />}
      {listIsSuccess && (
        <DataTable
          columns={columns}
          rows={items}
          getRowId={(r) => r.bookingId}
          fetching={activeReport.isFetching}
          caption={t('hospitalBookings.reports.title')}
          emptyTitle={t('hospitalBookings.reports.empty')}
          emptyDescription={t('hospitalBookings.reports.emptyDescription')}
          footer={pagination}
        />
      )}
    </>
  );
}
