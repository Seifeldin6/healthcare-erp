import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel,
  Grid, IconButton, MenuItem, Stack, Tab, Tabs, TextField, Tooltip, Typography,
} from '@mui/material';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import SwapHorizOutlined from '@mui/icons-material/SwapHorizOutlined';
import ManageAccountsOutlined from '@mui/icons-material/ManageAccountsOutlined';
import LogoutOutlined from '@mui/icons-material/LogoutOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { inlineNumSx, ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { useParams } from 'react-router-dom';
import {
  DISCHARGE_TYPES, inpatientApi, inpatientKeys, type AdmissionResponse, type DischargeType,
} from '../api/inpatientApi';
import { AdmissionStatusBadge, INPATIENT_ERRORS, ReadOnlyNotice, toDateTimeInput, fromDateTimeInput } from '../components/inpatientUi';
import { useDoctorOptions, useInpatientContext, useNurseOptions } from '../hooks/useInpatientContext';
import { useAdmissionPerms } from '../hooks/useAdmissionPerms';
import { VitalsTab } from '../components/chart/VitalsTab';
import { MedicationsTab } from '../components/chart/MedicationsTab';
import { NotesTab } from '../components/chart/NotesTab';
import { TasksTab } from '../components/chart/TasksTab';
import { ProceduresTab } from '../components/chart/ProceduresTab';
import { DepositsTab } from '../components/chart/DepositsTab';
import { DischargeTab, OrderDischargeDialog } from '../components/chart/DischargeTab';
import { ChartSection, Empty, useChartQuery } from '../components/chart/chartShared';
import { RunningBillPanel } from '@/features/billing/components/RunningBillPanel';

type TabKey = 'overview' | 'vitals' | 'meds' | 'notes' | 'tasks' | 'procedures' | 'deposits' | 'bill' | 'discharge';
const BACK = '/app/inpatient/admissions';

/** Whole days since the admission (day 1 = the admission day). */
const stayDay = (iso: string) => Math.max(1, Math.floor((Date.now() - new Date(iso).getTime()) / 86_400_000) + 1);

