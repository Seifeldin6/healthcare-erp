import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, Drawer, Grid, IconButton, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import CloseOutlined from '@mui/icons-material/CloseOutlined';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { Pager } from '@/shared/components/Pager';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import type { IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { billingApi, billingKeys } from '@/features/billing/api/billingApi';
import { useBranches } from '@/features/session/hooks/useBranches';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { PatientPicker } from '@/features/patients/components/PatientPicker';
import type { PatientRegistryCard } from '@/features/patients/api/patientRegistryApi';
import {
  ADMISSION_REQUEST_STATUSES, WARD_TYPES, inpatientApi, inpatientKeys,
  type AdmissionRequestResponse, type AdmissionRequestStatus, type AdmissionType, type WardType,
} from '../api/inpatientApi';

const REQUEST_MARK: Record<AdmissionRequestStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  Pending: { tone: 'warning', shape: 'diamond' },
  BedReserved: { tone: 'info', shape: 'ring' },
  Admitted: { tone: 'success', shape: 'dot' },
  Cancelled: { tone: 'neutral', shape: 'square' },
  Expired: { tone: 'neutral', shape: 'square' },
};
import { AdmitDialog } from '../components/AdmitDialog';
import { ICD10, INPATIENT_ERRORS, NoBranchNotice, ReadOnlyNotice, RequestStatusBadge } from '../components/inpatientUi';
import { useDoctorOptions, useInpatientContext } from '../hooks/useInpatientContext';

/**
 * Admission requests of the session branch (`/inpatient/admission-requests`).
 * Create: TenantAdmin, Reception, Doctor (clinical fields: Doctor only); blocked while read-only.
 * Cancel: TenantAdmin, Reception, Doctor, Nurse; allowed while the module is read-only.
 * Admit: any of those four; blocked while read-only.
 * Detail: `GET /admission-requests/{id}` (TenantStaff) — the clinical reason comes back only for
 * a Nurse or a Doctor treating the patient.
 */
