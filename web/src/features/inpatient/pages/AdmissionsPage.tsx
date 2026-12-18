import { useState } from 'react';
import { Box, Button, FormControlLabel, MenuItem, Switch, TextField, Typography } from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import type { IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { useUiStore } from '@/app/store/uiStore';
import { inlineNumSx, ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { ADMISSION_STATUSES, inpatientApi, inpatientKeys, type AdmissionResponse, type AdmissionStatus } from '../api/inpatientApi';
import { AdmitDialog } from '../components/AdmitDialog';
import { AdmissionStatusBadge, NoBranchNotice, ReadOnlyNotice } from '../components/inpatientUi';
import { useDoctorOptions, useInpatientContext, useWards } from '../hooks/useInpatientContext';

const STATUS_MARK: Record<AdmissionStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  Admitted: { tone: 'info', shape: 'dot' },
  DischargeOrdered: { tone: 'warning', shape: 'diamond' },
  Discharged: { tone: 'success', shape: 'dot' },
  Cancelled: { tone: 'neutral', shape: 'square' },
};

/**
 * GET /inpatient/admissions — branch admissions with status / ward / attending
 * doctor filters, all kept in the URL. A doctor filters to his own patients
 * with a switch; every other role picks any doctor (`attendingDoctorUserId`).
 */
export function AdmissionsPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const wards = useWards(ctx.branchId);
  const doctors = useDoctorOptions(!ctx.isDoctor && Boolean(ctx.branchId));
  // 'all' = no status filter; the default view is the patients currently admitted.
  const { filters, setFilter, clear, activeCount } = useUrlFilters(
    { status: 'Admitted', ward: '', doctor: '', mine: ctx.isDoctor },
    { resetOnChange: ['page'] },
  );
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const setPage = (p: number) => setParams((prev) => {
    const next = new URLSearchParams(prev);
    if (p > 1) next.set('page', String(p)); else next.delete('page');
    return next;
  }, { replace: true });
  const [admitting, setAdmitting] = useState(false);

  const status = (ADMISSION_STATUSES as readonly string[]).includes(filters.status) ? (filters.status as AdmissionStatus) : undefined;
  const doctorId = ctx.isDoctor ? (filters.mine && ctx.userId ? ctx.userId : undefined) : filters.doctor || undefined;
  const query = {
    pageNumber: page, pageSize: 20, branchId: ctx.branchId ?? undefined, status,
    wardId: filters.ward || undefined, attendingDoctorUserId: doctorId,
  };
  const list = useQuery({
    queryKey: inpatientKeys.admissions(query),
    queryFn: () => inpatientApi.listAdmissions(query),
    enabled: Boolean(ctx.branchId),
    placeholderData: keepPreviousData,
  });

  if (!ctx.branchId) return (<><PageHeader title={t('inpatient.admissions.title')} /><NoBranchNotice /></>);

  const columns: Column<AdmissionResponse>[] = [
    {
      id: 'no', header: t('inpatient.common.admissionNo'), nowrap: true,
      render: (a) => <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600 }}>{a.admissionNumber}</Box>,
    },
    {
      id: 'patient', header: t('inpatient.common.patient'),
      render: (a) => (
        <Box>
          <Typography variant="body2" sx={{ fontWeight: 600 }} dir="auto">{a.patientName ?? '—'}</Typography>
          {a.fileNumber !== null && (
            <Typography variant="caption" sx={{ color: 'text.secondary' }}>
              {t('inpatient.common.fileNumber')} <Box component="span" sx={{ ...inlineNumSx, color: 'text.primary' }}>{a.fileNumber}</Box>
            </Typography>
          )}
        </Box>
      ),
    },
    {
      id: 'bed', header: t('inpatient.common.bed'),
      render: (a) => (
        <Box>
          <Typography variant="body2">{a.wardName ?? '—'}</Typography>
          {a.bedLabel && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('uiInpatient.detail.bedLabel', { bed: a.bedLabel })}</Typography>}
        </Box>
      ),
    },
    { id: 'doctor', header: t('inpatient.common.attending'), render: (a) => a.attendingDoctorName ?? '—' },
    { id: 'admitted', header: t('inpatient.common.admittedAt'), nowrap: true, render: (a) => <Box component="span" sx={numericSx}>{formatDateTime(a.admittedAtUtc, language)}</Box> },
    { id: 'expected', header: t('inpatient.common.expectedDischarge'), nowrap: true, render: (a) => <Box component="span" sx={numericSx}>{formatDate(a.expectedDischargeDate, language)}</Box> },
    { id: 'status', header: t('inpatient.common.status'), nowrap: true, render: (a) => <AdmissionStatusBadge status={a.status} /> },
  ];

  const canAdmit = !ctx.readOnly;
  const filtered = activeCount > 0;

  return (
    <Box>
      <PageHeader
        title={t('inpatient.admissions.title')}
        subtitle={t('inpatient.admissions.subtitle')}
        actions={canAdmit ? <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setAdmitting(true)}>{t('inpatient.admit.title')}</Button> : undefined}
      />
      <ReadOnlyNotice show={ctx.readOnly} />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clear} canClear={filtered}>
        <Box role="group" aria-label={t('inpatient.common.status')} sx={{ display: 'flex', flexWrap: 'wrap', gap: '6px', alignItems: 'center', flexBasis: '100%' }}>
          <FilterChip label={t('inpatient.admissions.anyStatus')} selected={!status} onClick={() => setFilter('status', 'all')} />
          {ADMISSION_STATUSES.map((s) => (
            <FilterChip
              key={s}
              label={t(`inpatient.admissionStatus.${s}`)}
              indicator={STATUS_MARK[s].shape}
              tone={STATUS_MARK[s].tone}
              selected={status === s}
              onClick={() => setFilter('status', s)}
            />
          ))}
        </Box>
        <TextField select size="small" label={t('inpatient.common.ward')} value={filters.ward} sx={{ minWidth: 200 }}
          onChange={(e) => setFilter('ward', e.target.value)}>
          <MenuItem value="">{t('inpatient.admissions.anyWard')}</MenuItem>
          {(wards.data ?? []).map((w) => <MenuItem key={w.id} value={w.id}>{w.name}</MenuItem>)}
        </TextField>
        {ctx.isDoctor ? (
          <FormControlLabel control={<Switch checked={filters.mine} onChange={(e) => setFilter('mine', e.target.checked)} />} label={t('inpatient.admissions.mine')} />
        ) : (
          <TextField
            select size="small" label={t('inpatient.common.attending')} value={doctors.options.some((d) => d.userId === filters.doctor) || !filters.doctor ? filters.doctor : ''}
            sx={{ minWidth: 220 }} disabled={doctors.isLoading}
            onChange={(e) => setFilter('doctor', e.target.value)}
            helperText={doctors.isError ? t('uiInpatient.admissions.doctorsFailed') : !doctors.isLoading && doctors.options.length === 0 ? t('uiInpatient.admissions.noDoctors') : undefined}
          >
            <MenuItem value="">{t('uiInpatient.admissions.anyDoctor')}</MenuItem>
            {doctors.options.map((d) => <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>)}
          </TextField>
        )}
      </FilterBar>
      <DataTable
        columns={columns}
        rows={list.data?.items ?? undefined}
        getRowId={(a) => a.id}
        loading={list.isPending}
        fetching={list.isFetching}
        error={list.isError}
        onRetry={() => void list.refetch()}
        emptyTitle={t('inpatient.admissions.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('uiInpatient.admissions.emptyHint')}
        emptyAction={
          filtered ? <Button variant="outlined" onClick={clear}>{t('uiCommon.clearFilters')}</Button>
            : canAdmit ? <Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setAdmitting(true)}>{t('inpatient.admit.title')}</Button> : undefined
        }
        onRowClick={(a) => navigate(`/app/inpatient/admissions/${a.id}`)}
        footer={list.data ? <Pager pageNumber={list.data.pageNumber} totalPages={list.data.totalPages} totalCount={list.data.totalCount} onChange={setPage} /> : undefined}
      />
      {admitting && <AdmitDialog open onClose={() => setAdmitting(false)} />}
    </Box>
  );
}
