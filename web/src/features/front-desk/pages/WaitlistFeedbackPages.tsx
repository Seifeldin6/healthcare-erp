import { useMemo } from 'react';
import { Box, Button, MenuItem, Rating, Stack, TextField, Typography } from '@mui/material';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterSelect } from '@/shared/components/FilterSelect';
import FlagOutlined from '@mui/icons-material/FlagOutlined';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import type { StatusTone } from '@/shared/types/common';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
import { useDoctorOptions } from '@/features/inpatient/hooks/useInpatientContext';
import { WAITLIST_STATUSES, frontDeskApi, frontDeskKeys, type VisitFeedbackResponse, type WaitlistEntryResponse, type WaitlistStatus } from '../api/frontDeskApi';
import { useDeskContext } from '../hooks/useDeskContext';
import { NoBranchState, dayEndIso, dayStartIso, useUrlPage } from '../components/deskUi';

const WAITLIST_TONE: Record<WaitlistStatus, StatusTone> = { Waiting: 'info', Offered: 'warning', Booked: 'success', Expired: 'neutral', Cancelled: 'neutral' };
const WAITLIST_SHAPE: Record<WaitlistStatus, IndicatorShape> = { Waiting: 'ring', Offered: 'diamond', Booked: 'dot', Expired: 'square', Cancelled: 'square' };

/** Star colour: the amber state tone, empty stars in the tertiary text tone (no hardcoded yellow). */
const ratingSx = { color: 'status.warnDot', '& .MuiRating-iconEmpty': { color: 'text.disabled' } } as const;

function DoctorFilter({ value, onChange, allowAll = true }: { value: string; onChange: (v: string) => void; allowAll?: boolean }) {
  const { t } = useTranslation();
  const doctors = useDoctorOptions();
  const known = doctors.options.some((d) => d.userId === value);
  return (
    <TextField select size="small" name="doctor" label={t('frontDesk.common.doctor')} value={known ? value : ''} onChange={(e) => onChange(e.target.value)} sx={{ minWidth: 220 }}>
      {allowAll && <MenuItem value="">{t('frontDesk.common.allDoctors')}</MenuItem>}
      {doctors.options.map((d) => <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>)}
    </TextField>
  );
}

/** Staff waitlist (TenantStaff). Doctors are forced to their own list by the backend. */
export function WaitlistPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useDeskContext();
  const doctors = useDoctorOptions(!ctx.isDoctor);
  const names = useMemo(() => new Map(doctors.options.map((d) => [d.userId, d.name])), [doctors.options]);
  const f = useUrlFilters({ status: '', doctor: '', date: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const status = WAITLIST_STATUSES.includes(f.filters.status as WaitlistStatus) ? (f.filters.status as WaitlistStatus) : '';
  const query = {
    hospitalCenterId: ctx.branchId ?? '', doctorUserId: (!ctx.isDoctor && f.filters.doctor) || undefined, date: f.filters.date || undefined,
    status: status || undefined, pageNumber: page, pageSize: 20,
  };
  const q = useQuery({ queryKey: frontDeskKeys.waitlist(query), queryFn: () => frontDeskApi.waitlist(query), enabled: Boolean(ctx.branchId), placeholderData: keepPreviousData });
  const filtered = f.activeCount > 0;
  const cols: Column<WaitlistEntryResponse>[] = [
    { id: 'patient', header: t('frontDesk.waitlist.patient'), render: (w) => <Typography variant="body2" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{w.patientName ?? '—'}</Typography> },
    ...(ctx.isDoctor ? [] : [{ id: 'doctor', header: t('frontDesk.common.doctor'), render: (w: WaitlistEntryResponse) => names.get(w.doctorUserId) ?? '—' }]),
    { id: 'pref', header: t('frontDesk.waitlist.preferred'), nowrap: true, render: (w) => <Box component="span" sx={numericSx}>{formatDate(w.preferredDate, language)}</Box> },
    { id: 'status', header: t('frontDesk.common.status'), render: (w) => <StatusBadge tone={WAITLIST_TONE[w.status]} indicator={WAITLIST_SHAPE[w.status]} label={t(`frontDesk.waitlist.${w.status}`)} /> },
    { id: 'offer', header: t('frontDesk.waitlist.offerExpires'), nowrap: true, render: (w) => <Box component="span" sx={numericSx}>{w.offerExpiresAtUtc ? formatDateTime(w.offerExpiresAtUtc, language) : '—'}</Box> },
    { id: 'joined', header: t('frontDesk.waitlist.joined'), nowrap: true, render: (w) => <Box component="span" sx={numericSx}>{formatDateTime(w.createdAtUtc, language)}</Box> },
  ];
  return (
    <Box>
      <PageHeader title={t('frontDesk.waitlist.title')} subtitle={t('frontDesk.waitlist.subtitle')} />
      {!ctx.branchId ? <NoBranchState /> : (
        <>
          <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-end' }} onClear={f.clear} canClear={filtered}>
            <FilterSelect
              label={t('frontDesk.common.status')}
              value={status}
              allValue=""
              icon={<FlagOutlined fontSize="small" />}
              testId="waitlist-status"
              onChange={(v) => f.setFilter('status', v)}
              options={[
                { value: '' as const, label: t('frontDesk.waitlist.defaultFilter') },
                ...WAITLIST_STATUSES.map((s) => ({ value: s, label: t(`frontDesk.waitlist.${s}`), tone: WAITLIST_TONE[s], shape: WAITLIST_SHAPE[s] })),
              ]}
            />
            {ctx.isDoctor ? (
              <Typography sx={{ fontSize: 12.5, color: 'text.secondary', alignSelf: 'center', order: 9 }}>{t('frontDesk.waitlist.doctorOwn')}</Typography>
            ) : (
              <DoctorFilter value={f.filters.doctor} onChange={(v) => f.setFilter('doctor', v)} />
            )}
            <TextField size="small" type="date" name="preferredDate" label={t('frontDesk.waitlist.preferred')} value={f.filters.date}
              onChange={(e) => f.setFilter('date', e.target.value)} slotProps={{ inputLabel: { shrink: true } }} sx={{ width: 180 }} />
          </FilterBar>
          <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(w) => w.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
            onRetry={() => void q.refetch()} emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('frontDesk.waitlist.empty')}
            emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('uiDesk.waitlist.emptyHint')}
            emptyAction={filtered ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button> : undefined}
            footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
        </>
      )}
    </Box>
  );
}