export function AdmissionRequestsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  // 'all' = no status filter; the default view is the requests still waiting.
  const { filters, setFilter, clear, activeCount } = useUrlFilters({ status: 'Pending' }, { resetOnChange: ['page'] });
  const status = (ADMISSION_REQUEST_STATUSES as readonly string[]).includes(filters.status) ? (filters.status as AdmissionRequestStatus) : '';
  const [params, setParams] = useSearchParams();
  const page = Math.max(1, Number(params.get('page')) || 1);
  const setPage = (p: number) => setParams((prev) => {
    const next = new URLSearchParams(prev);
    if (p > 1) next.set('page', String(p)); else next.delete('page');
    return next;
  }, { replace: true });
  const [creating, setCreating] = useState(false);
  const [cancelling, setCancelling] = useState<AdmissionRequestResponse | null>(null);
  const [admitting, setAdmitting] = useState<AdmissionRequestResponse | null>(null);
  const [viewing, setViewing] = useState<string | null>(null);

  const query = { pageNumber: page, pageSize: 20, branchId: ctx.branchId ?? undefined, status: status || undefined };
  const list = useQuery({
    queryKey: inpatientKeys.requests(query),
    queryFn: () => inpatientApi.listRequests(query),
    enabled: Boolean(ctx.branchId),
    placeholderData: keepPreviousData,
  });
  const cancel = useApiMutation({
    mutationFn: (v: { id: string; reason: string }) => inpatientApi.cancelRequest(v.id, v.reason),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.requests.cancelled',
    onSuccess: () => setCancelling(null),
  });
  const canAdmit = !ctx.readOnly;

  if (!ctx.branchId) return (<><PageHeader title={t('inpatient.requests.title')} /><NoBranchNotice /></>);
  const canCreate = (ctx.isDesk || ctx.isDoctor) && !ctx.readOnly;
  const isOpen = (r: AdmissionRequestResponse) => r.status === 'Pending' || r.status === 'BedReserved';

  const columns: Column<AdmissionRequestResponse>[] = [
    { id: 'patient', header: t('inpatient.common.patient'), render: (r) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{r.patientName ?? '—'}</Typography> },
    { id: 'doctor', header: t('inpatient.common.attending'), render: (r) => r.attendingDoctorName ?? '—' },
    { id: 'type', header: t('inpatient.common.type'), render: (r) => t(`inpatient.admissionType.${r.admissionType}`) },
    { id: 'source', header: t('inpatient.requests.source'), render: (r) => t(`inpatient.requests.sourceType.${r.sourceType}`) },
    { id: 'expected', header: t('inpatient.requests.expectedDate'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDate(r.expectedAdmissionDate, language)}</Box> },
    { id: 'created', header: t('inpatient.common.date'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.createdAtUtc, language)}</Box> },
    { id: 'expires', header: t('inpatient.requests.expires'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{isOpen(r) ? formatDateTime(r.expiresAtUtc, language) : '—'}</Box> },
    { id: 'status', header: t('inpatient.common.status'), nowrap: true, render: (r) => <RequestStatusBadge status={r.status} /> },
    {
      id: 'actions', header: t('inpatient.common.actions'), align: 'end',
      render: (r) => (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end', alignItems: 'center' }} onClick={(e) => e.stopPropagation()}>
          {isOpen(r) && canAdmit && (
            <Button size="small" variant="contained" onClick={() => setAdmitting(r)}>{t('inpatient.requests.admit')}</Button>
          )}
          {isOpen(r) && (
            <Button size="small" color="error" onClick={() => setCancelling(r)}>{t('inpatient.requests.cancel')}</Button>
          )}
          {!isOpen(r) && r.admissionId && (
            <Button size="small" component={RouterLink} to={`/app/inpatient/admissions/${r.admissionId}`}>{t('inpatient.board.actions.open')}</Button>
          )}
          <IconButton size="small" aria-label={`${t('inpatientExtra.requestDetail.open')} ${r.patientName ?? ''}`} onClick={() => setViewing(r.id)}>
            <InfoOutlined fontSize="small" />
          </IconButton>
        </Stack>
      ),
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('inpatient.requests.title')}
        subtitle={t('inpatient.requests.subtitle')}
        actions={canCreate ? <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setCreating(true)}>{t('inpatient.requests.create')}</Button> : undefined}
      />
      <ReadOnlyNotice show={ctx.readOnly} />
      <FilterBar direction="row" sx={{ gap: '6px', flexWrap: 'wrap', alignItems: 'center' }} onClear={clear} canClear={activeCount > 0}>
        <Box role="group" aria-label={t('inpatient.common.status')} sx={{ display: 'flex', flexWrap: 'wrap', gap: '6px', alignItems: 'center' }}>
          <FilterChip label={t('inpatient.common.all')} selected={!status} onClick={() => setFilter('status', 'all')} />
          {ADMISSION_REQUEST_STATUSES.map((s) => (
            <FilterChip key={s} label={t(`inpatient.requestStatus.${s}`)} indicator={REQUEST_MARK[s].shape} tone={REQUEST_MARK[s].tone}
              selected={status === s} onClick={() => setFilter('status', s)} />
          ))}
        </Box>
      </FilterBar>
      <DataTable
        columns={columns}
        rows={list.data?.items ?? undefined}
        getRowId={(r) => r.id}
        loading={list.isPending}
        fetching={list.isFetching}
        error={list.isError}
        onRetry={() => void list.refetch()}
        emptyTitle={t('inpatient.requests.empty')}
        emptyDescription={activeCount > 0 ? t('uiCommon.emptyFiltered') : t('uiInpatient.requests.emptyHint')}
        emptyAction={
          activeCount > 0 ? <Button variant="outlined" onClick={clear}>{t('uiCommon.clearFilters')}</Button>
            : canCreate ? <Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setCreating(true)}>{t('inpatient.requests.create')}</Button> : undefined
        }
        onRowClick={(r) => setViewing(r.id)}
        selectedRowId={viewing}
        footer={list.data ? <Pager pageNumber={list.data.pageNumber} totalPages={list.data.totalPages} totalCount={list.data.totalCount} onChange={setPage} /> : undefined}
      />
      {creating && <CreateRequestDialog onClose={() => setCreating(false)} />}
      <ReasonDialog
        open={Boolean(cancelling)} title={t('inpatient.requests.cancelTitle')} destructive loading={cancel.isPending}
        onClose={() => setCancelling(null)} onConfirm={(reason) => cancelling && cancel.mutate({ id: cancelling.id, reason })}
      />
      {admitting && <AdmitDialog open request={admitting} onClose={() => setAdmitting(null)} />}
      <Drawer anchor="right" open={Boolean(viewing)} onClose={() => setViewing(null)} slotProps={{ paper: { sx: { width: { xs: '100%', sm: 520 } } } }}>
        {viewing && (
          <RequestDetail
            requestId={viewing}
            canAdmit={canAdmit}
            onClose={() => setViewing(null)}
            onAdmit={(r) => { setViewing(null); setAdmitting(r); }}
            onCancel={(r) => setCancelling(r)}
          />
        )}
      </Drawer>
    </Box>
  );
}

const DETAIL_ROLES = ['TenantAdmin', 'Reception', 'Doctor', 'Nurse'];