export function AdmissionDetailPage() {
  const { id = '' } = useParams();
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const { filters, setFilter } = useUrlFilters({ tab: 'overview' });
  const [dialog, setDialog] = useState<'transfer' | 'attending' | 'order' | 'withdraw' | 'discharge' | 'cancel' | null>(null);

  const q = useQuery({ queryKey: inpatientKeys.admission(id), queryFn: () => inpatientApi.getAdmission(id), enabled: Boolean(id) });
  // Same query (and cache) as the Vitals tab: the tab label shows the open early-warning alerts.
  const alerts = useChartQuery(inpatientKeys.chart(id, 'alerts'), () => inpatientApi.alerts(id), ctx.isClinician && Boolean(id) && q.isSuccess);
  const a = q.data;
  const perms = useAdmissionPerms(a);
  const inv = [inpatientKeys.all];

  const withdraw = useApiMutation({
    mutationFn: (reason: string) => inpatientApi.withdrawDischargeOrder(id, reason || null),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.withdrawn', onSuccess: () => setDialog(null),
  });
  const cancel = useApiMutation({
    mutationFn: (reason: string) => inpatientApi.cancelAdmission(id, reason),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.cancelled', onSuccess: () => setDialog(null),
  });

  const back = { to: BACK, label: t('inpatient.detail.back') };
  if (q.isPending) return (<><PageHeader back={back} title={t('uiInpatient.detail.loadingTitle')} /><LoadingState /></>);
  if (q.isError || !a) {
    const notFound = q.error instanceof ApiError && q.error.status === 404;
    return (
      <>
        <PageHeader back={back} title={t('uiInpatient.detail.loadingTitle')} />
        <ErrorState
          title={notFound ? t('inpatient.detail.notFound') : undefined}
          description={notFound ? t('uiInpatient.detail.notFoundHint') : undefined}
          onRetry={notFound ? undefined : () => void q.refetch()}
        />
      </>
    );
  }

  const tabs: { key: TabKey; show: boolean }[] = [
    { key: 'overview', show: true },
    { key: 'vitals', show: ctx.isClinician },
    { key: 'meds', show: ctx.isClinician },
    { key: 'notes', show: ctx.isClinician },
    { key: 'tasks', show: ctx.isClinician },
    { key: 'procedures', show: ctx.isClinician },
    { key: 'deposits', show: ctx.isDesk },
    // Running bill (GET /billing/running-bills/Inpatient/{admissionId}) is desk only (BillingDeskRead).
    { key: 'bill', show: ctx.isDesk },
    { key: 'discharge', show: ctx.isClinician },
  ];
  const visibleTabs = tabs.filter((x) => x.show).map((x) => x.key);
  const tab: TabKey = (visibleTabs as string[]).includes(filters.tab) ? (filters.tab as TabKey) : 'overview';
  const openAlerts = (alerts.data ?? []).filter((x) => !x.acknowledgedAtUtc).length;

  const location = [a.wardName, a.bedLabel ? t('uiInpatient.detail.bedLabel', { bed: a.bedLabel }) : null].filter(Boolean).join(language === 'ar' ? '، ' : ', ');
  const meta: PageHeaderMetaItem[] = [
    { id: 'location', label: t('uiInpatient.detail.location'), value: location || '—', hint: a.roomTypeCode ? <Box component="span" translate="no" sx={ltrIsolateSx}>{a.roomTypeCode}</Box> : undefined, emphasis: true },
    { id: 'attending', label: t('inpatient.common.attending'), value: a.attendingDoctorName ?? '—' },
    {
      id: 'admitted', label: t('inpatient.common.admittedAt'), value: formatDateTime(a.admittedAtUtc, language),
      hint: a.status === 'Admitted' || a.status === 'DischargeOrdered' ? t('uiInpatient.detail.stayDay', { n: stayDay(a.admittedAtUtc) }) : undefined,
    },
    a.dischargedAtUtc
      ? { id: 'discharged', label: t('inpatient.admissionStatus.Discharged'), value: formatDateTime(a.dischargedAtUtc, language), hint: a.dischargeType ? t(`inpatient.dischargeType.${a.dischargeType}`) : undefined }
      : { id: 'expected', label: t('inpatient.common.expectedDischarge'), value: formatDate(a.expectedDischargeDate, language), hint: a.dischargeType ? t(`inpatient.dischargeType.${a.dischargeType}`) : undefined },
  ];

  const actions = (
    <>
      {perms.transfer && <Button variant="outlined" startIcon={<SwapHorizOutlined />} onClick={() => setDialog('transfer')}>{t('inpatient.detail.transfer')}</Button>}
      {perms.changeAttending && <Button variant="outlined" startIcon={<ManageAccountsOutlined />} onClick={() => setDialog('attending')}>{t('inpatient.detail.changeAttending')}</Button>}
      {perms.orderDischarge && (
        <Button variant="outlined" color="warning" startIcon={<LogoutOutlined sx={{ transform: (th) => (th.direction === 'rtl' ? 'scaleX(-1)' : 'none') }} />} onClick={() => setDialog('order')}>
          {t('inpatient.detail.orderDischarge')}
        </Button>
      )}
      {perms.withdrawOrder && <Button variant="outlined" color="warning" onClick={() => setDialog('withdraw')}>{t('inpatient.detail.withdrawOrder')}</Button>}
      {perms.discharge && <Button variant="contained" onClick={() => setDialog('discharge')}>{t('inpatient.detail.discharge')}</Button>}
      {perms.cancel && <Button color="error" onClick={() => setDialog('cancel')}>{t('inpatient.detail.cancelAdmission')}</Button>}
    </>
  );

  return (
    <Box>
      <PageHeader
        back={back}
        title={<Box component="span" dir="auto">{a.patientName ?? '—'}</Box>}
        titleAdornment={
          <>
            <AdmissionStatusBadge status={a.status} />
            <StatusBadge tone="neutral" indicator="none" label={t(`inpatient.admissionType.${a.admissionType}`)} />
            {a.summaryPending && <StatusBadge tone="warning" indicator="diamond" label={t('inpatient.detail.summaryPending')} />}
          </>
        }
        subtitle={
          <Stack component="span" direction="row" sx={{ columnGap: 2.5, rowGap: 0.25, flexWrap: 'wrap' }}>
            <Box component="span">
              {t('inpatient.common.admissionNo')}{' '}
              <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600, color: 'text.primary' }}>{a.admissionNumber}</Box>
            </Box>
            {a.fileNumber !== null && (
              <Box component="span">
                {t('inpatient.common.fileNumber')}{' '}
                <Box component="span" sx={{ ...inlineNumSx, fontWeight: 600, color: 'text.primary' }}>{a.fileNumber}</Box>
              </Box>
            )}
            {a.cancelReason && <Box component="span">{t('inpatient.common.reason')}: <Box component="span" dir="auto">{a.cancelReason}</Box></Box>}
          </Stack>
        }
        actions={actions}
        meta={meta}
        tabs={
          <Tabs
            value={tab}
            onChange={(_, v: TabKey) => setFilter('tab', v)}
            variant="scrollable"
            allowScrollButtonsMobile
            aria-label={t('uiInpatient.detail.tabsLabel')}
          >
            {visibleTabs.map((key) => (
              <Tab
                key={key}
                value={key}
                id={`adm-tab-${key}`}
                aria-controls="adm-tabpanel"
                label={
                  key === 'vitals' && openAlerts > 0 ? (
                    <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: 1 }}>
                      {t('inpatient.detail.tabs.vitals')}
                      <Box
                        component="span"
                        aria-label={t('uiInpatient.detail.openAlerts', { count: openAlerts })}
                        sx={{ ...numericSx, minWidth: 18, height: 18, px: '5px', borderRadius: '9px', bgcolor: 'status.alarmSolid', color: 'status.onAlarmSolid', fontSize: 11.5, fontWeight: 600, display: 'inline-flex', alignItems: 'center', justifyContent: 'center' }}
                      >
                        {openAlerts}
                      </Box>
                    </Box>
                  ) : key === 'bill' ? t('billing.bill.tab') : t(`inpatient.detail.tabs.${key}`)
                }
              />
            ))}
          </Tabs>
        }
      />
      <ReadOnlyNotice show={ctx.readOnly} />

      <Box role="tabpanel" id="adm-tabpanel" aria-labelledby={`adm-tab-${tab}`}>
        {tab === 'overview' && <OverviewTab admission={a} />}
        {tab === 'vitals' && <VitalsTab admission={a} />}
        {tab === 'meds' && <MedicationsTab admission={a} />}
        {tab === 'notes' && <NotesTab admission={a} />}
        {tab === 'tasks' && <TasksTab admission={a} />}
        {tab === 'procedures' && <ProceduresTab admission={a} />}
        {tab === 'deposits' && <DepositsTab admission={a} />}
        {tab === 'bill' && <RunningBillPanel encounterType="Inpatient" encounterId={a.id} />}
        {tab === 'discharge' && <DischargeTab admission={a} />}
        {!ctx.isClinician && tab === 'overview' && (
          <Alert severity="info" variant="outlined" sx={{ mt: 2, borderRadius: tokens.radius }}>{t('inpatient.detail.clinicalOnly')}</Alert>
        )}
      </Box>

      {dialog === 'transfer' && <TransferDialog admission={a} onClose={() => setDialog(null)} />}
      {dialog === 'attending' && <AttendingDialog admission={a} onClose={() => setDialog(null)} />}
      {dialog === 'order' && <OrderDischargeDialog admission={a} onClose={() => setDialog(null)} />}
      {dialog === 'discharge' && <DischargeDialog admission={a} onClose={() => setDialog(null)} />}
      <ReasonDialog
        open={dialog === 'withdraw'} title={t('inpatient.detail.withdrawOrder')} required={false} loading={withdraw.isPending}
        onClose={() => setDialog(null)} onConfirm={(r) => withdraw.mutate(r)}
      />
      <ReasonDialog
        open={dialog === 'cancel'} title={t('inpatient.detail.cancelAdmission')} hint={t('inpatient.detail.cancelHint')} destructive
        loading={cancel.isPending} onClose={() => setDialog(null)} onConfirm={(r) => cancel.mutate(r)}
      />
    </Box>
  );
}