/** Anonymous visit feedback (TenantAdmin only). */
export function FeedbackPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useDeskContext();
  const f = useUrlFilters({ doctor: '', from: '', to: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const rangeBad = Boolean(f.filters.from && f.filters.to && f.filters.from > f.filters.to);
  const query = {
    pageNumber: page, pageSize: 20, hospitalCenterId: ctx.branchId ?? undefined, doctorUserId: f.filters.doctor || undefined,
    from: dayStartIso(f.filters.from), to: dayEndIso(f.filters.to),
  };
  const q = useQuery({ queryKey: frontDeskKeys.feedback(query), queryFn: () => frontDeskApi.feedback(query), placeholderData: keepPreviousData, enabled: !rangeBad });
  const items = q.data?.items ?? [];
  const avg = items.length ? items.reduce((s, x) => s + x.rating, 0) / items.length : null;
  const filtered = f.activeCount > 0;
  const cols: Column<VisitFeedbackResponse>[] = [
    {
      id: 'rating', header: t('frontDesk.feedback.rating'), nowrap: true,
      render: (x) => (
        <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center' }}>
          <Rating value={x.rating} readOnly size="small" sx={ratingSx} />
          <Box component="span" sx={{ ...numericSx, fontSize: 12.5, color: 'text.secondary' }}>{x.rating}</Box>
        </Stack>
      ),
    },
    { id: 'doctor', header: t('frontDesk.common.doctor'), render: (x) => x.doctorName },
    { id: 'dept', header: t('frontDesk.feedback.department'), render: (x) => x.departmentName ?? '—' },
    { id: 'comment', header: t('frontDesk.feedback.comment'), render: (x) => <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{x.comment ?? '—'}</Typography> },
    { id: 'when', header: t('frontDesk.feedback.submitted'), nowrap: true, render: (x) => <Box component="span" sx={numericSx}>{formatDateTime(x.submittedAtUtc, language)}</Box> },
  ];
  return (
    <Box>
      <PageHeader
        title={t('frontDesk.feedback.title')}
        subtitle={t('frontDesk.feedback.subtitle')}
        instrument={(
          <ReadoutStrip variant="inline" aria-label={t('frontDesk.feedback.average')}>
            <Readout
              size="xl"
              label={t('frontDesk.feedback.average')}
              value={avg === null ? null : avg.toFixed(1)}
              unit="/ 5"
              adornment={avg === null ? undefined : <Rating value={avg} precision={0.1} readOnly size="small" sx={ratingSx} />}
            />
            <Readout size="lg" label={t('uiDesk.feedback.onPage')} value={q.data ? items.length : null} />
            <Readout size="lg" label={t('uiDesk.feedback.total')} value={q.data ? q.data.totalCount : null} />
          </ReadoutStrip>
        )}
      />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={filtered}>
        <DoctorFilter value={f.filters.doctor} onChange={(v) => f.setFilter('doctor', v)} />
        <TextField size="small" type="date" name="from" label={t('frontDesk.common.from')} value={f.filters.from} onChange={(e) => f.setFilter('from', e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: f.filters.to || undefined } }} sx={{ width: 180 }} />
        <TextField size="small" type="date" name="to" label={t('frontDesk.common.to')} value={f.filters.to} onChange={(e) => f.setFilter('to', e.target.value)}
          error={rangeBad} helperText={rangeBad ? t('uiDesk.rangeInvalid') : undefined}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: f.filters.from || undefined } }} sx={{ width: 180 }} />
      </FilterBar>
      <DataTable columns={cols} rows={rangeBad ? [] : q.data?.items ?? undefined} getRowId={(x) => x.id} loading={!rangeBad && q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('frontDesk.feedback.empty')}
        emptyDescription={rangeBad ? t('uiDesk.rangeInvalid') : filtered ? t('uiCommon.emptyFiltered') : t('uiDesk.feedback.emptyHint')}
        emptyAction={filtered ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button> : undefined}
        footer={q.data && !rangeBad ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
    </Box>
  );
}