/**
 * One label/value pair. The value block keeps the page direction (so it aligns with its label in
 * RTL); the value itself is an isolated run: `ltr` for ids and codes, `auto` for free text.
 */
function DetailField({ label, children, ltr, full }: { label: string; children: ReactNode; ltr?: boolean; full?: boolean }) {
  return (
    <Grid size={{ xs: 12, sm: full ? 12 : 6 }}>
      <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{label}</Typography>
      <Typography variant="body2" component="div" sx={{ fontWeight: 500, wordBreak: 'break-word' }}>
        <Box component="span" dir={ltr ? 'ltr' : 'auto'} sx={ltr ? numericSx : undefined}>{children}</Box>
      </Typography>
    </Grid>
  );
}

function DetailSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Box component="section" sx={{ py: 1.75, borderTop: '1px solid', borderColor: 'divider' }}>
      <Typography component="h3" sx={{ fontSize: 14.5, fontWeight: 600, mb: 1.25 }}>{title}</Typography>
      <Grid container spacing={1.5}>{children}</Grid>
    </Box>
  );
}

/** Every field of `GET /inpatient/admission-requests/{id}`, ids resolved to names where a readable list exists. */
function RequestDetail({ requestId, canAdmit, onClose, onAdmit, onCancel }: {
  requestId: string; canAdmit: boolean; onClose: () => void;
  onAdmit: (r: AdmissionRequestResponse) => void; onCancel: (r: AdmissionRequestResponse) => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const request = useQuery({
    queryKey: inpatientKeys.request(requestId),
    queryFn: () => inpatientApi.getRequest(requestId),
    // A 404 (ADMISSION_REQUEST_NOT_FOUND) or 403 is final: show it at once instead of retrying.
    retry: (n, e) => !(e instanceof ApiError && e.status < 500) && n < 2,
  });
  const r = request.data;
  const roomTypes = useQuery({ queryKey: inpatientKeys.roomTypes, queryFn: inpatientApi.listRoomTypes, enabled: Boolean(r?.requestedRoomTypeId), staleTime: 60_000 });
  const payerQuery = { pageNumber: 1, pageSize: 100 };
  const payers = useQuery({ queryKey: billingKeys.payers(payerQuery), queryFn: () => billingApi.listPayers(payerQuery), enabled: Boolean(r?.payerId), staleTime: 5 * 60_000 });
  const branches = useBranches(Boolean(r));

  const header = (
    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 2, gap: 1 }}>
      <Box sx={{ minWidth: 0 }}>
        <Typography component="h2" sx={{ fontSize: 18, fontWeight: 600 }}>{t('inpatientExtra.requestDetail.title')}</Typography>
        {r && <Typography variant="body2" dir="auto" sx={{ color: 'text.secondary' }}>{r.patientName ?? '—'}</Typography>}
      </Box>
      <IconButton onClick={onClose} aria-label={t('inpatientExtra.requestDetail.close')}><CloseOutlined /></IconButton>
    </Stack>
  );

  if (request.isPending) return <Box sx={{ p: 2 }}>{header}<LoadingState /></Box>;
  if (request.isError || !r) {
    const notFound = request.error instanceof ApiError && request.error.status === 404;
    return (
      <Box sx={{ p: 2 }}>
        {header}
        {notFound
          ? <Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>{t('inpatientExtra.requestDetail.notFound')}</Alert>
          : <ErrorState minHeight={200} onRetry={() => void request.refetch()} />}
      </Box>
    );
  }

  const open = r.status === 'Pending' || r.status === 'BedReserved';
  const roomType = r.requestedRoomTypeId ? roomTypes.data?.find((x) => x.id === r.requestedRoomTypeId) : undefined;
  const payer = r.payerId ? payers.data?.items?.find((x) => x.id === r.payerId) : undefined;
  const branchName = branches.data?.find((b) => b.id === r.branchId)?.name ?? (r.branchId === ctx.branchId ? ctx.branchName : null);
  // CanReadClinicalReasonAsync: every Nurse; a Doctor who is the attending or requesting doctor (or on the care
  // team of the resulting admission, which only the backend can tell — a non-null value proves it).
  const clinicalReturned = r.clinicalReason !== null || r.provisionalDiagnosisCode !== null || ctx.isNurse
    || (ctx.isDoctor && (r.attendingDoctorUserId === ctx.userId || r.requestedByUserId === ctx.userId));
  const mono = { ...numericSx, ...ltrIsolateSx, fontSize: 12.5, overflowWrap: 'anywhere' } as const;

  return (
    <Box sx={{ p: 2 }}>
      {header}
      {(open || r.admissionId) && (
        <Stack direction="row" spacing={1} sx={{ mb: 2, flexWrap: 'wrap', gap: 1 }}>
          {open && canAdmit && <Button size="small" variant="contained" onClick={() => onAdmit(r)}>{t('inpatient.requests.admit')}</Button>}
          {open && <Button size="small" color="error" onClick={() => onCancel(r)}>{t('inpatient.requests.cancel')}</Button>}
          {r.admissionId && (
            <Button size="small" variant="outlined" component={RouterLink} to={`/app/inpatient/admissions/${r.admissionId}`}>
              {t('inpatientExtra.requestDetail.openAdmission')}
            </Button>
          )}
        </Stack>
      )}

      <DetailSection title={t('inpatientExtra.requestDetail.sections.request')}>
        <DetailField label={t('inpatient.common.status')}><RequestStatusBadge status={r.status} /></DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.source')}>{t(`inpatient.requests.sourceType.${r.sourceType}`)}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.createdAt')}>{formatDateTime(r.createdAtUtc, language)}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.expiresAt')}>{formatDateTime(r.expiresAtUtc, language)}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.branch')}>{branchName ?? <Box component="span" dir="ltr" sx={mono}>{r.branchId}</Box>}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.requestedByRole')}>
          {DETAIL_ROLES.includes(r.requestedByRole) ? t(`inpatientExtra.roles.${r.requestedByRole}`) : r.requestedByRole}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.requestedBy')} ltr full><Box component="span" sx={mono}>{r.requestedByUserId}</Box></DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.sourceBooking')} ltr full>
          {r.sourceBookingId ? <Box component="span" sx={mono}>{r.sourceBookingId}</Box> : '—'}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.requestId')} ltr full><Box component="span" sx={mono}>{r.id}</Box></DetailField>
      </DetailSection>

      <DetailSection title={t('inpatientExtra.requestDetail.sections.patient')}>
        <DetailField label={t('inpatientExtra.requestDetail.patient')}>{r.patientName ?? '—'}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.attending')}>{r.attendingDoctorName ?? '—'}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.patientId')} ltr full><Box component="span" sx={mono}>{r.patientId}</Box></DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.attendingId')} ltr full><Box component="span" sx={mono}>{r.attendingDoctorUserId}</Box></DetailField>
      </DetailSection>

      <DetailSection title={t('inpatientExtra.requestDetail.sections.plan')}>
        <DetailField label={t('inpatientExtra.requestDetail.admissionType')}>{t(`inpatient.admissionType.${r.admissionType}`)}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.wardType')}>
          {r.requestedWardType ? t(`inpatient.wardType.${r.requestedWardType}`, { defaultValue: r.requestedWardType }) : '—'}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.roomType')}>
          {!r.requestedRoomTypeId ? '—' : roomType ? `${roomType.name} (${roomType.code})` : <Box component="span" dir="ltr" sx={mono}>{r.requestedRoomTypeId}</Box>}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.expectedDate')}>{formatDate(r.expectedAdmissionDate, language)}</DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.los')}>
          {r.expectedLengthOfStayDays !== null ? t('inpatientExtra.requestDetail.losDays', { count: r.expectedLengthOfStayDays }) : '—'}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.payer')}>
          {!r.payerId ? t('inpatientExtra.requestDetail.selfPay') : payer ? payer.name : <Box component="span" dir="ltr" sx={mono}>{r.payerId}</Box>}
        </DetailField>
      </DetailSection>

      <DetailSection title={t('inpatientExtra.requestDetail.sections.outcome')}>
        <DetailField label={t('inpatientExtra.requestDetail.admission')} full>
          {r.admissionId ? (
            <Button size="small" sx={{ px: 0 }} component={RouterLink} to={`/app/inpatient/admissions/${r.admissionId}`}>
              {t('inpatientExtra.requestDetail.openAdmission')}
            </Button>
          ) : '—'}
        </DetailField>
        <DetailField label={t('inpatientExtra.requestDetail.cancelReason')} full>{r.cancelReason ?? '—'}</DetailField>
      </DetailSection>

      <DetailSection title={t('inpatientExtra.requestDetail.sections.clinical')}>
        {clinicalReturned ? (
          <>
            <DetailField label={t('inpatientExtra.requestDetail.clinicalReason')} full>
              <Box component="span" sx={{ whiteSpace: 'pre-wrap' }}>{r.clinicalReason ?? '—'}</Box>
            </DetailField>
            <DetailField label={t('inpatientExtra.requestDetail.diagnosis')} ltr>{r.provisionalDiagnosisCode ?? '—'}</DetailField>
          </>
        ) : (
          <Grid size={12}>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('inpatientExtra.requestDetail.clinicalWithheld')}</Typography>
          </Grid>
        )}
      </DetailSection>
    </Box>
  );
}

