import { useMemo } from 'react';
import { Box, Button, InputAdornment, Link as MuiLink, Skeleton, Stack, TextField, Typography } from '@mui/material';
import Search from '@mui/icons-material/Search';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useQueries } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { EmptyState } from '@/shared/components/EmptyState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { isConsultantRole } from '@/features/access-control/policy';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
import { consultationKeys } from '../api/consultantApi';
import {
  consultationApi,
  type ConsultationDetailResponse,
  type ConsultationResponse,
} from '../api/consultationApi';
import { useConsultationList } from '../hooks/useConsultations';
import { CONSULTATION_STATUS_LOOK, ConsultationStatusChip } from '../components/ConsultationStatusChip';

const PAGE_SIZE = 20;

/**
 * History — closed consultations (the old project's history table) on
 * the REAL list API. The backend list takes ONE status per request
 * (`ConsultationStatus? status` — GetMyConsultations filters to exactly
 * that status), so the default "closed" view (Completed + Cancelled) is
 * two parallel queries whose pages are merged and sorted by close time;
 * each single-status filter is one query with the server's own paging.
 *
 * The recommendation summary and the duration are NOT on the list DTO,
 * so each visible row fetches its detail (the same N+1 the messages
 * page pays; BACKEND_FIXES.md, "Design reference (old project)").
 * Duration is computed honestly from real timestamps only: chat-room
 * open duration (`closedAtUtc - openedAtUtc`), else the video
 * `durationSeconds`, else "—". No duration is ever invented. The
 * "closed" column shows the completion time, else the cancellation
 * time (`cancelledAtUtc` on the list DTO).
 */
type HistoryFilter = 'closed' | 'Completed' | 'Cancelled';
const HISTORY_FILTERS: readonly HistoryFilter[] = ['closed', 'Completed', 'Cancelled'];

