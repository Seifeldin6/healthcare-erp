import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, Grid, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { inlineNumSx, ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import {
  inpatientApi, inpatientKeys, type HandoverDraftPatient, type HandoverEntry, type HandoverResponse,
  type HandoverStatus,
} from '../api/inpatientApi';
import { BandBadge, INPATIENT_ERRORS, NoBranchNotice, ReadOnlyNotice, toDateInput } from '../components/inpatientUi';
import { ChartSection, Empty } from '../components/chart/chartShared';
import { useInpatientContext, useNurseOptions, useWards, type StaffOption } from '../hooks/useInpatientContext';

type Sbar = Omit<HandoverEntry, 'admissionId'>;
const blank: Sbar = { situation: null, background: null, assessment: null, recommendation: null };
const SBAR = ['situation', 'background', 'assessment', 'recommendation'] as const;
const HANDOVER_BADGE: Record<HandoverStatus, { tone: 'success' | 'info' | 'warning'; shape: 'dot' | 'diamond' }> = {
  Draft: { tone: 'warning', shape: 'diamond' }, Given: { tone: 'info', shape: 'dot' }, Acknowledged: { tone: 'success', shape: 'dot' },
};

function HandoverStatusBadge({ status }: { status: HandoverStatus }) {
  const { t } = useTranslation();
  const b = HANDOVER_BADGE[status] ?? HANDOVER_BADGE.Draft;
  return <StatusBadge tone={b.tone} indicator={b.shape} label={t(`inpatient.handoverStatus.${status}`)} />;
}

/** A shift code like "N" or "D-12" next to its date, kept left-to-right. */
const ShiftCode = ({ code }: { code: string }) => (
  <Box component="span" translate="no" sx={{ ...numericSx, ...ltrIsolateSx, fontSize: 12, fontWeight: 600, px: '5px', borderRadius: tokens.radiusSm, border: '1px solid', borderColor: 'divider', color: 'text.secondary' }}>
    {code}
  </Box>
);

/** Nurse shift handover (SBAR) — every handover endpoint is Nurse-only in the backend. */
export function HandoverPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const wards = useWards(ctx.branchId);
  const activeWards = (wards.data ?? []).filter((w) => w.isActive);
  const { filters, setFilter } = useUrlFilters({ ward: '' });
  const ward = (filters.ward && activeWards.some((w) => w.id === filters.ward) ? filters.ward : '') || activeWards[0]?.id || '';
  const [openId, setOpenId] = useState<string | null>(null);

  const draft = useQuery({ queryKey: inpatientKeys.handoverDraft(ward), queryFn: () => inpatientApi.handoverDraft(ward), enabled: Boolean(ward) });
  const list = useQuery({ queryKey: inpatientKeys.handovers(ward), queryFn: () => inpatientApi.listHandovers(ward), enabled: Boolean(ward) });
  const wardAdmissions = useQuery({
    queryKey: inpatientKeys.admissions({ wardId: ward, pageSize: 100 }),
    queryFn: () => inpatientApi.listAdmissions({ wardId: ward, pageSize: 100, branchId: ctx.branchId ?? undefined }),
    enabled: Boolean(ward),
  });
  const nurses = useNurseOptions(wardAdmissions.data?.items ?? []);
  const nameOf = (id: string, all: StaffOption[]) => (id === ctx.userId ? t('inpatient.handover.you') : all.find((n) => n.userId === id)?.name ?? `${id.slice(0, 8)}…`);

  if (!ctx.isNurse) return (<><PageHeader title={t('inpatient.handover.title')} /><Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>{t('inpatient.handover.nurseOnly')}</Alert></>);
  if (!ctx.branchId) return (<><PageHeader title={t('inpatient.handover.title')} /><NoBranchNotice /></>);

  const cols: Column<HandoverResponse>[] = [
    { id: 'date', header: t('inpatient.handover.shiftDate'), nowrap: true, render: (h) => (
      <Stack direction="row" sx={{ alignItems: 'center', gap: 1 }}>
        <span>{formatDate(h.shiftDate, language)}</span>
        <ShiftCode code={h.shiftCode} />
      </Stack>
    ) },
    { id: 'out', header: t('inpatient.handover.outgoing'), render: (h) => nameOf(h.outgoingNurseUserId, nurses.options) },
    { id: 'in', header: t('inpatient.handover.incoming'), render: (h) => nameOf(h.receivingNurseUserId, nurses.options) },
    { id: 'status', header: t('inpatient.common.status'), render: (h) => <HandoverStatusBadge status={h.status} /> },
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (h) => formatDateTime(h.acknowledgedAtUtc ?? h.givenAtUtc ?? h.createdAtUtc, language) },
  ];

  return (
    <Box>
      <PageHeader title={t('inpatient.handover.title')} subtitle={t('inpatient.handover.subtitle')} />
      <ReadOnlyNotice show={ctx.readOnly} />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap' }}>
        <TextField select size="small" label={t('inpatient.handover.ward')} value={ward} onChange={(e) => setFilter('ward', e.target.value)} sx={{ minWidth: 240 }}
          disabled={activeWards.length === 0}>
          {activeWards.map((w) => <MenuItem key={w.id} value={w.id}>{w.name}</MenuItem>)}
        </TextField>
      </FilterBar>
      {!ward ? <Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>{t('inpatient.handover.chooseWard')}</Alert> : (
        <Grid container columnSpacing={4} rowSpacing={2}>
          <Grid size={{ xs: 12, lg: 7 }}>
            {draft.isPending ? <LoadingState /> : draft.isError ? <ErrorState onRetry={() => void draft.refetch()} /> : (
              <StartHandover key={ward} wardId={ward} patients={draft.data.patients} nurses={nurses.options} readOnly={ctx.readOnly} />
            )}
          </Grid>
          <Grid size={{ xs: 12, lg: 5 }}>
            <ChartSection first title={t('inpatient.handover.list')}>
              <DataTable columns={cols} rows={list.data} getRowId={(h) => h.id} loading={list.isPending} error={list.isError}
                onRetry={() => void list.refetch()} emptyTitle={t('inpatient.handover.empty')} emptyDescription={t('uiInpatient.handover.emptyHint')}
                onRowClick={(h) => setOpenId(h.id)} selectedRowId={openId} />
            </ChartSection>
          </Grid>
        </Grid>
      )}
      {openId && <HandoverDialog id={openId} patients={draft.data?.patients ?? []} nameOf={(id) => nameOf(id, nurses.options)} onClose={() => setOpenId(null)} />}
    </Box>
  );
}