function CreateRequestDialog({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  const doctors = useDoctorOptions(!ctx.isDoctor);
  const roomTypes = useQuery({ queryKey: inpatientKeys.roomTypes, queryFn: inpatientApi.listRoomTypes });
  const [patient, setPatient] = useState<PatientRegistryCard | null>(null);
  const [doctorId, setDoctorId] = useState(ctx.isDoctor ? (ctx.userId ?? '') : '');
  const [type, setType] = useState<AdmissionType>('Elective');
  const [wardType, setWardType] = useState<WardType | ''>('');
  const [roomTypeId, setRoomTypeId] = useState('');
  const [date, setDate] = useState('');
  const [los, setLos] = useState('');
  const [reason, setReason] = useState('');
  const [dx, setDx] = useState('');

  const create = useApiMutation({
    mutationFn: () =>
      inpatientApi.createRequest({
        patientId: patient!.patientId,
        branchId: ctx.branchId!,
        attendingDoctorUserId: doctorId,
        admissionType: type,
        requestedWardType: wardType || null,
        requestedRoomTypeId: roomTypeId || null,
        expectedAdmissionDate: date || null,
        expectedLengthOfStayDays: los ? Number(los) : null,
        clinicalReason: ctx.isDoctor ? reason.trim() || null : null,
        provisionalDiagnosisCode: ctx.isDoctor ? dx.trim() || null : null,
      }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.requests.created', onSuccess: onClose,
  });

  const losNum = Number(los);
  const losOk = !los || (Number.isInteger(losNum) && losNum >= 1 && losNum <= 365);
  const dxOk = !dx.trim() || ICD10.test(dx.trim());
  const valid = Boolean(patient) && Boolean(doctorId) && losOk && dxOk;

  return (
    <Dialog open onClose={() => !create.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('inpatient.requests.create')} onClose={() => !create.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={12}><PatientPicker value={patient} onChange={setPatient} required /></Grid>
          <Grid size={{ xs: 12, sm: 7 }}>
            {ctx.isDoctor ? (
              <TextField fullWidth label={t('inpatient.common.attending')} value={ctx.fullName ?? ''} disabled />
            ) : (
              <TextField select fullWidth required label={t('inpatient.common.attending')} value={doctorId} onChange={(e) => setDoctorId(e.target.value)} disabled={doctors.isLoading}>
                {doctors.options.map((d) => <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>)}
              </TextField>
            )}
          </Grid>
          <Grid size={{ xs: 12, sm: 5 }}>
            <TextField select fullWidth required label={t('inpatient.common.type')} value={type} onChange={(e) => setType(e.target.value as AdmissionType)}>
              {(['Elective', 'Emergency'] as const).map((v) => <MenuItem key={v} value={v}>{t(`inpatient.admissionType.${v}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('inpatient.requests.requestedWardType')} value={wardType} onChange={(e) => setWardType(e.target.value as WardType | '')}>
              <MenuItem value="">{t('inpatient.common.none')}</MenuItem>
              {WARD_TYPES.map((w) => <MenuItem key={w} value={w}>{t(`inpatient.wardType.${w}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('inpatient.requests.requestedRoomType')} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)}>
              <MenuItem value="">{t('inpatient.common.none')}</MenuItem>
              {(roomTypes.data ?? []).filter((r) => r.isActive).map((r) => <MenuItem key={r.id} value={r.id}>{r.name} ({r.code})</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth type="date" label={t('inpatient.requests.expectedDate')} value={date} onChange={(e) => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth type="number" label={t('inpatient.requests.los')} value={los} onChange={(e) => setLos(e.target.value)} error={!losOk} slotProps={{ htmlInput: { min: 1, max: 365 } }} />
          </Grid>
          {ctx.isDoctor ? (
            <>
              <Grid size={12}>
                <TextField fullWidth multiline minRows={2} label={t('inpatient.requests.clinicalReason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 4000))} />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField fullWidth label={t('inpatient.requests.diagnosis')} value={dx} onChange={(e) => setDx(e.target.value)} error={!dxOk}
                  helperText={dxOk ? t('inpatient.requests.diagnosisHint') : t('inpatient.discharge.icdInvalid')} />
              </Grid>
            </>
          ) : (
            <Grid size={12}><Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.requests.doctorOnlyClinical')}</Typography></Grid>
          )}
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={create.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || create.isPending} onClick={() => create.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
