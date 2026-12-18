import { useEffect, useMemo, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { FilterBar } from '@/shared/components/FilterBar';
import { EmptyState } from '@/shared/components/EmptyState';
import { numericSx } from '@/shared/theme/theme';
import { ApiError } from '@/shared/api/errors';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import { VisitPrintMenu } from './VisitPage';

const PAGE_SIZE = 20;
/** Backend max page size (`PagedRequest.MaxPageSize` = 100). */
const DOCTOR_PAGE_SIZE = 100;

/** Row type inferred from the API return — the summary type is not a pinned export. */
type PatientVisitRow = NonNullable<
  Awaited<ReturnType<typeof visitsApi.listPatientVisits>>['items']
>[number];

/** One entry of the Doctor's patient picker: a patient he has seen. */
interface DoctorPatientOption {
  patientId: string;
  name: string;
}

/** Walk a paged list endpoint to the end (server `totalPages`). */
async function fetchAllPages<T>(
  fetchPage: (pageNumber: number) => Promise<PagedResult<T>>,
): Promise<T[]> {
  const first = await fetchPage(1);
  const items = [...(first.items ?? [])];
  for (let p = 2; p <= first.totalPages; p += 1) {
    const next = await fetchPage(p);
    items.push(...(next.items ?? []));
  }
  return items;
}

/**
 * One patient's completed visits (spec §8.6).
 *
 * Access (backend): GET /patients/{patientId}/visits is
 * `HospitalClinicalRead` = Doctor / Nurse ONLY — Reception, TenantAdmin
 * and SuperAdmin get 403, so the route admits only Doctor and Nurse. The
 * handler then requires an active care relationship (the doctor of, or
 * a nurse on the care team of, a Confirmed / CheckedIn booking for this
 * patient until its end + 24 h, or a Completed one until 30 days after
 * the visit); without it the call is 403 `FORBIDDEN`, shown here as an
 * explanation rather than a generic error.
 *
 * The endpoint takes paging only — no filters. The patientId is the
 * patient PROFILE id. A patient with no visits returns an empty page.
 * Rows are ordered by visitedAtUtc descending server-side. The
 * `HospitalVisitSummaryResponse` carries NO status field, so no status
 * column is shown.
 *
 * Deep link: `?patientId=<patient profile id>` (from a booking detail)
 * prefills the field and auto-runs the search.
 *
 * Doctor scoping (decision 2026-12-09): a Doctor never types a patient
 * id — he picks from his own patients (union of his bookings of ANY
 * status and his completed-visit report rows, both queried with
 * `doctorUserId`), and the visits he sees are filtered client-side to
 * `doctorUserId === his id` BEFORE render. A deep-linked id that is not
 * his patient shows the Doctor empty state.
 *
 * Printing (`HospitalVisitPrint` = Patient / Doctor; the handler serves
 * only the visit's treating doctor): the Doctor gets the print menu on
 * his own visits (visit report sheet / PDF, prescription sheet / PDF).
 * The Nurse is outside the print policy, so the print column is not
 * shown to her.
 */
export function PatientVisitsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const userId = useAuthStore((s) => s.user?.id);
  const role = useAuthStore((s) => s.user?.role);
  const isDoctor = role === 'Doctor';
  const [searchParams] = useSearchParams();
  const paramPatientId = searchParams.get('patientId')?.trim() ?? '';
  const [patientIdInput, setPatientIdInput] = useState(paramPatientId);
  const [patientId, setPatientId] = useState(paramPatientId);
  const [pageNumber, setPageNumber] = useState(1);

  // If the query param changes while the page is mounted (e.g. opening
  // another patient's record from a booking), follow it.
  useEffect(() => {
    if (paramPatientId !== '') {
      setPatientIdInput(paramPatientId);
      setPatientId(paramPatientId);
      setPageNumber(1);
    }
  }, [paramPatientId]);

  // Doctor patient picker: his patients from his bookings (ANY status —
  // a cancelled booking is still his patient) plus his completed-visit
  // report rows. Both queries are scoped by doctorUserId server-side.
  const doctorBookings = useQuery({
    queryKey: ['hospital-bookings', 'doctor-patients', 'bookings', userId],
    queryFn: () =>
      fetchAllPages((pageNumber) =>
        bookingsApi.listBookings({ doctorUserId: userId ?? '', pageNumber, pageSize: DOCTOR_PAGE_SIZE }),
      ),
    enabled: isDoctor && userId != null,
  });

  const doctorReports = useQuery({
    queryKey: ['hospital-bookings', 'doctor-patients', 'reports', userId],
    queryFn: () =>
      fetchAllPages((pageNumber) =>
        visitsApi.listVisitReports({
          doctorUserId: userId ?? '',
          status: 'Completed',
          pageNumber,
          pageSize: DOCTOR_PAGE_SIZE,
        }),
      ),
    enabled: isDoctor && userId != null,
  });

  const doctorPatients = useMemo<DoctorPatientOption[]>(() => {
    if (!isDoctor) return [];
    const byId = new Map<string, string>();
    // First non-null name wins; a nameless patient falls back to the
    // short id (same precedent as BookingDetailPage).
    const add = (id: string, name: string | null) => {
      const existing = byId.get(id);
      if (existing === undefined) byId.set(id, name ?? shortId(id));
      else if (name !== null && existing === shortId(id)) byId.set(id, name);
    };
    for (const b of doctorBookings.data ?? []) add(b.patientId, b.patientName);
    for (const r of doctorReports.data ?? []) add(r.patientId, r.patientName);
    return [...byId.entries()]
      .map(([patientId, name]) => ({ patientId, name }))
      .sort((a, b) => a.name.localeCompare(b.name));
  }, [isDoctor, doctorBookings.data, doctorReports.data]);

  // Nurse: one server page at a time.
  const list = useQuery({
    queryKey: ['hospital-bookings', 'patient-visits', patientId, pageNumber],
    queryFn: () => visitsApi.listPatientVisits(patientId, { pageNumber, pageSize: PAGE_SIZE }),
    enabled: patientId.trim() !== '' && !isDoctor,
  });

  // Doctor: fetch ALL pages, then filter to his own visits client-side.
  // Server totals are unfiltered, so single-page server paging would be
  // wrong — and the filter runs before render, never hide-after-render.
  const allVisits = useQuery({
    queryKey: ['hospital-bookings', 'patient-visits-all', patientId, userId],
    queryFn: async () => {
      const all = await fetchAllPages((pageNumber) =>
        visitsApi.listPatientVisits(patientId, { pageNumber, pageSize: DOCTOR_PAGE_SIZE }),
      );
      return all.filter((v) => v.doctorUserId === userId);
    },
    enabled: isDoctor && patientId.trim() !== '' && userId != null,
  });

  const search = () => {
    setPatientId(patientIdInput.trim());
    setPageNumber(1);
  };

  const ownVisits = allVisits.data ?? [];
  const items: PatientVisitRow[] = isDoctor
    ? ownVisits.slice((pageNumber - 1) * PAGE_SIZE, pageNumber * PAGE_SIZE)
    : list.data?.items ?? [];
  const totalCount = isDoctor ? ownVisits.length : list.data?.totalCount ?? 0;
  const totalPages = isDoctor
    ? Math.ceil(ownVisits.length / PAGE_SIZE)
    : list.data?.totalPages ?? 0;
  const displayPage = isDoctor ? pageNumber : list.data?.pageNumber ?? pageNumber;
  const hasNext = isDoctor
    ? pageNumber < totalPages
    : list.data
      ? list.data.pageNumber < list.data.totalPages
      : false;
  const hasPrev = isDoctor ? pageNumber > 1 : list.data ? list.data.pageNumber > 1 : false;
  const isLoading = isDoctor ? allVisits.isLoading : list.isLoading;
  const isError = isDoctor ? allVisits.isError : list.isError;
  const isSuccess = isDoctor ? allVisits.isSuccess : list.isSuccess;
  const isFetching = isDoctor ? allVisits.isFetching : list.isFetching;
  const refetch = isDoctor ? allVisits.refetch : list.refetch;
  const error = isDoctor ? allVisits.error : list.error;
  // 403 FORBIDDEN = no active care relationship with this patient (handler
  // check). Other 403 codes (subscription, module) keep their own message.
  const noCareRelationship =
    error instanceof ApiError && error.status === 403 && error.code === 'FORBIDDEN';
  const pickerError = isDoctor ? (doctorBookings.error ?? doctorReports.error) : null;

  const columns: Column<PatientVisitRow>[] = [
    {
      id: 'visitDate',
      header: t('hospitalBookings.patientVisits.columns.visitDate'),
      nowrap: true,
      sortValue: (v) => Date.parse(v.visitDateUtc),
      render: (v) => <Box component="span" sx={numericSx}>{formatDateTime(v.visitDateUtc, language)}</Box>,
    },
    {
      id: 'bookingNumber',
      header: t('hospitalBookings.patientVisits.columns.bookingNumber'),
      nowrap: true,
      render: (v) => <Box component="span" dir="ltr" sx={numericSx}>{v.bookingNumber || '—'}</Box>,
    },
    {
      id: 'hospital',
      header: t('hospitalBookings.patientVisits.columns.hospital'),
      render: (v) => [v.hospitalName, v.departmentName].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'doctor',
      header: t('hospitalBookings.patientVisits.columns.doctor'),
      render: (v) => [v.doctorName, v.specialty].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'diagnosis',
      header: t('hospitalBookings.patientVisits.columns.diagnosis'),
      render: (v) => (
        <Typography
          variant="body2"
          sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 320 }}
        >
          {v.diagnosis || '—'}
        </Typography>
      ),
    },
    {
      id: 'prescription',
      header: t('hospitalBookings.patientVisits.columns.prescription'),
      nowrap: true,
      render: (v) => (
        <Box component="span" dir="ltr" sx={numericSx}>{v.prescription?.prescriptionNumber ?? '—'}</Box>
      ),
    },
    // Print: Doctor only (HospitalVisitPrint), and only his own visits —
    // the handler answers 404 for another doctor's visit.
    ...(isDoctor
      ? [
          {
            id: 'print',
            header: t('hospitalBookings.patientVisits.columns.print'),
            render: (v: PatientVisitRow) =>
              v.doctorUserId === userId ? (
                <VisitPrintMenu
                  visitId={v.visitId}
                  bookingNumber={v.bookingNumber || null}
                  prescriptionNumber={v.prescription?.prescriptionNumber ?? null}
                />
              ) : null,
          } satisfies Column<PatientVisitRow>,
        ]
      : []),
  ];

  const pagination = isSuccess && totalPages > 0 && (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || isFetching}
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
        disabled={!hasNext || isFetching}
        onClick={() => setPageNumber((p) => p + 1)}
      >
        {t('consultation.list.next')}
      </Button>
    </Box>
  );

  // The picker value is the selected option only when the current id is
  // one of his patients — a deep-linked id that is not his never joins
  // the picker.
  const selectedPatient = doctorPatients.find((o) => o.patientId === patientIdInput) ?? null;

  return (
    <>
      <PageHeader
        title={t('hospitalBookings.patientVisits.title')}
        subtitle={t('visitsExtra.patientVisits.subtitle')}
      />

      <FilterBar sx={{ gap: 1.5 }}>
          <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, alignItems: { sm: 'flex-start' }, width: '100%', maxWidth: 640 }}>
            {isDoctor ? (
              <Autocomplete
                size="small"
                options={doctorPatients}
                getOptionLabel={(o) => o.name}
                isOptionEqualToValue={(o, v) => o.patientId === v.patientId}
                value={selectedPatient}
                onChange={(_, option) => {
                  setPatientIdInput(option?.patientId ?? '');
                  setPatientId(option?.patientId ?? '');
                  setPageNumber(1);
                }}
                loading={doctorBookings.isLoading || doctorReports.isLoading}
                renderInput={(params) => (
                  <TextField
                    {...params}
                    label={t('hospitalBookings.patientVisits.patientPickerLabel')}
                    placeholder={t('hospitalBookings.patientVisits.patientPickerPlaceholder')}
                  />
                )}
                renderOption={(props, option) => (
                  <li {...props} key={option.patientId}>
                    <Box sx={{ display: 'flex', flexDirection: 'column' }}>
                      <Typography variant="body2">{option.name}</Typography>
                      <Typography variant="caption" sx={{ color: 'text.secondary' }} dir="ltr">
                        {shortId(option.patientId)}
                      </Typography>
                    </Box>
                  </li>
                )}
                fullWidth
              />
            ) : (
              <TextField
                size="small"
                label={t('hospitalBookings.patientVisits.patientId')}
                placeholder={t('hospitalBookings.patientVisits.patientIdPlaceholder')}
                value={patientIdInput}
                onChange={(e) => setPatientIdInput(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Enter') search();
                }}
                fullWidth
                slotProps={{ htmlInput: { dir: 'ltr' } }}
              />
            )}
            <Button
              variant="contained"
              disabled={patientIdInput.trim() === '' || isFetching}
              onClick={search}
              sx={{ flexShrink: 0, height: 40, minWidth: 96, mt: { sm: '24px' } }}
            >
              {t('hospitalBookings.patientVisits.search')}
            </Button>
          </Stack>
          {pickerError && (
            <Alert
              severity="error"
              variant="outlined"
              action={
                <Button
                  color="inherit"
                  size="small"
                  onClick={() => {
                    if (doctorBookings.isError) void doctorBookings.refetch();
                    if (doctorReports.isError) void doctorReports.refetch();
                  }}
                >
                  {t('common.retry')}
                </Button>
              }
            >
              {t('visitsExtra.patientVisits.patientsLoadFailed')} {apiErrorMessage(pickerError, t)}
            </Alert>
          )}
          {isDoctor && (
            <Box sx={{ display: 'flex', gap: 1, alignItems: 'flex-start', color: 'text.secondary' }}>
              <InfoOutlined aria-hidden sx={{ fontSize: 18, mt: 0.25 }} />
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                {t('hospitalBookings.patientVisits.doctorOnlyNote')}
              </Typography>
            </Box>
          )}
      </FilterBar>

      {patientId.trim() === '' && (
        <EmptyState
          title={
            isDoctor
              ? t('hospitalBookings.patientVisits.doctorSelectPatient')
              : t('hospitalBookings.patientVisits.enterPatientId')
          }
          minHeight={160}
        />
      )}
      {patientId.trim() !== '' && isLoading && <LoadingState minHeight={220} />}
      {patientId.trim() !== '' && isError && noCareRelationship && (
        <Alert severity="info" variant="outlined">
          {t('visitsExtra.patientVisits.careRelationshipRequired')}
        </Alert>
      )}
      {patientId.trim() !== '' && isError && !noCareRelationship && (
        <ErrorState description={apiErrorMessage(error, t)} onRetry={() => void refetch()} />
      )}
      {patientId.trim() !== '' && isSuccess && (
        <DataTable
          columns={columns}
          rows={items}
          getRowId={(v) => v.visitId}
          fetching={isFetching}
          caption={t('hospitalBookings.patientVisits.title')}
          emptyTitle={
            isDoctor
              ? t('hospitalBookings.patientVisits.doctorEmpty')
              : t('hospitalBookings.patientVisits.empty')
          }
          emptyDescription={
            isDoctor
              ? t('hospitalBookings.patientVisits.doctorEmptyDescription')
              : t('hospitalBookings.patientVisits.emptyDescription')
          }
          footer={pagination}
        />
      )}

    </>
  );
}