function StartHandover({ wardId, patients, nurses, readOnly }: { wardId: string; patients: HandoverDraftPatient[]; nurses: StaffOption[]; readOnly: boolean }) {
  const { t } = useTranslation();
  const [included, setIncluded] = useState<Record<string, boolean>>(() => Object.fromEntries(patients.map((p) => [p.admissionId, true])));
  const [sbar, setSbar] = useState<Record<string, Sbar>>({});
  const [date, setDate] = useState(toDateInput());
  const [shift, setShift] = useState('');
  const [receiver, setReceiver] = useState('');
  const entries: HandoverEntry[] = patients.filter((p) => included[p.admissionId]).map((p) => ({ admissionId: p.admissionId, ...(sbar[p.admissionId] ?? blank) }));
  const start = useApiMutation({
    mutationFn: () => inpatientApi.startHandover({ wardId, shiftDate: date, shiftCode: shift.trim(), receivingNurseUserId: receiver, entries }),
    invalidate: [inpatientKeys.handovers(wardId)], errorCodes: INPATIENT_ERRORS, success: 'inpatient.handover.started',
  });
  const setField = (id: string, k: keyof Sbar, v: string) => setSbar((s) => ({ ...s, [id]: { ...(s[id] ?? blank), [k]: v.slice(0, 4000) || null } }));

  return (
    <ChartSection first title={t('inpatient.handover.draft')}>
        {patients.length === 0 ? <Empty text={t('inpatient.handover.noPatients')} /> : (
          <Box sx={{ borderTop: '1px solid', borderColor: 'divider' }}>
            {patients.map((p) => (
              <Box key={p.admissionId} sx={{ py: 1.25, borderBottom: '1px solid', borderColor: 'divider', opacity: included[p.admissionId] ? 1 : 0.6 }}>
                <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }} useFlexGap>
                  <Checkbox checked={Boolean(included[p.admissionId])} onChange={(e) => setIncluded((s) => ({ ...s, [p.admissionId]: e.target.checked }))}
                    slotProps={{ input: { 'aria-label': `${t('inpatient.handover.include')} ${p.patientName ?? ''}` } }} />
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>{p.patientName ?? '—'}</Typography>
                  {p.bedLabel && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('uiInpatient.detail.bedLabel', { bed: p.bedLabel })}</Typography>}
                  <Typography variant="caption" sx={{ ...numericSx, ...ltrIsolateSx, color: 'text.secondary' }}>{p.admissionNumber}</Typography>
                  {p.latestEarlyWarningBand && <BandBadge band={p.latestEarlyWarningBand} score={p.latestEarlyWarningScore} />}
                  {p.openAlerts > 0 && <StatusBadge tone="error" indicator="dot" label={t('inpatient.handover.alertsShort', { n: p.openAlerts })} />}
                  {p.dosesDueOrOverdueNextHours > 0 && <StatusBadge tone="warning" indicator="diamond" label={t('inpatient.handover.dosesShort', { n: p.dosesDueOrOverdueNextHours })} />}
                  <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.handover.notesShort', { n: p.notesSinceLastHandover })}</Typography>
                </Stack>
                {included[p.admissionId] && (
                  <Grid container spacing={1} sx={{ mt: 0.5 }}>
                    {SBAR.map((k) => (
                      <Grid key={k} size={{ xs: 12, sm: 6 }}>
                        <TextField fullWidth size="small" multiline minRows={2} label={t(`inpatient.handover.${k}`)} value={sbar[p.admissionId]?.[k] ?? ''} onChange={(e) => setField(p.admissionId, k, e.target.value)} />
                      </Grid>
                    ))}
                  </Grid>
                )}
              </Box>
            ))}
          </Box>
        )}
        <Grid container spacing={2} sx={{ mt: 1.5 }}>
          <Grid size={{ xs: 12, sm: 4 }}>
            <TextField fullWidth type="date" label={t('inpatient.handover.shiftDate')} value={date} onChange={(e) => setDate(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 3 }}>
            <TextField fullWidth required label={t('inpatient.handover.shiftCode')} helperText={t('inpatient.handover.shiftHint')} value={shift} onChange={(e) => setShift(e.target.value.slice(0, 20))} />
          </Grid>
          <Grid size={{ xs: 12, sm: 5 }}>
            <TextField select fullWidth required label={t('inpatient.handover.receiving')} value={receiver} onChange={(e) => setReceiver(e.target.value)}
              helperText={nurses.length === 0 ? t('inpatient.handover.noNurses') : undefined}>
              {nurses.map((n) => <MenuItem key={n.userId} value={n.userId}>{n.name}</MenuItem>)}
            </TextField>
          </Grid>
        </Grid>
        <Stack direction="row" sx={{ justifyContent: 'flex-end', mt: 2 }}>
          <Button variant="contained" disabled={readOnly || !shift.trim() || !receiver || !date || start.isPending} onClick={() => start.mutate()}>
            {t('inpatient.handover.start')}
          </Button>
        </Stack>
    </ChartSection>
  );
}

