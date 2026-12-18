import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useState } from 'react';
import {
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import { useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Pager } from '@/shared/components/Pager';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { isConsultantRole } from '@/features/access-control/policy';
import { consultationKeys } from '../api/consultantApi';
import { herbApi, type HerbResponse } from '../api/herbApi';
import { useCreateHerb, useHerbsCatalog } from '../hooks/useHerbsCatalog';
import { HerbDetailDialog } from '../components/HerbDetailDialog';
import { CreateHerbDialog } from '../components/CreateHerbDialog';

const PAGE_SIZE = 20;

/** The open herb lives in the URL (`?herb=<id>`) so a detail view can be linked and survives a reload. */
const HERB_PARAM = 'herb';

/** 'all' sends no filter; the other two send true / false. */
type ApprovedFilter = 'all' | 'approvedOnly' | 'notApproved';

const APPROVED_FILTERS: ApprovedFilter[] = ['all', 'approvedOnly', 'notApproved'];

const filterToParam = (filter: ApprovedFilter): boolean | null =>
  filter === 'approvedOnly' ? true : filter === 'notApproved' ? false : null;

/**
 * Herbs catalog — `HerbsEndpoints.cs`. The catalog is platform-wide
 * reference data (not tenant- or module-gated):
 * - GET /api/consultations/herbs (list, server-side search over the
 *   scientific / Arabic / English names, debounced 300ms, plus the
 *   approved filter) and GET /api/consultations/herbs/{id} (detail)
 *   are open to any authenticated user;
 * - POST /api/consultations/herbs is `Policies.SuperAdmin` only, so the
 *   "Add herb" action is rendered for the SuperAdmin alone.
 * Search, approved filter and page are URL params (`?q=&approved=&page=`).
 * There are no PUT/DELETE herb endpoints. Standalone management, NOT
 * the prescription picker's typed-name dialog.
 */
export function HerbsPage() {
  const { t } = useTranslation();
  const { role } = useAccess();
  // Consultants and pharmacists extend the shared herb catalogue (POST /consultations/herbs).
  const canAdd = isConsultantRole(role);
  const [searchParams, setSearchParams] = useSearchParams();
  const selectedId = searchParams.get(HERB_PARAM);
  // Search text, approved filter and page live in the URL (shareable, survive a reload).
  const f = useUrlFilters({ q: '', approved: 'all', page: 1 });
  const approvedFilter: ApprovedFilter = APPROVED_FILTERS.includes(f.filters.approved as ApprovedFilter)
    ? (f.filters.approved as ApprovedFilter)
    : 'all';
  const pageNumber = Math.max(1, Math.trunc(f.filters.page) || 1);
  const [searchInput, setSearchInput] = useState(f.filters.q);
  // The list row the user clicked, shown while GET /herbs/{id} loads.
  const [selectedRow, setSelectedRow] = useState<HerbResponse | null>(null);
  const [createOpen, setCreateOpen] = useState(false);
  const { setFilters } = f;
  const search = f.filters.q.trim();

  // Debounce the server-side search (300ms); a new search goes back to page 1.
  useEffect(() => {
    const next = searchInput.trim();
    if (next === search) return undefined;
    const timer = window.setTimeout(() => setFilters({ q: next, page: 1 }), 300);
    return () => window.clearTimeout(timer);
  }, [searchInput, search, setFilters]);

  const query = useHerbsCatalog({
    search: search || undefined,
    isApprovedForPrescription: filterToParam(approvedFilter),
    pageNumber,
    pageSize: PAGE_SIZE,
  });
  const createHerb = useCreateHerb();

  const detail = useQuery({
    queryKey: [...consultationKeys.herbs, 'detail', selectedId],
    queryFn: () => herbApi.getHerb(selectedId ?? ''),
    enabled: Boolean(selectedId),
    placeholderData: selectedRow && selectedRow.id === selectedId ? selectedRow : undefined,
  });

  const openHerb = (h: HerbResponse) => {
    setSelectedRow(h);
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        next.set(HERB_PARAM, h.id);
        return next;
      },
      { replace: true },
    );
  };

  const closeHerb = () => {
    setSelectedRow(null);
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        next.delete(HERB_PARAM);
        return next;
      },
      { replace: true },
    );
  };

  const clearFilters = () => {
    setSearchInput('');
    f.clear();
  };

  const items = query.data?.items ?? [];
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;
  const filtered = search !== '' || approvedFilter !== 'all';

  const columns: Column<HerbResponse>[] = [
    {
      id: 'name',
      header: t('consultation.herbs.columns.name'),
      render: (h) => (
        <Stack spacing={0.25} sx={{ minWidth: 0 }}>
          <Typography dir="auto" sx={{ fontSize: 13.5, fontWeight: 600, overflowWrap: 'anywhere' }}>{h.arabicCommonName ?? '—'}</Typography>
          <Typography variant="body2" dir="ltr" sx={{ fontSize: 12.5, color: 'text.secondary', textAlign: 'start', overflowWrap: 'anywhere' }}>
            {h.englishCommonName ?? '—'}
          </Typography>
        </Stack>
      ),
    },
    {
      id: 'scientific',
      header: t('consultation.herbs.columns.scientific'),
      render: (h) => (
        <Typography dir="ltr" lang="la" translate="no" sx={{ fontSize: 13.5, textAlign: 'start', fontStyle: 'italic', overflowWrap: 'anywhere' }}>
          {h.scientificName ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'approved',
      header: t('consultation.herbs.columns.approved'),
      render: (h) => (
        <StatusBadge
          tone={h.isApprovedForPrescription ? 'success' : 'neutral'}
          indicator={h.isApprovedForPrescription ? 'dot' : 'square'}
          label={t(
            h.isApprovedForPrescription
              ? 'consultation.herbs.approved'
              : 'consultation.herbs.notApproved',
          )}
        />
      ),
    },
    {
      id: 'actions',
      header: '',
      align: 'end',
      render: (h) => (
        <Button
          variant="outlined"
          size="small"
          aria-label={`${t('consultation.herbs.view')}: ${h.arabicCommonName ?? h.englishCommonName ?? h.scientificName ?? ''}`}
          onClick={(e) => {
            e.stopPropagation();
            openHerb(h);
          }}
        >
          {t('consultation.herbs.view')}
        </Button>
      ),
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('consultation.herbs.title')}
        subtitle={t(canAdd ? 'consultExtra.herbs.subtitleAdmin' : 'consultExtra.herbs.subtitleView')}
        instrument={(
          <ReadoutStrip variant="inline" aria-label={t('consultation.herbs.title')}>
            <Readout size="lg" label={t('uiConsult.herbs.matching')} value={query.data ? totalCount : null} />
          </ReadoutStrip>
        )}
        actions={
          canAdd ? (
            <Button variant="contained" startIcon={<AddOutlined aria-hidden />} onClick={() => setCreateOpen(true)}>
              {t('consultation.herbs.add')}
            </Button>
          ) : undefined
        }
      />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clearFilters} canClear={filtered}>
        <TextField
          size="small"
          type="search"
          name="herbSearch"
          label={t('consultation.herbs.search')}
          placeholder={t('consultation.herbs.searchPlaceholder')}
          value={searchInput}
          onChange={(e) => setSearchInput(e.target.value)}
          slotProps={{
            htmlInput: { dir: 'auto', autoComplete: 'off', spellCheck: false },
            input: { startAdornment: <SearchOutlined aria-hidden sx={{ color: 'text.secondary', fontSize: 20, marginInlineEnd: 1 }} /> },
          }}
          sx={{ minWidth: { xs: '100%', sm: 260 }, flex: 1, maxWidth: 480 }}
        />
        <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 240 } }}>
          <InputLabel id="herbs-approved-filter">
            {t('consultation.herbs.filters.approved')}
          </InputLabel>
          <Select
            labelId="herbs-approved-filter"
            name="approved"
            label={t('consultation.herbs.filters.approved')}
            value={approvedFilter}
            onChange={(e) => setFilters({ approved: e.target.value, page: 1 })}
          >
            <MenuItem value="all">{t('consultation.herbs.filters.all')}</MenuItem>
            <MenuItem value="approvedOnly">{t('consultation.herbs.filters.approvedOnly')}</MenuItem>
            <MenuItem value="notApproved">{t('consultation.herbs.filters.notApproved')}</MenuItem>
          </Select>
        </FormControl>
      </FilterBar>
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && <ErrorState onRetry={() => void query.refetch()} />}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(h) => h.id}
            fetching={query.isFetching}
            caption={t('consultation.herbs.title')}
            onRowClick={openHerb}
            selectedRowId={selectedId}
            emptyTitle={t('consultation.herbs.emptyTitle')}
            emptyDescription={filtered ? t('consultation.herbs.emptyBody') : t(canAdd ? 'uiConsult.herbs.emptyAdmin' : 'uiConsult.herbs.emptyView')}
            emptyAction={
              filtered ? (
                <Button variant="outlined" size="small" onClick={clearFilters}>{t('uiCommon.clearFilters')}</Button>
              ) : canAdd ? (
                <Button variant="contained" size="small" startIcon={<AddOutlined aria-hidden />} onClick={() => setCreateOpen(true)}>
                  {t('consultation.herbs.add')}
                </Button>
              ) : undefined
            }
            renderCard={(h) => (
              <Stack spacing={0.5} sx={{ minWidth: 0 }}>
                <Typography dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{h.arabicCommonName ?? '—'}</Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary', overflowWrap: 'anywhere' }}>
                  <bdi dir="ltr">{h.englishCommonName ?? '—'}</bdi> · <Box component="bdi" dir="ltr" sx={{ fontStyle: 'italic' }}>{h.scientificName ?? '—'}</Box>
                </Typography>
                <Box>
                  <StatusBadge
                    tone={h.isApprovedForPrescription ? 'success' : 'neutral'}
                    indicator={h.isApprovedForPrescription ? 'dot' : 'square'}
                    label={t(h.isApprovedForPrescription ? 'consultation.herbs.approved' : 'consultation.herbs.notApproved')}
                  />
                </Box>
                <Box sx={{ pt: 0.5 }}>
                  <Button variant="outlined" size="small" onClick={(e) => { e.stopPropagation(); openHerb(h); }}>
                    {t('consultation.herbs.view')}
                  </Button>
                </Box>
              </Stack>
            )}
          />
          {items.length > 0 && totalPages > 1 && (
            <Box sx={{ mt: 1.5 }}>
              <Pager
                pageNumber={pageNumber}
                totalPages={totalPages}
                totalCount={totalCount}
                disabled={query.isFetching}
                onChange={(n) => setFilters({ page: n })}
              />
            </Box>
          )}
        </>
      )}

      {/* Herb detail — GET /herbs/{id}. The clicked row shows at once
          (placeholder) and is replaced by the server copy; a deep link
          with no row shows a loading dialog first. */}
      {selectedId && detail.data && !detail.isError && (
        <HerbDetailDialog open herb={detail.data} onClose={closeHerb} />
      )}
      {selectedId && (detail.isError || (detail.isPending && !detail.data)) && (
        <Dialog open onClose={closeHerb} fullWidth maxWidth="sm">
          <FormDialogHeader title={t('consultation.herbs.detail.title')} onClose={closeHerb} />
          <DialogContent>
            {detail.isError ? (
              <ErrorState
                minHeight={180}
                title={
                  detail.error instanceof ApiError && detail.error.status === 404
                    ? t('consultation.herbs.errors.notFound')
                    : t('consultExtra.herbs.detailLoadFailed')
                }
                onRetry={
                  detail.error instanceof ApiError && detail.error.status === 404
                    ? undefined
                    : () => void detail.refetch()
                }
              />
            ) : (
              <LoadingState minHeight={180} label={t('consultExtra.herbs.loadingDetail')} />
            )}
          </DialogContent>
          <DialogActions sx={{ px: 3, pb: 2 }}>
            <Button onClick={closeHerb} color="inherit">
              {t('common.close')}
            </Button>
          </DialogActions>
        </Dialog>
      )}

      {canAdd && (
        <CreateHerbDialog
          open={createOpen}
          loading={createHerb.isPending}
          onClose={() => setCreateOpen(false)}
          onSubmit={(values) => {
            createHerb.mutate(values, { onSuccess: () => setCreateOpen(false) });
          }}
        />
      )}
    </Box>
  );
}