export function HistoryPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const navigate = useNavigate();
  // Filters live in the URL (?status=…&q=…&page=…); `page` sits with them
  // so a status change and the page reset land in ONE URL update.
  const { filters, setFilter, setFilters, clear } = useUrlFilters({ status: 'closed', q: '', page: 1 });
  const statusFilter: HistoryFilter = (HISTORY_FILTERS as readonly string[]).includes(filters.status)
    ? (filters.status as HistoryFilter)
    : 'closed';
  const pageNumber = Math.max(1, Math.floor(filters.page) || 1);
  const query = filters.q;
  const setPageNumber = (p: number) => setFilter('page', Math.max(1, p));
  const filtersActive = statusFilter !== 'closed' || query.trim() !== '';

  const changeStatus = (next: HistoryFilter) => setFilters({ status: next, page: 1 });

  const completedList = useConsultationList({ status: 'Completed', pageNumber, pageSize: PAGE_SIZE });
  const cancelledList = useConsultationList({ status: 'Cancelled', pageNumber, pageSize: PAGE_SIZE });

  const closedItems = useMemo(() => {
    if (statusFilter !== 'closed') return null;
    const merged = [...(completedList.data?.items ?? []), ...(cancelledList.data?.items ?? [])];
    merged.sort((a, b) => closedTime(b) - closedTime(a));
    return merged;
  }, [statusFilter, completedList.data, cancelledList.data]);

  // Normalized view: the render below only talks to `list`, whether it
  // is one server query (single status) or the merged closed view
  // (totals summed, pages the max of the two — a merged page is page N
  // of each status, sorted by close time).
  const list =
    statusFilter === 'closed'
      ? {
          data:
            closedItems === null
              ? undefined
              : {
                  items: closedItems,
                  totalCount:
                    (completedList.data?.totalCount ?? 0) + (cancelledList.data?.totalCount ?? 0),
                  pageNumber,
                  pageSize: PAGE_SIZE,
                  totalPages: Math.max(
                    completedList.data?.totalPages ?? 0,
                    cancelledList.data?.totalPages ?? 0,
                  ),
                },
          isLoading: completedList.isLoading || cancelledList.isLoading,
          isError: completedList.isError || cancelledList.isError,
          isSuccess: completedList.isSuccess && cancelledList.isSuccess,
          isFetching: completedList.isFetching || cancelledList.isFetching,
          error: completedList.error ?? cancelledList.error,
          refetch: () => Promise.all([completedList.refetch(), cancelledList.refetch()]),
        }
      : statusFilter === 'Completed'
        ? completedList
        : cancelledList;
  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  const displayPage = list.data?.pageNumber ?? pageNumber;

  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && isConsultantRole(role);

  // Per-row detail for the recommendation summary + duration. Shares the
  // detail query cache with the detail page (same key).
  const details = useQueries({
    queries: items.map((c) => ({
      queryKey: consultationKeys.detail(c.id),
      queryFn: () => consultationApi.getConsultation(c.id),
    })),
  });
  const detailById = useMemo(() => {
    const map = new Map<string, ConsultationDetailResponse>();
    items.forEach((c, i) => {
      const data = details[i]?.data;
      if (data) map.set(c.id, data);
    });
    return map;
  }, [items, details]);
  const detailPending = (id: string) => {
    const index = items.findIndex((c) => c.id === id);
    return index >= 0 && details[index]?.isPending;
  };

  // Client-side search over the loaded page only (id, patient id,
  // complaint, or recommendation summary).
  const needle = query.trim().toLowerCase();
  const filtered = useMemo(
    () =>
      needle
        ? items.filter((c) => {
            const summary = detailById.get(c.id)?.prescription?.clinicalDiagnosisSummary ?? '';
            return (
              shortId(c.id).toLowerCase().includes(needle) ||
              c.id.toLowerCase().includes(needle) ||
              shortId(c.patientId).toLowerCase().includes(needle) ||
              c.patientId.toLowerCase().includes(needle) ||
              (c.chiefComplaintAndSymptoms ?? '').toLowerCase().includes(needle) ||
              summary.toLowerCase().includes(needle)
            );
          })
        : items,
    [items, needle, detailById],
  );
  const searching = needle.length > 0;

  const durationOf = (c: ConsultationResponse): string | null => {
    const d = detailById.get(c.id);
    if (!d) return null;
    const room = d.chatRoom;
    if (room?.openedAtUtc && room.closedAtUtc) {
      const minutes = Math.round((Date.parse(room.closedAtUtc) - Date.parse(room.openedAtUtc)) / 60000);
      if (Number.isFinite(minutes) && minutes >= 0) return t('consultation.history.minutes', { count: minutes });
    }
    const seconds = d.videoSession?.durationSeconds;
    if (seconds !== null && seconds !== undefined) {
      return t('consultation.history.minutes', { count: Math.round(seconds / 60) });
    }
    return '—';
  };

  const columns: Column<ConsultationResponse>[] = [
    {
      id: 'id',
      header: t('consultation.history.columns.id'),
      nowrap: true,
      render: (c) => (
        <MuiLink
          component={RouterLink}
          to={`/app/consultations/${c.id}`}
          aria-label={t('consultation.history.openCase', { id: shortId(c.id) })}
          sx={{ ...numericSx, fontWeight: 600, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
        >
          <Box component="span" dir="ltr">{shortId(c.id)}</Box>
        </MuiLink>
      ),
    },
    {
      id: 'patient',
      header: t('consultation.history.columns.patient'),
      nowrap: true,
      render: (c) => (
        <Box component="span" sx={numericSx}>
          {t('consultation.list.patientId', { id: shortId(c.patientId) })}
        </Box>
      ),
    },
    {
      id: 'summary',
      header: t('consultation.history.columns.summary'),
      render: (c) => {
        if (detailPending(c.id)) return <Skeleton width={180} />;
        const summary = detailById.get(c.id)?.prescription?.clinicalDiagnosisSummary;
        return (
          <Typography
            variant="body2"
            sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 320, color: summary ? 'text.primary' : 'text.secondary' }}
          >
            {summary ?? t('consultation.history.noRecommendation')}
          </Typography>
        );
      },
    },
    {
      id: 'closed',
      header: t('consultation.history.columns.closed'),
      nowrap: true,
      sortValue: (c) => Date.parse(c.completedAtUtc ?? c.cancelledAtUtc ?? ''),
      render: (c) => (
        <Box component="span" sx={numericSx}>
          {formatDateTime(c.completedAtUtc ?? c.cancelledAtUtc, language)}
        </Box>
      ),
    },
    {
      id: 'duration',
      header: t('consultation.history.columns.duration'),
      nowrap: true,
      numeric: true,
      render: (c) => {
        if (detailPending(c.id)) return <Skeleton width={60} sx={{ display: 'inline-block' }} />;
        return durationOf(c) ?? '—';
      },
    },
    {
      id: 'status',
      header: t('consultation.history.columns.status'),
      nowrap: true,
      render: (c) => <ConsultationStatusChip status={c.status} />,
    },
  ];

  const pagination = list.isSuccess && totalPages > 0 && (
    <Pager
      pageNumber={displayPage}
      totalPages={totalPages}
      totalCount={totalCount}
      disabled={list.isFetching}
      onChange={setPageNumber}
    />
  );

  return (
    <>
      <PageHeader
        title={t('consultation.history.title')}
        subtitle={t('consultation.history.subtitle')}
      />
      <FilterBar
        direction={{ xs: 'column', md: 'row' }}
        sx={{ gap: 1.5, alignItems: { md: 'flex-start' } }}
        onClear={clear}
        canClear={filtersActive}
      >
        <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', flex: 1 }} role="group" aria-label={t('consultation.list.filterLabel')}>
          <FilterChip
            label={t('consultation.history.filters.closed')}
            selected={statusFilter === 'closed'}
            onClick={() => changeStatus('closed')}
          />
          {(['Completed', 'Cancelled'] as const).map((s) => (
            <FilterChip
              key={s}
              label={t(`consultation.status.${s}`)}
              indicator={CONSULTATION_STATUS_LOOK[s].shape}
              tone={CONSULTATION_STATUS_LOOK[s].tone}
              selected={statusFilter === s}
              onClick={() => changeStatus(s)}
            />
          ))}
        </Stack>
        <TextField
          size="small"
          label={t('consultation.history.search')}
          placeholder={t('consultation.history.searchPlaceholder')}
          value={query}
          onChange={(e) => setFilter('q', e.target.value)}
          slotProps={{
            input: {
              startAdornment: (
                <InputAdornment position="start">
                  <Search fontSize="small" sx={{ color: 'text.secondary' }} />
                </InputAdornment>
              ),
            },
          }}
          sx={{ width: { xs: '100%', md: 300 }, flexShrink: 0 }}
        />
      </FilterBar>

      {list.isLoading && <LoadingState minHeight={220} />}
      {list.isError && noProfile && (
        <EmptyState
          title={t('consultation.list.noProfile')}
          action={
            <Button component={RouterLink} to="/app/availability" variant="contained">
              {t('consultation.list.createProfileLink')}
            </Button>
          }
        />
      )}
      {list.isError && !noProfile && <ErrorState onRetry={() => void list.refetch()} />}
      {list.isSuccess && (
        <DataTable
          columns={columns}
          rows={filtered}
          getRowId={(c) => c.id}
          fetching={list.isFetching}
          caption={t('consultation.history.title')}
          onRowClick={(c) => navigate(`/app/consultations/${c.id}`)}
          renderCard={(c) => {
            const summary = detailById.get(c.id)?.prescription?.clinicalDiagnosisSummary;
            return (
              <Stack sx={{ gap: 0.75 }}>
                <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25 }}>
                  <Box sx={{ flex: 1, minWidth: 0 }}>
                    <MuiLink
                      component={RouterLink}
                      to={`/app/consultations/${c.id}`}
                      sx={{ ...numericSx, fontWeight: 600, textDecoration: 'none' }}
                    >
                      <Box component="span" dir="ltr">{shortId(c.id)}</Box>
                    </MuiLink>
                    <Typography variant="caption" component="div" sx={{ ...numericSx, color: 'text.secondary' }}>
                      {t('consultation.list.patientId', { id: shortId(c.patientId) })}
                    </Typography>
                  </Box>
                  <ConsultationStatusChip status={c.status} />
                </Box>
                <Typography variant="body2" sx={{ color: summary ? 'text.primary' : 'text.secondary' }}>
                  {summary ?? t('consultation.history.noRecommendation')}
                </Typography>
                <Box sx={{ ...numericSx, display: 'flex', gap: 2, flexWrap: 'wrap', fontSize: 13, color: 'text.secondary' }}>
                  <span>{formatDateTime(c.completedAtUtc ?? c.cancelledAtUtc, language)}</span>
                  <span>{durationOf(c) ?? '—'}</span>
                </Box>
              </Stack>
            );
          }}
          footer={pagination}
          defaultSort={{ id: 'closed', dir: 'desc' }}
          emptyTitle={searching ? t('consultation.history.emptyFilteredTitle') : t('consultation.history.emptyTitle')}
          emptyDescription={
            searching
              ? t('consultation.history.emptyFilteredBody')
              : statusFilter === 'closed'
                ? t('consultation.history.emptyBody')
                : t('consultation.history.emptyStatusBody', { status: t(`consultation.status.${statusFilter}`) })
          }
          emptyAction={
            filtersActive ? (
              <Button variant="outlined" onClick={clear}>
                {t('uiCommon.clearFilters')}
              </Button>
            ) : undefined
          }
        />
      )}
    </>
  );
}

/** Close time of a row: completion time, else cancellation time, else request time. */
function closedTime(c: ConsultationResponse): number {
  return Date.parse(c.completedAtUtc ?? c.cancelledAtUtc ?? c.requestedAtUtc);
}
