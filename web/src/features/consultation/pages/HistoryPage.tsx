import { useMemo, useState } from 'react';
import {
  Box,
  Button,
  Card,
  CardContent,
  Link as MuiLink,
  Skeleton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import Search from '@mui/icons-material/Search';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useQueries } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { consultationKeys } from '../api/pharmacistApi';
import {
  consultationApi,
  hasNextPage,
  hasPreviousPage,
  type ConsultationDetailResponse,
  type ConsultationResponse,
} from '../api/consultationApi';
import { useConsultationList } from '../hooks/useConsultations';
import { ConsultationStatusChip } from '../components/ConsultationStatusChip';

const PAGE_SIZE = 20;

/**
 * History — closed consultations (the old project's history table) on
 * the REAL list API with status filter Completed.
 *
 * The recommendation summary and the duration are NOT on the list DTO,
 * so each visible row fetches its detail (the same N+1 the messages
 * page pays; BACKEND_FIXES.md, "Design reference (old project)").
 * Duration is computed honestly from real timestamps only: chat-room
 * open duration (`closedAtUtc - openedAtUtc`), else the video
 * `durationSeconds`, else "—". No duration is ever invented.
 */
export function HistoryPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const navigate = useNavigate();
  const [pageNumber, setPageNumber] = useState(1);
  const [query, setQuery] = useState('');

  const list = useConsultationList({ status: 'Completed', pageNumber, pageSize: PAGE_SIZE });
  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  const displayPage = list.data?.pageNumber ?? pageNumber;
  const hasNext = list.data ? hasNextPage(list.data) : false;
  const hasPrev = list.data ? hasPreviousPage(list.data) : false;

  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && role === 'Pharmacist';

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
          sx={{ fontWeight: 600, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
        >
          <Box component="span" dir="ltr">{shortId(c.id)}</Box>
        </MuiLink>
      ),
    },
    {
      id: 'patient',
      header: t('consultation.history.columns.patient'),
      nowrap: true,
      render: (c) => t('consultation.list.patientId', { id: shortId(c.patientId) }),
    },
    {
      id: 'summary',
      header: t('consultation.history.columns.summary'),
      render: (c) => {
        if (detailPending(c.id)) return <Skeleton width={180} />;
        const summary = detailById.get(c.id)?.prescription?.clinicalDiagnosisSummary;
        return (
          <Typography variant="body2" sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 320 }}>
            {summary ?? t('consultation.history.noRecommendation')}
          </Typography>
        );
      },
    },
    {
      id: 'closed',
      header: t('consultation.history.columns.closed'),
      nowrap: true,
      sortValue: (c) => Date.parse(c.completedAtUtc ?? ''),
      render: (c) => formatDateTime(c.completedAtUtc, language),
    },
    {
      id: 'duration',
      header: t('consultation.history.columns.duration'),
      nowrap: true,
      render: (c) => {
        if (detailPending(c.id)) return <Skeleton width={60} />;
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
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 2, flexWrap: 'wrap' }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || list.isFetching}
        onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
      >
        {t('consultation.list.previous')}
      </Button>
      <Typography variant="body2" color="text.secondary">
        {t('consultation.list.pageOf', { page: displayPage, pages: totalPages })}
        {' · '}
        {t('consultation.list.total', { count: totalCount })}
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
        title={t('consultation.history.title')}
        subtitle={t('consultation.history.subtitle')}
      />
      <Box sx={{ mb: 2.5 }}>
        <TextField
          size="small"
          label={t('consultation.history.search')}
          placeholder={t('consultation.history.searchPlaceholder')}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          slotProps={{ input: { startAdornment: <Search fontSize="small" sx={{ color: 'text.secondary', me: 0.5 }} /> } }}
          sx={{ width: { xs: '100%', sm: 360 } }}
        />
      </Box>

      {list.isLoading && <LoadingState minHeight={220} />}
      {list.isError && noProfile && (
        <Card>
          <CardContent>
            <Typography variant="body1" sx={{ mb: 1 }}>
              {t('consultation.list.noProfile')}
            </Typography>
            <RouterLink to="/app/availability">{t('consultation.list.createProfileLink')}</RouterLink>
          </CardContent>
        </Card>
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
          renderCard={(c) => (
            <Stack sx={{ gap: 0.5 }}>
              <Box sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 1 }}>
                <MuiLink component={RouterLink} to={`/app/consultations/${c.id}`} sx={{ fontWeight: 600 }}>
                  <Box component="span" dir="ltr">{shortId(c.id)}</Box>
                </MuiLink>
                <ConsultationStatusChip status={c.status} />
              </Box>
              <Typography variant="body2" color="text.secondary">
                {t('consultation.list.patientId', { id: shortId(c.patientId) })}
              </Typography>
              <Typography variant="body2">
                {detailById.get(c.id)?.prescription?.clinicalDiagnosisSummary ?? t('consultation.history.noRecommendation')}
              </Typography>
              <Typography variant="body2" color="text.secondary">
                {formatDateTime(c.completedAtUtc, language)}
                {' · '}
                {durationOf(c) ?? '—'}
              </Typography>
            </Stack>
          )}
          footer={pagination}
          defaultSort={{ id: 'closed', dir: 'desc' }}
          emptyTitle={searching ? t('consultation.history.emptyFilteredTitle') : t('consultation.history.emptyTitle')}
          emptyDescription={searching ? t('consultation.history.emptyFilteredBody') : t('consultation.history.emptyBody')}
        />
      )}
    </>
  );
}