function HandoverDialog({ id, patients, nameOf, onClose }: { id: string; patients: HandoverDraftPatient[]; nameOf: (id: string) => string; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const q = useQuery({ queryKey: inpatientKeys.handover(id), queryFn: () => inpatientApi.getHandover(id) });
  const [edits, setEdits] = useState<Record<string, Sbar> | null>(null);
  const [acking, setAcking] = useState(false);
  const h = q.data;
  const names = useMemo(() => new Map(patients.map((p) => [p.admissionId, p.bedLabel ? t('uiInpatient.handover.patientBed', { name: p.patientName ?? '—', bed: p.bedLabel }) : (p.patientName ?? '—')])), [patients, t]);
  const inv = [inpatientKeys.handover(id), ['inpatient', 'handovers']];
  const isOutgoing = h?.outgoingNurseUserId === ctx.userId;
  const isReceiving = h?.receivingNurseUserId === ctx.userId;
  const editable = Boolean(h && isOutgoing && h.status === 'Draft' && !ctx.readOnly);

  const saveEntries = useApiMutation({
    mutationFn: () => inpatientApi.replaceHandoverEntries(id, h!.entries.map((e) => ({ admissionId: e.admissionId, ...(edits?.[e.admissionId] ?? e) }))),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.handover.saved', onSuccess: () => setEdits(null),
  });
  const give = useApiMutation({ mutationFn: () => inpatientApi.giveHandover(id), invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.handover.given' });
  const ack = useApiMutation({
    mutationFn: (note: string) => inpatientApi.acknowledgeHandover(id, note || null),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.handover.acknowledged', onSuccess: () => setAcking(false),
  });

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <FormDialogHeader title={t('inpatient.handover.title')} onClose={onClose} />
      <DialogContent>
        {q.isPending ? <LoadingState /> : q.isError || !h ? <ErrorState onRetry={() => void q.refetch()} /> : (
          <Stack spacing={1.5}>
            <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: { xs: 'repeat(2, minmax(0,1fr))', sm: 'repeat(4, minmax(0,1fr))' }, gap: 1.5, pb: 1.5, borderBottom: '1px solid', borderColor: 'divider' }}>
              {[
                { k: 'shift', label: t('inpatient.handover.shiftDate'), value: <Stack component="span" direction="row" sx={{ gap: 1, alignItems: 'center' }}><Box component="span" sx={inlineNumSx}>{formatDate(h.shiftDate, language)}</Box><ShiftCode code={h.shiftCode} /></Stack> },
                { k: 'out', label: t('inpatient.handover.outgoing'), value: nameOf(h.outgoingNurseUserId) },
                { k: 'in', label: t('inpatient.handover.incoming'), value: nameOf(h.receivingNurseUserId) },
                { k: 'status', label: t('inpatient.common.status'), value: <HandoverStatusBadge status={h.status} /> },
              ].map((x) => (
                <Box key={x.k} sx={{ minWidth: 0 }}>
                  <Box component="dt" sx={{ fontSize: 12, color: 'text.secondary' }}>{x.label}</Box>
                  <Box component="dd" sx={{ m: 0, fontSize: 14, fontWeight: 500 }}>{x.value}</Box>
                </Box>
              ))}
            </Box>
            {h.acknowledgmentNote && <Alert severity="success" variant="outlined" sx={{ borderRadius: tokens.radius }}>{h.acknowledgmentNote}</Alert>}
            {h.entries.map((e) => (
              <Box key={e.id} sx={{ pb: 1.5, borderBottom: '1px solid', borderColor: 'surface.line2' }}>
                <Typography variant="body2" sx={{ fontWeight: 600, mb: 1 }}>{names.get(e.admissionId) ?? e.admissionId.slice(0, 8)}</Typography>
                <Grid container spacing={1}>
                  {SBAR.map((k) => (
                    <Grid key={k} size={{ xs: 12, sm: 6 }}>
                      {editable ? (
                        <TextField fullWidth size="small" multiline minRows={2} label={t(`inpatient.handover.${k}`)}
                          value={(edits?.[e.admissionId] ?? e)[k] ?? ''}
                          onChange={(ev) => setEdits((s) => ({ ...s, [e.admissionId]: { ...(s?.[e.admissionId] ?? e), [k]: ev.target.value.slice(0, 4000) || null } }))} />
                      ) : (
                        <>
                          <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t(`inpatient.handover.${k}`)}</Typography>
                          <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap' }}>{e[k] ?? '—'}</Typography>
                        </>
                      )}
                    </Grid>
                  ))}
                </Grid>
              </Box>
            ))}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{t('inpatient.common.close')}</Button>
        {editable && edits && <Button disabled={saveEntries.isPending} onClick={() => saveEntries.mutate()}>{t('inpatient.handover.saveEntries')}</Button>}
        {editable && <Button variant="contained" disabled={give.isPending || Boolean(edits) || (h?.entries.length ?? 0) === 0} onClick={() => give.mutate()}>{t('inpatient.handover.give')}</Button>}
        {h && isReceiving && h.status === 'Given' && !ctx.readOnly && <Button variant="contained" onClick={() => setAcking(true)}>{t('inpatient.handover.acknowledge')}</Button>}
      </DialogActions>
      <ReasonDialog open={acking} title={t('inpatient.handover.acknowledge')} label={t('inpatient.handover.ackNote')} required={false} maxLength={2000}
        loading={ack.isPending} onClose={() => setAcking(false)} onConfirm={(note) => ack.mutate(note)} />
    </Dialog>
  );
}
