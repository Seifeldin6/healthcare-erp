import { useMemo } from 'react';
import { Box, Button, InputAdornment, Link as MuiLink, Stack, TextField, Typography } from '@mui/material';
import Search from '@mui/icons-material/Search';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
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
import { CONSULTATION_STATUSES, type ConsultationResponse, type ConsultationStatus } from '../api/consultationApi';
import { useConsultationList } from '../hooks/useConsultations';
import { ConsultationRow } from '../components/ConsultationRow';
import {
  CONSULTATION_STATUS_LOOK,
  ConsultationStatusChip,
  consultationStatusLabel,
} from '../components/ConsultationStatusChip';

const PAGE_SIZE = 20;

type StatusFilter = ConsultationStatus | 'all';

/**
 * Cases list — the old project's table (id | patient | complaint |
 * received | status), on the REAL list API.
 *
 * The backend list supports status filter + paging ONLY (contract §3.5):
 * the search box and the sort toggle are CLIENT-SIDE, over the currently
 * loaded page — they never pretend to search or sort on the server.
 * No priority column and no date-range filter (no backend support).
 * Filters live in the URL (?status=…&q=…&page=…) so a filtered view
 * survives a reload and can be shared. The fee stays on the detail page, as in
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
  // `page` sits with the filters so a status change and the page reset
  // land in ONE URL update.
  const { filters, setFilter, setFilters, clear } = useUrlFilters({ status: 'all', q: '', page: 1 });
  const status: StatusFilter = (CONSULTATION_STATUSES as readonly string[]).includes(filters.status)
    ? (filters.status as ConsultationStatus)
    : 'all';
  const pageNumber = Math.max(1, Math.floor(filters.page) || 1);
  const query = filters.q;
  const setPageNumber = (p: number) => setFilter('page', Math.max(1, p));

  const list = useConsultationList({
    status: status === 'all' ? undefined : status,
    pageNumber,
    pageSize: PAGE_SIZE,
  });

  const changeStatus = (next: StatusFilter) => setFilters({ status: next, page: 1 });

  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  // The displayed page comes from the RESPONSE, not local state: the
  // server is the authority on which page this is (a list whose filter
  // shrank, for example, may legitimately answer a different page).
  const displayPage = list.data?.pageNumber ?? pageNumber;

  // A pharmacist without a profile gets 404 from the LIST itself
  // (contract §3.5) — point at profile creation instead of a bare error.
  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && isConsultantRole(role);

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
          sx={{ ...numericSx, fontWeight: 600, textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}
        >
          <Box component="span" dir="ltr">{shortId(c.id)}</Box>
        </MuiLink>
      ),
    },
    {
      id: 'patient',
      header: t('consultation.list.columns.patient'),
      nowrap: true,
      render: (c) => (
        <Box component="span" sx={numericSx}>
          {t('consultation.list.patientId', { id: shortId(c.patientId) })}
        </Box>
      ),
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
      render: (c) => (
        <Box component="span" sx={numericSx}>
          {formatDateTime(c.requestedAtUtc, language)}
        </Box>
      ),
    },
    {
      id: 'status',
      header: t('consultation.list.columns.status'),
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

  const filtersActive = status !== 'all' || query.trim() !== '';

  return (
    <>
      <PageHeader
        title={t('consultation.list.title')}
        subtitle={t('consultation.list.subtitle')}
      />
      <FilterBar
        direction={{ xs: 'column', md: 'row' }}
        sx={{ gap: 1.5, alignItems: { md: 'flex-start' } }}
        onClear={clear}
        canClear={filtersActive}
      >
        <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', flex: 1 }} role="group" aria-label={t('consultation.list.filterLabel')}>
          <FilterChip
            label={t('consultation.list.all')}
            selected={status === 'all'}
            onClick={() => changeStatus('all')}
          />
          {CONSULTATION_STATUSES.map((s) => (
            <FilterChip
              key={s}
              label={consultationStatusLabel(t, s)}
              indicator={CONSULTATION_STATUS_LOOK[s].shape}
              tone={CONSULTATION_STATUS_LOOK[s].tone}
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
          emptyDescription={
            searching ? t('consultation.list.emptyFilteredBody') : status !== 'all' ? t('consultExtra.ui.list.emptyStatusHint') : t('consultExtra.ui.list.emptyHint')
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
