import { useMemo, useState, type ReactNode } from 'react';
import {
  Box,
  Button,
  Link as MuiLink,
  Stack,
  Typography,
} from '@mui/material';
import EventOutlined from '@mui/icons-material/EventOutlined';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { PageHeader } from '@/shared/components/PageHeader';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { bookingsApi } from '../api/bookingsApi';
import { visitsApi } from '../api/visitsApi';
import type { BookingResponse, VisitReportItemResponse } from '../api/types';
import { BookingStatusChip } from './BookingsPage';
import { PersonCell } from '@/shared/components/PersonCell';

const PAGE_SIZE = 20;

/** Which closed-work kind the doctor is looking at. */
type DoctorHistoryFilter = 'all' | 'visit' | 'cancelled';

/**
 * One row of the doctor's closed work, normalized from the two source
 * shapes so the table only talks to `DoctorHistoryRow`.
 *
 * - Completed visit: a `VisitReportItemResponse` with `status:
 *   'Completed'` (one row per booking, spec §8.7 — a completed booking
 *   always has a visit; rows without `visitId`/`completedAtUtc` are
 *   still dropped defensively, they are not closed work).
 * - Cancelled booking: a `BookingResponse` with `status: 'Cancelled'`
 *   (spec §6.2).
 */
interface DoctorHistoryRow {
  bookingId: string;
  bookingNumber: string;
  hospitalName: string;
  departmentName: string;
  patientName: string | null;
  diagnosis: string | null;
  kind: 'visit' | 'cancelled';
  /** Close time: `completedAtUtc` for a visit, `cancelledAtUtc` for a cancelled booking. */
  closedAt: string;
  scheduledStartUtc: string;
}

function visitRow(r: VisitReportItemResponse): DoctorHistoryRow | null {
  if (r.visitId === null && r.completedAtUtc === null) return null;
  return {
    bookingId: r.bookingId,
    bookingNumber: r.bookingNumber,
    hospitalName: r.hospitalName,
    departmentName: r.departmentName,
    patientName: r.patientName,
    diagnosis: r.diagnosis,
    kind: 'visit',
    closedAt: r.completedAtUtc ?? r.scheduledStartUtc,
    scheduledStartUtc: r.scheduledStartUtc,
  };
}

function cancelledRow(b: BookingResponse): DoctorHistoryRow {
  return {
    bookingId: b.id,
    bookingNumber: b.bookingNumber,
    hospitalName: b.hospitalName,
    departmentName: b.departmentName,
    patientName: b.patientName,
    diagnosis: null,
    kind: 'cancelled',
    closedAt: b.cancelledAtUtc ?? b.scheduledStartUtc,
    scheduledStartUtc: b.scheduledStartUtc,
  };
}

/** Close time, newest first. The sort is stable, so rows keep their server order within each source list (spec §13 A15). */
function closedTime(row: DoctorHistoryRow): number {
  return Date.parse(row.closedAt);
}

/**
 * The doctor's OWN history (spec §8.7 + §6.2) — his completed hospital
 * visits + his cancelled bookings. This is DIFFERENT from the
 * consultant's HistoryPage (completed/cancelled consultations) and
 * stays hidden from the consultant: no consultation content, no
 * accept/reject actions, hospital visits + cancelled bookings only.
 *
 * The backend takes ONE status per request, so the default "closed"
 * view (all) is two parallel queries whose pages are merged and sorted
 * by close time (the same shape as the consultant HistoryPage); each
 * single-kind filter is one query with the server's own paging. The
 * doctor id comes from the session user (same pattern as BookingsPage:
 * the doctor filter is forced to self — the backend would scope a
 * Doctor to their own rows anyway when no `doctorUserId` is sent).
 *
 * Each row links to the booking detail
 * (`/app/hospital-bookings/bookings/:id`).
 */