/** One hairline-separated line of a list on the work surface. */
const listRowSx = { py: '10px', borderBottom: '1px solid', borderColor: 'surface.line2', '&:first-of-type': { borderTop: '1px solid', borderTopColor: 'divider' } } as const;

function OverviewTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const perms = useAdmissionPerms(a);
  const [adding, setAdding] = useState(false);
  const [removing, setRemoving] = useState<{ id: string; name: string } | null>(null);
  const history = useQuery({ queryKey: inpatientKeys.chart(a.id, 'history'), queryFn: () => inpatientApi.history(a.id) });
  const remove = useApiMutation({
    mutationFn: (memberId: string) => inpatientApi.removeCareTeam(a.id, memberId),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.memberRemoved', onSuccess: () => setRemoving(null),
  });

  return (
    <Grid container columnSpacing={4} rowSpacing={2}>
      <Grid size={{ xs: 12, md: 5 }}>
        <ChartSection
          first
          title={t('inpatient.detail.careTeam')}
          action={perms.editCareTeam ? (
            <Button size="small" variant="outlined" startIcon={<PersonAddOutlined />} onClick={() => setAdding(true)}>{t('inpatient.detail.addMember')}</Button>
          ) : undefined}
        >
          {a.careTeam.length === 0 ? <Empty text={t('uiInpatient.detail.noCareTeam')} /> : (
            <Box component="ul" sx={{ m: 0, p: 0, listStyle: 'none' }}>
              {a.careTeam.map((m) => {
                const canRemove = perms.editCareTeam && m.role !== 'Attending' && (ctx.isDoctor || m.role === 'PrimaryNurse');
                return (
                  <Stack component="li" key={m.id} direction="row" sx={{ ...listRowSx, alignItems: 'center', justifyContent: 'space-between', gap: 1 }}>
                    <Box sx={{ minWidth: 0 }}>
                      <Typography variant="body2" sx={{ fontWeight: 600 }}>{m.name ?? '—'}</Typography>
                      <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
                        {t(`inpatient.careRole.${m.role}`)}
                        <Box component="span" sx={{ marginInlineStart: 1.5 }}>{t('uiInpatient.detail.addedAt', { time: formatDateTime(m.addedAtUtc, language) })}</Box>
                      </Typography>
                    </Box>
                    {canRemove && (
                      <Tooltip title={t('inpatient.detail.remove')}>
                        <span>
                          <IconButton size="small" disabled={remove.isPending} onClick={() => setRemoving({ id: m.id, name: m.name ?? '' })} aria-label={`${t('inpatient.detail.remove')} ${m.name ?? ''}`}>
                            <DeleteOutlined fontSize="small" />
                          </IconButton>
                        </span>
                      </Tooltip>
                    )}
                  </Stack>
                );
              })}
            </Box>
          )}
        </ChartSection>
      </Grid>
      <Grid size={{ xs: 12, md: 7 }}>
        <ChartSection first title={t('inpatient.detail.history')}>
          {history.isPending ? <LoadingState /> : history.isError ? <ErrorState onRetry={() => void history.refetch()} minHeight={120} /> : history.data.length === 0 ? (
            <Empty text={t('uiInpatient.detail.noHistory')} />
          ) : (
            <Box component="ol" sx={{ m: 0, p: 0, listStyle: 'none' }}>
              {history.data.map((h) => (
                <Box component="li" key={h.id} sx={{ ...listRowSx, display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'minmax(0,1fr) auto' }, columnGap: 2 }}>
                  <Box sx={{ minWidth: 0 }}>
                    <Typography variant="body2" sx={{ fontWeight: 600 }}>{t(`inpatient.historyAction.${h.action}`, { defaultValue: h.action })}</Typography>
                    <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
                      {t(`nav.roles.${h.actorRole}`, { defaultValue: h.actorRole })}
                      {h.reason && <Box component="span" dir="auto" sx={{ display: 'block', color: 'text.primary', mt: '2px' }}>{h.reason}</Box>}
                    </Typography>
                  </Box>
                  <Typography variant="caption" sx={{ ...numericSx, color: 'text.secondary', whiteSpace: 'nowrap' }}>{formatDateTime(h.occurredAtUtc, language)}</Typography>
                </Box>
              ))}
            </Box>
          )}
        </ChartSection>
      </Grid>
      {adding && <AddMemberDialog admission={a} onClose={() => setAdding(false)} />}
      <ConfirmDialog
        open={Boolean(removing)}
        title={t('uiInpatient.detail.removeTitle', { name: removing?.name ?? '' })}
        message={t('uiInpatient.detail.removeHint')}
        destructive
        confirmLabel={t('inpatient.detail.remove')}
        loading={remove.isPending}
        onClose={() => setRemoving(null)}
        onConfirm={() => removing && remove.mutate(removing.id)}
      />
    </Grid>
  );
}

