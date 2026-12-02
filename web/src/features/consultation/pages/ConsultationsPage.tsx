import { useMemo, useState } from 'react';
import {
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Link as MuiLink,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import Search from '@mui/icons-material/Search';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { CONSULTATION_STATUSES, hasNextPage, hasPreviousPage, type ConsultationResponse, type ConsultationStatus } from '../api/consultationApi';
import { useConsultationList } from '../hooks/useConsultations';
import { ConsultationRow } from '../components/ConsultationRow';
import { ConsultationStatusChip } from '../components/ConsultationStatusChip';

const PAGE_SIZE = 20;

type StatusFilter = ConsultationStatus | 'all';

/**
 * Cases list — the old project's table (id | patient | complaint |
 * received | status), on the REAL list API.
 *
 * The backend list supports status filter + paging ONLY (contract §3.5):
 * the search box and the sort toggle are CLIENT-SIDE, over the currently
 * loaded page — they never pretend to search or sort on the server.
 * No priority column, no red-flag badges (no backend data), no date-range
 * filter (no backend support). The fee stays on the detail page, as in
 * the old design.
 *
 * The patient is shown as a SHORTENED ID, labelled as an id — the DTO has
 * no patient name, and the old project fabricated one
 * (`Patient ${patientId.slice(0, 8)}`). Never render a name here.
 */
export function ConsultationsPage() {
  const { t } = useTranslation();
  const { role } = useAccess();
  const language = useUiStore((s) => s.language);
  const navigate = useNavigate();
  const [status, setStatus] = useState<StatusFilter>('all');
  const [pageNumber, setPageNumber] = useState(1);
  const [query, setQuery] = useState('');

  const list = useConsultationList({
    status: status === 'all' ? undefined : status,
    pageNumber,
    pageSize: PAGE_SIZE,
  });

  const changeStatus = (next: StatusFilter) => {
    setStatus(next);
    setPageNumber(1);
  };

  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  // The displayed page comes from the RESPONSE, not local state: the
  // server is the authority on which page this is (a list whose filter
  // shrank, for example, may legitimately answer a different page).
  const displayPage = list.data?.pageNumber ?? pageNumber;
  const hasNext = list.data ? hasNextPage(list.data) : false;
  const hasPrev = list.data ? hasPreviousPage(list.data) : false;

  // A pharmacist without a profile gets 404 from the LIST itself
  // (contract §3.5) — point at profile creation instead of a bare error.
  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && role === 'Pharmacist';

  // Client-side search over the loaded page only: short id, full id,
  // patient id, or a complaint substring.
  const needle = query.trim().toLowerCase();
  const filtered = useMemo(
    () =>
      needle
        ? items.filter(
            (c) =>
              shortId(c.id).toLowerCase().includes(needle) ||
              c.id.toLowerCase().includes(needle) ||
              shortId(c.patientId).toLowerCase().includes(needle) ||
              c.patientId.toLowerCase().includes(needle) ||
              (c.chiefComplaintAndSymptoms ?? '').toLowerCase().includes(needle),
          )
        : items,
    [items, needle],
  );
  const searching = needle.length > 0;

  const columns: Column<ConsultationResponse>[] = [
    {
      id: 'id',
      header: t('consultation.list.columns.id'),
      nowrap: true,
      render: (c) => (
        <MuiLink
          component={RouterLink}
          to={`/app/consultations/${c.id}`}
          aria-label={t('consultation.list.openCase', { id: shortId(c.id) })}
          sx={{ fontWeight: 600, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
        >
          <Box component="span" dir="ltr">{shortId(c.id)}</Box>
        </MuiLink>
      ),
    },
    {
      id: 'patient',
      header: t('consultation.list.columns.patient'),
      nowrap: true,
      render: (c) => t('consultation.list.patientId', { id: shortId(c.patientId) }),
    },
    {
      id: 'complaint',
      header: t('consultation.list.columns.complaint'),
      render: (c) => (
        <Typography variant="body2" sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', maxWidth: 320 }}>
          {c.chiefComplaintAndSymptoms ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'received',
      header: t('consultation.list.columns.received'),
      nowrap: true,
      sortValue: (c) => new Date(c.requestedAtUtc).getTime(),
      render: (c) => formatDateTime(c.requestedAtUtc, language),
    },
    {
      id: 'status',
      header: t('consultation.list.columns.status'),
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
        title={t('consultation.list.title')}
        subtitle={t('consultation.list.subtitle')}
      />
      <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, alignItems: { sm: 'flex-start' }, mb: 2.5 }}>
        <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', flex: 1 }} role="group" aria-label={t('consultation.list.filterLabel')}>
          <FilterChip
            label={t('consultation.list.all')}
            selected={status === 'all'}
            onClick={() => changeStatus('all')}
          />
          {CONSULTATION_STATUSES.map((s) => (
            <FilterChip
              key={s}
              label={t(`consultation.status.${s}`)}
              selected={status === s}
              onClick={() => changeStatus(s)}
            />
          ))}
        </Stack>
        <TextField
          size="small"
          label={t('consultation.list.search')}
          placeholder={t('consultation.list.searchPlaceholder')}
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          slotProps={{ input: { startAdornment: <Search fontSize="small" sx={{ color: 'text.secondary', me: 0.5 }} /> } }}
          sx={{ width: { xs: '100%', sm: 320 }, flexShrink: 0 }}
        />
      </Stack>

      {list.isLoading && <LoadingState minHeight={220} />}
      {list.isError && noProfile && (
        <Card>
          <CardContent>
            <Typography variant="body1" sx={{ mb: 1 }}>
              {t('consultation.list.noProfile')}
            </Typography>
            <MuiLink component={RouterLink} to="/app/availability">
              {t('consultation.list.createProfileLink')}
            </MuiLink>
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
          caption={t('consultation.list.title')}
          onRowClick={(c) => navigate(`/app/consultations/${c.id}`)}
          renderCard={(c) => (
            <ConsultationRow
              id={c.id}
              patientId={c.patientId}
              status={c.status}
              chiefComplaintAndSymptoms={c.chiefComplaintAndSymptoms}
              agreedFeeAmount={c.agreedFeeAmount}
              requestedAtUtc={c.requestedAtUtc}
            />
          )}
          footer={pagination}
          defaultSort={{ id: 'received', dir: 'desc' }}
          emptyTitle={searching ? t('consultation.list.emptyFilteredTitle') : t('consultation.list.empty')}
          emptyDescription={searching ? t('consultation.list.emptyFilteredBody') : undefined}
        />
      )}
    </>
  );
}

function FilterChip({ label, selected, onClick }: { label: string; selected: boolean; onClick: () => void }) {
  return (
    <Chip
      label={label}
      clickable
      color={selected ? 'primary' : 'default'}
      variant={selected ? 'filled' : 'outlined'}
      onClick={onClick}
    />
  );
}