export function DoctorHistoryPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const doctorId = useAuthStore((s) => s.user?.id);
  const navigate = useNavigate();
  const [pageNumber, setPageNumber] = useState(1);
  // The kind filter lives in the URL (?kind=visit|cancelled) so a filtered view survives a reload.
  const { filters, setFilter } = useUrlFilters({ kind: 'all' });
  const filter: DoctorHistoryFilter = filters.kind === 'visit' || filters.kind === 'cancelled' ? filters.kind : 'all';

  const changeFilter = (next: DoctorHistoryFilter) => {
    setFilter('kind', next);
    setPageNumber(1);
  };

  const visits = useQuery({
    queryKey: ['hospital-bookings', 'doctor-history', 'visits', doctorId, pageNumber],
    queryFn: () =>
      visitsApi.listVisitReports({
        doctorUserId: doctorId,
        status: 'Completed',
        pageNumber,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(doctorId),
  });

  const cancelled = useQuery({
    queryKey: ['hospital-bookings', 'doctor-history', 'cancelled', doctorId, pageNumber],
    queryFn: () =>
      bookingsApi.listBookings({
        doctorUserId: doctorId,
        status: 'Cancelled',
        pageNumber,
        pageSize: PAGE_SIZE,
      }),
    enabled: Boolean(doctorId),
  });

  const mergedItems = useMemo(() => {
    if (filter !== 'all') return null;
    const visitRows = (visits.data?.items ?? []).flatMap((r) => {
      const row = visitRow(r);
      return row === null ? [] : [row];
    });
    const cancelledRows = (cancelled.data?.items ?? []).map(cancelledRow);
    const merged = [...visitRows, ...cancelledRows];
    merged.sort((a, b) => closedTime(b) - closedTime(a));
    return merged;
  }, [filter, visits.data, cancelled.data]);

  // Normalized view: the render below only talks to `list`, whether it
  // is one server query (single kind) or the merged closed view
  // (totals summed, pages the max of the two — a merged page is page N
  // of each kind, sorted by close time).
  const list =
    filter === 'all'
      ? {
          data:
            mergedItems === null
              ? undefined
              : {
                  items: mergedItems,
                  totalCount:
                    (visits.data?.totalCount ?? 0) + (cancelled.data?.totalCount ?? 0),
                  pageNumber,
                  pageSize: PAGE_SIZE,
                  totalPages: Math.max(
                    visits.data?.totalPages ?? 0,
                    cancelled.data?.totalPages ?? 0,
                  ),
                },
          isLoading: visits.isLoading || cancelled.isLoading,
          isError: visits.isError || cancelled.isError,
          isSuccess: visits.isSuccess && cancelled.isSuccess,
          isFetching: visits.isFetching || cancelled.isFetching,
          error: visits.error ?? cancelled.error,
          refetch: () => Promise.all([visits.refetch(), cancelled.refetch()]),
        }
      : filter === 'visit'
        ? {
            data: visits.data
              ? {
                  items: (visits.data.items ?? []).flatMap((r) => {
                    const row = visitRow(r);
                    return row === null ? [] : [row];
                  }),
                  totalCount: visits.data.totalCount,
                  pageNumber,
                  pageSize: PAGE_SIZE,
                  totalPages: visits.data.totalPages,
                }
              : undefined,
            isLoading: visits.isLoading,
            isError: visits.isError,
            isSuccess: visits.isSuccess,
            isFetching: visits.isFetching,
            error: visits.error,
            refetch: () => visits.refetch(),
          }
        : {
            data: cancelled.data
              ? {
                  items: (cancelled.data.items ?? []).map(cancelledRow),
                  totalCount: cancelled.data.totalCount,
                  pageNumber,
                  pageSize: PAGE_SIZE,
                  totalPages: cancelled.data.totalPages,
                }
              : undefined,
            isLoading: cancelled.isLoading,
            isError: cancelled.isError,
            isSuccess: cancelled.isSuccess,
            isFetching: cancelled.isFetching,
            error: cancelled.error,
            refetch: () => cancelled.refetch(),
          };
  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  const displayPage = list.data?.pageNumber ?? pageNumber;
  const hasNext = displayPage < totalPages;
  const hasPrev = displayPage > 1;

  // Spec §13 A20: surface the server message + code when a list call
  // fails (e.g. INVALID_STATUS_TRANSITION / RESOURCE_NOT_FOUND),
  // instead of only the generic error title.
  const errorDescription =
    list.error instanceof ApiError
      ? list.error.code
        ? `${list.error.code} — ${list.error.message}`
        : list.error.message
      : undefined;

  const columns: Column<DoctorHistoryRow>[] = [
    {
      id: 'bookingNumber',
      header: t('hospitalBookings.doctorHistory.columns.bookingNumber'),
      nowrap: true,
      render: (row) => (
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25 }}>
          <MuiLink
            component={RouterLink}
            to={`/app/hospital-bookings/bookings/${row.bookingId}`}
            aria-label={t('hospitalBookings.doctorHistory.openBooking', { id: row.bookingNumber })}
            sx={{ ...numericSx, fontWeight: 600, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
          >
            <Box component="span" dir="ltr">{row.bookingNumber}</Box>
          </MuiLink>
        </Box>
      ),
    },
    {
      id: 'patient',
      header: t('hospitalBookings.doctorHistory.columns.patient'),
      nowrap: true,
      render: (row) => <PersonCell name={row.patientName}>{row.patientName ?? '—'}</PersonCell>,
    },
    {
      id: 'hospital',
      header: t('hospitalBookings.doctorHistory.columns.hospital'),
      render: (row) =>
        [row.hospitalName, row.departmentName].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'diagnosis',
      header: t('hospitalBookings.doctorHistory.columns.diagnosis'),
      render: (row) => (
        <Typography
          variant="body2"
          sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 240 }}
        >
          {row.diagnosis ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'closedAt',
      header: t('hospitalBookings.doctorHistory.columns.closedAt'),
      nowrap: true,
      render: (row) => (
        <Meta icon={<EventOutlined />} text={formatDateTime(row.closedAt, language)} />
      ),
    },
    {
      id: 'status',
      header: t('hospitalBookings.doctorHistory.columns.status'),
      nowrap: true,
      render: (row) => (
        <BookingStatusChip status={row.kind === 'visit' ? 'Completed' : 'Cancelled'} />
      ),
    },
  ];

  const pagination = list.isSuccess && totalPages > 0 && (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || list.isFetching}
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
        disabled={!hasNext || list.isFetching}
        onClick={() => setPageNumber((p) => p + 1)}
      >
        {t('consultation.list.next')}
      </Button>
    </Box>
  );

  return (
    <>
      <PageHeader
        title={t('hospitalBookings.doctorHistory.title')}
        subtitle={t('hospitalBookings.doctorHistory.subtitle')}
      />

      <FilterBar direction="row" sx={{ gap: 1, flexWrap: 'wrap' }} role="group" aria-label={t('hospitalBookings.doctorHistory.filters.label')}>
        <FilterChip
          label={t('hospitalBookings.doctorHistory.filters.all')}
          selected={filter === 'all'}
          testId="doctor-history-filter-all"
          onClick={() => changeFilter('all')}
        />
        <FilterChip
          label={t('hospitalBookings.doctorHistory.filters.completed')}
          selected={filter === 'visit'}
          indicator="dot"
          tone="success"
          testId="doctor-history-filter-visit"
          onClick={() => changeFilter('visit')}
        />
        <FilterChip
          label={t('hospitalBookings.doctorHistory.filters.cancelled')}
          selected={filter === 'cancelled'}
          indicator="square"
          tone="neutral"
          testId="doctor-history-filter-cancelled"
          onClick={() => changeFilter('cancelled')}
        />
      </FilterBar>

      {!doctorId && (
        <Typography variant="body1">{t('hospitalBookings.doctorHistory.noSession')}</Typography>
      )}

      {doctorId && list.isLoading && <LoadingState minHeight={220} />}
      {doctorId && list.isError && (
        <ErrorState description={errorDescription} onRetry={() => void list.refetch()} />
      )}
      {doctorId && list.isSuccess && (
        <DataTable
          columns={columns}
          rows={items}
          getRowId={(row) => row.bookingId}
          fetching={list.isFetching}
          caption={t('hospitalBookings.doctorHistory.title')}
          onRowClick={(row) => navigate(`/app/hospital-bookings/bookings/${row.bookingId}`)}
          renderCard={(row) => {
            const completed = row.kind === 'visit';
            return (
              <Stack sx={{ gap: 1 }}>
                <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25 }}>
                  <Box sx={{ flex: 1, minWidth: 0 }}>
                    <MuiLink
                      component={RouterLink}
                      to={`/app/hospital-bookings/bookings/${row.bookingId}`}
                      sx={{ ...numericSx, fontWeight: 600, textDecoration: 'none' }}
                    >
                      <Box component="span" dir="ltr">{row.bookingNumber}</Box>
                    </MuiLink>
                    <Typography variant="body2" component="div" sx={{ color: 'text.secondary' }}>
                      {row.patientName ?? '—'}
                    </Typography>
                  </Box>
                  <BookingStatusChip status={completed ? 'Completed' : 'Cancelled'} />
                </Box>
                {row.diagnosis && (
                  <Typography variant="body2" dir="auto" sx={{ ps: 1.25, borderInlineStart: '2px solid', borderColor: 'divider' }}>
                    {row.diagnosis}
                  </Typography>
                )}
                <Box sx={{ display: 'flex', gap: 2, flexWrap: 'wrap' }}>
                  <Meta icon={<EventOutlined />} text={formatDateTime(row.closedAt, language)} />
                </Box>
              </Stack>
            );
          }}
          footer={pagination}
          emptyTitle={t('hospitalBookings.doctorHistory.emptyTitle')}
          emptyDescription={
            filter === 'all'
              ? t('hospitalBookings.doctorHistory.emptyBody')
              : filter === 'visit'
                ? t('hospitalBookings.doctorHistory.emptyVisitBody')
                : t('hospitalBookings.doctorHistory.emptyCancelledBody')
          }
        />
      )}
    </>
  );
}

/** Small icon + text pair for dates. */
function Meta({ icon, text }: { icon: ReactNode; text: string }) {
  return (
    <Box sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.75, color: 'text.secondary', '& svg': { fontSize: 16 } }}>
      {icon}
      <Typography variant="body2" component="span" sx={{ ...numericSx, color: 'text.primary' }}>
        {text}
      </Typography>
    </Box>
  );
}