function AddMemberDialog({ admission: a, onClose }: { admission: AdmissionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  const [role, setRole] = useState<'Consulting' | 'PrimaryNurse'>(ctx.isDoctor ? 'Consulting' : 'PrimaryNurse');
  const [userId, setUserId] = useState('');
  const doctors = useDoctorOptions(role === 'Consulting');
  const openAdmissions = useQuery({
    queryKey: inpatientKeys.admissions({ branchId: ctx.branchId, status: 'Admitted', pageSize: 100 }),
    queryFn: () => inpatientApi.listAdmissions({ branchId: ctx.branchId ?? undefined, status: 'Admitted', pageSize: 100 }),
    enabled: role === 'PrimaryNurse' && !ctx.isAdmin,
  });
  const nurses = useNurseOptions(openAdmissions.data?.items ?? [], role === 'PrimaryNurse');
  const options = (role === 'Consulting' ? doctors.options : nurses.options).filter(
    (o) => !a.careTeam.some((m) => m.userId === o.userId),
  );
  const add = useApiMutation({
    mutationFn: () => inpatientApi.addCareTeam(a.id, { userId, role }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.memberAdded', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !add.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('inpatient.detail.addMember')} onClose={() => !add.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField select label={t('inpatient.detail.memberRole')} value={role} onChange={(e) => { setRole(e.target.value as 'Consulting' | 'PrimaryNurse'); setUserId(''); }}
            helperText={ctx.isDesk ? t('inpatient.detail.deskNurseOnly') : undefined}>
            {ctx.isDoctor && <MenuItem value="Consulting">{t('inpatient.careRole.Consulting')}</MenuItem>}
            <MenuItem value="PrimaryNurse">{t('inpatient.careRole.PrimaryNurse')}</MenuItem>
          </TextField>
          <TextField select required label={t('inpatient.detail.member')} value={userId} onChange={(e) => setUserId(e.target.value)}
            helperText={role === 'PrimaryNurse' && !nurses.fromDirectory ? t('inpatient.detail.nurseListPartial') : undefined}>
            {options.map((o) => <MenuItem key={o.userId} value={o.userId}>{o.name}</MenuItem>)}
          </TextField>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={add.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!userId || add.isPending} onClick={() => add.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function TransferDialog({ admission: a, onClose }: { admission: AdmissionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const [bed, setBed] = useState('');
  const [reason, setReason] = useState('');
  const [override, setOverride] = useState(false);
  const board = useQuery({ queryKey: inpatientKeys.bedBoard(a.branchId), queryFn: () => inpatientApi.bedBoard(a.branchId) });
  const beds = (board.data?.wards ?? []).flatMap((w) => w.beds.filter((b) => b.status === 'Available').map((b) => ({ id: b.bedId, label: t('uiInpatient.common.bedOption', { ward: w.name, room: b.roomCode, bed: b.label }) })));
  const move = useApiMutation({
    mutationFn: () => inpatientApi.transfer(a.id, { toBedId: bed, reason: reason.trim(), overrideGenderPolicy: override }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS,
    success: (r) => t('inpatient.detail.transferred', { bed: r.bedLabel ?? '' }), onSuccess: onClose,
  });
  const mismatch = move.error instanceof ApiError && move.error.code === 'WARD_GENDER_MISMATCH';
  return (
    <Dialog open onClose={() => !move.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('inpatient.detail.transferTitle')} onClose={() => !move.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField select required label={t('inpatient.detail.toBed')} value={bed} onChange={(e) => setBed(e.target.value)}
            helperText={beds.length === 0 && !board.isLoading ? t('inpatient.admit.noBeds') : t('inpatient.admit.bedHint')}>
            {beds.map((b) => <MenuItem key={b.id} value={b.id}>{b.label}</MenuItem>)}
          </TextField>
          <TextField required multiline minRows={2} label={t('inpatient.common.reason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))} />
          {(mismatch || override) && (
            <FormControlLabel control={<Checkbox checked={override} onChange={(e) => setOverride(e.target.checked)} />} label={t('inpatient.admit.override')} />
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={move.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!bed || !reason.trim() || move.isPending} onClick={() => move.mutate()}>{t('inpatient.detail.transfer')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function AttendingDialog({ admission: a, onClose }: { admission: AdmissionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const doctors = useDoctorOptions();
  const [doctorId, setDoctorId] = useState('');
  const [reason, setReason] = useState('');
  const change = useApiMutation({
    mutationFn: () => inpatientApi.changeAttending(a.id, { doctorUserId: doctorId, reason: reason.trim() || null }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.attendingChanged', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !change.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('inpatient.detail.changeAttending')} onClose={() => !change.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField select required label={t('inpatient.detail.newAttending')} value={doctorId} onChange={(e) => setDoctorId(e.target.value)} disabled={doctors.isLoading}>
            {doctors.options.filter((d) => d.userId !== a.attendingDoctorUserId).map((d) => <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>)}
          </TextField>
          <TextField multiline minRows={2} label={t('inpatient.common.reason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={change.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!doctorId || change.isPending} onClick={() => change.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function DischargeDialog({ admission: a, onClose }: { admission: AdmissionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  const perms = useAdmissionPerms(a);
  const ordered = a.status === 'DischargeOrdered';
  // Without an order only AMA (Doctor/Nurse) or Death (treating doctor) are accepted by the backend.
  const allowed = DISCHARGE_TYPES.filter((d) => {
    if (d === 'Death') return perms.treatingDoctor;
    if (d === 'AgainstMedicalAdvice') return ctx.isClinician;
    return ordered && d === a.dischargeType;
  });
  const [type, setType] = useState<DischargeType | ''>(ordered ? (a.dischargeType ?? '') : (allowed[0] ?? ''));
  const [at, setAt] = useState(toDateTimeInput());
  const run = useApiMutation({
    mutationFn: () => inpatientApi.discharge(a.id, { dischargeType: type || null, dischargedAtUtc: fromDateTimeInput(at) }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.detail.discharged', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !run.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('inpatient.detail.dischargeTitle')} onClose={() => !run.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {!ordered && <Alert severity="info">{t('inpatient.detail.dischargeHint')}</Alert>}
          <TextField select required label={t('inpatient.discharge.type')} value={type} onChange={(e) => setType(e.target.value as DischargeType)}>
            {allowed.map((d) => <MenuItem key={d} value={d}>{t(`inpatient.dischargeType.${d}`)}</MenuItem>)}
          </TextField>
          <TextField type="datetime-local" label={t('inpatient.common.time')} value={at} onChange={(e) => setAt(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={run.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!type || run.isPending} onClick={() => run.mutate()}>{t('inpatient.detail.discharge')}</Button>
      </DialogActions>
    </Dialog>
  );
}
