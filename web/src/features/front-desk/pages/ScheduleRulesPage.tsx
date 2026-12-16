import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, IconButton, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import EventBusyOutlined from '@mui/icons-material/EventBusyOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { EmptyState } from '@/shared/components/EmptyState';
import { FilterBar } from '@/shared/components/FilterBar';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { FRONT_DESK_ERRORS } from '@/shared/i18n/locales/modules/frontDesk';
import { useDoctorOptions } from '@/features/inpatient/hooks/useInpatientContext';
import { fromDateTimeInput, toDateTimeInput } from '@/features/inpatient/components/inpatientUi';
import {
  DAYS_OF_WEEK, frontDeskApi, frontDeskKeys,
  type DayOfWeek, type DoctorWorkingHoursResponse, type ScheduleBlockKind, type ScheduleBlockResponse, type WorkingHoursDay,
} from '../api/frontDeskApi';
import { useDeskContext } from '../hooks/useDeskContext';
import { DeskSection, NoBranchState, dayStartIso, nextDayStartIso, useUrlPage } from '../components/deskUi';

/** Doctor schedule rules: working hours, free follow-up window, vacations/holidays. */
export function ScheduleRulesPage() {
  const { t } = useTranslation();
  const ctx = useDeskContext();
  const doctors = useDoctorOptions(!ctx.isDoctor);
  const f = useUrlFilters({ doctor: '' }, { resetOnChange: ['page'] });
  const picked = f.filters.doctor;
  const doctorId = ctx.isDoctor ? ctx.userId ?? '' : picked;
  const pickedName = doctors.options.find((d) => d.userId === picked)?.name;
  return (
    <Box>
      <PageHeader
        title={t('frontDesk.rules.title')}
        subtitle={t('frontDesk.rules.subtitle')}
        meta={ctx.branchId ? [
          { id: 'branch', label: t('frontDesk.common.branch'), value: ctx.branchName ?? '—', emphasis: true },
          { id: 'doctor', label: t('frontDesk.common.doctor'), value: ctx.isDoctor ? ctx.fullName ?? '—' : pickedName ?? t('uiDesk.rules.noDoctorPicked') },
        ] : undefined}
      />
      {ctx.readOnly && <Alert severity="warning" sx={{ mb: 2 }}>{t('frontDesk.common.readOnly')}</Alert>}
      {!ctx.branchId ? <NoBranchState /> : (
        <>
          {!ctx.isDoctor && (
            <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap' }} onClear={f.clear} canClear={f.activeCount > 0}>
              <TextField select size="small" name="doctor" label={t('frontDesk.rules.pickDoctor')} value={doctors.options.some((d) => d.userId === picked) ? picked : ''}
                onChange={(e) => f.setFilter('doctor', e.target.value)} sx={{ minWidth: 260 }}
                helperText={!picked ? t('uiDesk.rules.pickDoctorHint') : undefined}>
                <MenuItem value="">{t('frontDesk.common.allDoctors')}</MenuItem>
                {doctors.options.map((d) => <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>)}
              </TextField>
            </FilterBar>
          )}
          {doctorId && (
            <>
              <WorkingHoursCard key={`wh-${doctorId}`} doctorId={doctorId} branchId={ctx.branchId} readOnly={ctx.readOnly} />
              <FollowUpCard key={`fu-${doctorId}`} doctorId={doctorId} canEdit={ctx.isAdmin && !ctx.readOnly} />
            </>
          )}
          <BlocksCard doctorId={doctorId} branchId={ctx.branchId} readOnly={ctx.readOnly} />
        </>
      )}
    </Box>
  );
}

const hhmm = (v: string) => v.slice(0, 5);
const toMinutes = (v: string) => Number(v.slice(0, 2)) * 60 + Number(v.slice(3, 5));

function intervalsValid(days: WorkingHoursDay[]): boolean {
  if (days.length > 28) return false;
  for (const d of days) if (!/^\d{2}:\d{2}$/.test(hhmm(d.start)) || !/^\d{2}:\d{2}$/.test(hhmm(d.end)) || toMinutes(d.end) <= toMinutes(d.start)) return false;
  for (const day of DAYS_OF_WEEK) {
    const list = days.filter((d) => d.dayOfWeek === day).sort((a, b) => toMinutes(a.start) - toMinutes(b.start));
    for (let i = 1; i < list.length; i++) if (toMinutes(list[i]!.start) < toMinutes(list[i - 1]!.end)) return false;
  }
  return true;
}

function WorkingHoursCard({ doctorId, branchId, readOnly }: { doctorId: string; branchId: string; readOnly: boolean }) {
  const { t } = useTranslation();
  const q = useQuery({ queryKey: frontDeskKeys.workingHours(doctorId, branchId), queryFn: () => frontDeskApi.workingHours(doctorId, branchId) });
  return (
    <DeskSection id="rules-hours" title={t('frontDesk.rules.hours')}>
      <Typography sx={{ fontSize: 13, color: 'text.secondary', mt: -1, mb: 1.5, maxWidth: 760 }}>{t('frontDesk.rules.hoursHint')}</Typography>
      {q.isPending ? <LoadingState /> : q.isError ? <ErrorState onRetry={() => void q.refetch()} minHeight={120} /> : <HoursEditor key={JSON.stringify(q.data.days)} data={q.data} readOnly={readOnly} />}
    </DeskSection>
  );
}

function HoursEditor({ data, readOnly }: { data: DoctorWorkingHoursResponse; readOnly: boolean }) {
  const { t } = useTranslation();
  const [days, setDays] = useState<WorkingHoursDay[]>(data.days.map((d) => ({ ...d, start: hhmm(d.start), end: hhmm(d.end) })));
  const valid = intervalsValid(days);
  const save = useApiMutation({
    mutationFn: () => frontDeskApi.setWorkingHours(data.doctorUserId, data.hospitalCenterId, days.map((d) => ({ dayOfWeek: d.dayOfWeek, start: `${hhmm(d.start)}:00`, end: `${hhmm(d.end)}:00` }))),
    invalidate: [frontDeskKeys.workingHours(data.doctorUserId, data.hospitalCenterId)], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.rules.hoursSaved',
  });
  const update = (i: number, patch: Partial<WorkingHoursDay>) => setDays((s) => s.map((d, j) => (j === i ? { ...d, ...patch } : d)));
  return (
    <Box sx={{ maxWidth: 760 }}>
      <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('frontDesk.rules.timeZone', { tz: data.timeZone })}</Typography>
      {days.length === 0 ? (
        <EmptyState icon={<ScheduleOutlined />} title={t('frontDesk.rules.noHours')} description={readOnly ? undefined : t('uiDesk.rules.noHoursHint')} minHeight={120} />
      ) : (
        <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, mt: 1, borderTop: 1, borderColor: 'divider' }}>
          {days.map((d, i) => (
            <Box component="li" key={i} sx={{ display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, gap: 1, alignItems: { sm: 'center' }, py: 1, borderBottom: 1, borderColor: 'surface.line2' }}>
              <TextField select size="small" label={t('frontDesk.rules.day')} value={d.dayOfWeek} onChange={(e) => update(i, { dayOfWeek: e.target.value as DayOfWeek })} sx={{ minWidth: 160 }} disabled={readOnly}>
                {DAYS_OF_WEEK.map((w) => <MenuItem key={w} value={w}>{t(`frontDesk.days.${w}`)}</MenuItem>)}
              </TextField>
              <TextField size="small" type="time" label={t('frontDesk.rules.start')} value={d.start} onChange={(e) => update(i, { start: e.target.value })}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} disabled={readOnly} />
              <TextField size="small" type="time" label={t('frontDesk.rules.end')} value={d.end} onChange={(e) => update(i, { end: e.target.value })}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} disabled={readOnly} />
              {!readOnly && (
                <IconButton aria-label={t('uiDesk.rules.removeInterval', { day: t(`frontDesk.days.${d.dayOfWeek}`) })} onClick={() => setDays((s) => s.filter((_, j) => j !== i))}>
                  <DeleteOutlined />
                </IconButton>
              )}
            </Box>
          ))}
        </Box>
      )}
      {!valid && <Alert severity="warning" sx={{ mt: 1.5 }}>{t('frontDesk.rules.invalidInterval')}</Alert>}
      {!readOnly && (
        <Stack direction="row" sx={{ justifyContent: 'space-between', mt: 1.5, gap: 1, flexWrap: 'wrap' }}>
          <Button variant="outlined" startIcon={<AddOutlined />} disabled={days.length >= 28} onClick={() => setDays((s) => [...s, { dayOfWeek: 'Saturday', start: '09:00', end: '17:00' }])}>{t('frontDesk.rules.addInterval')}</Button>
          <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('frontDesk.common.save')}</Button>
        </Stack>
      )}
    </Box>
  );
}

function FollowUpCard({ doctorId, canEdit }: { doctorId: string; canEdit: boolean }) {
  const { t } = useTranslation();
  const q = useQuery({ queryKey: frontDeskKeys.followUp(doctorId), queryFn: () => frontDeskApi.followUpPolicy(doctorId) });
  const [days, setDays] = useState<string | null>(null);
  const value = days ?? (q.data ? String(q.data.freeFollowUpDays) : '');
  const n = Number(value);
  const valid = value.trim() !== '' && Number.isInteger(n) && n >= 0 && n <= 90;
  const save = useApiMutation({
    mutationFn: () => frontDeskApi.setFollowUpPolicy(doctorId, n),
    invalidate: [frontDeskKeys.followUp(doctorId)], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.rules.followUpSaved', onSuccess: () => setDays(null),
  });
  return (
    <DeskSection id="rules-follow-up" title={t('frontDesk.rules.followUp')}>
      <Typography sx={{ fontSize: 13, color: 'text.secondary', mt: -1, mb: 1.5, maxWidth: 760 }}>{t('frontDesk.rules.followUpHint')}</Typography>
      {q.isPending ? <LoadingState /> : q.isError ? <ErrorState onRetry={() => void q.refetch()} minHeight={100} /> : (
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'flex-start' } }}>
          <TextField size="small" type="number" name="freeFollowUpDays" label={t('frontDesk.rules.followUpDays')} value={value} disabled={!canEdit} onChange={(e) => setDays(e.target.value)}
            error={days !== null && !valid} helperText={days !== null && !valid ? t('uiDesk.rules.followUpInvalid') : undefined}
            slotProps={{ htmlInput: { min: 0, max: 90, dir: 'ltr', inputMode: 'numeric' } }} sx={{ width: 200 }} />
          {canEdit ? <Button variant="contained" sx={{ minHeight: 40 }} disabled={!valid || days === null || save.isPending} onClick={() => save.mutate()}>{t('frontDesk.common.save')}</Button>
            : <Typography sx={{ fontSize: 12.5, color: 'text.secondary', alignSelf: { sm: 'center' } }}>{t('frontDesk.rules.adminOnly')}</Typography>}
        </Stack>
      )}
    </DeskSection>
  );
}

function BlocksCard({ doctorId, branchId, readOnly }: { doctorId: string; branchId: string; readOnly: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useDeskContext();
  const doctors = useDoctorOptions(!ctx.isDoctor);
  const names = useMemo(() => new Map(doctors.options.map((d) => [d.userId, d.name])), [doctors.options]);
  const [now] = useState(() => new Date().toISOString());
  // Empty "from" = upcoming only (blocks that have not ended yet, as before); a date opens the past too.
  const f = useUrlFilters({ from: '', to: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const rangeBad = Boolean(f.filters.from && f.filters.to && f.filters.from > f.filters.to);
  const query = {
    hospitalCenterId: branchId, doctorUserId: doctorId || undefined, pageNumber: page, pageSize: 50,
    // Backend: EndUtc > from, StartUtc < to (so "to" is sent as the start of the next local day).
    from: f.filters.from ? dayStartIso(f.filters.from) : now,
    to: nextDayStartIso(f.filters.to),
  };
  const q = useQuery({ queryKey: frontDeskKeys.blocks(query), queryFn: () => frontDeskApi.listBlocks(query), placeholderData: keepPreviousData, enabled: !rangeBad });
  const filtered = f.activeCount > 0;
  const [adding, setAdding] = useState(false);
  const [deleting, setDeleting] = useState<ScheduleBlockResponse | null>(null);
  const del = useApiMutation({
    mutationFn: (id: string) => frontDeskApi.deleteBlock(id),
    invalidate: [['front-desk', 'blocks']], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.rules.blockDeleted', onSuccess: () => setDeleting(null),
  });
  const canDelete = (b: ScheduleBlockResponse) => !readOnly && (!ctx.isDoctor || b.doctorUserId === ctx.userId);
  const ended = (b: ScheduleBlockResponse) => new Date(b.endUtc).getTime() <= Date.now();
  const cols: Column<ScheduleBlockResponse>[] = [
    {
      id: 'kind', header: t('frontDesk.rules.kind'),
      render: (b) => (
        <StatusBadge tone={ended(b) ? 'neutral' : b.kind === 'Holiday' ? 'info' : 'warning'} indicator={ended(b) ? 'ring' : b.kind === 'Holiday' ? 'square' : 'diamond'}
          label={t(`frontDesk.rules.${b.kind}`)} />
      ),
    },
    { id: 'who', header: t('frontDesk.common.doctor'), render: (b) => (b.doctorUserId ? names.get(b.doctorUserId) ?? (b.doctorUserId === ctx.userId ? ctx.fullName : '—') : t('frontDesk.rules.wholeTenant')) },
    { id: 'scope', header: t('frontDesk.rules.scope'), render: (b) => t(b.hospitalCenterId ? 'frontDesk.rules.thisBranch' : 'frontDesk.rules.allBranches') },
    { id: 'from', header: t('frontDesk.common.from'), nowrap: true, render: (b) => <Box component="span" sx={numericSx}>{formatDateTime(b.startUtc, language)}</Box> },
    { id: 'to', header: t('frontDesk.common.to'), nowrap: true, render: (b) => <Box component="span" sx={numericSx}>{formatDateTime(b.endUtc, language)}</Box> },
    { id: 'reason', header: t('frontDesk.common.reason'), render: (b) => <Box component="span" dir="auto" sx={{ overflowWrap: 'anywhere' }}>{b.reason}</Box> },
    {
      id: 'act', header: t('uiDesk.actions'), align: 'end',
      render: (b) => (canDelete(b) ? (
        <IconButton size="small" aria-label={t('uiDesk.rules.deleteBlock', { kind: t(`frontDesk.rules.${b.kind}`), date: formatDateTime(b.startUtc, language) })} onClick={() => setDeleting(b)}>
          <DeleteOutlined fontSize="small" />
        </IconButton>
      ) : null),
    },
  ];
  return (
    <DeskSection
      id="rules-blocks"
      title={t('frontDesk.rules.blocks')}
      note={f.filters.from ? undefined : t('uiDesk.rules.upcomingOnly')}
      actions={!readOnly ? <Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setAdding(true)}>{t('frontDesk.rules.addBlock')}</Button> : undefined}
    >
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={filtered}>
        <TextField size="small" type="date" name="from" label={t('frontDesk.common.from')} value={f.filters.from} onChange={(e) => f.setFilter('from', e.target.value)}
          helperText={!f.filters.from ? t('uiDesk.rules.fromHint') : undefined}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: f.filters.to || undefined } }} sx={{ width: 190 }} />
        <TextField size="small" type="date" name="to" label={t('frontDesk.common.to')} value={f.filters.to} onChange={(e) => f.setFilter('to', e.target.value)}
          error={rangeBad} helperText={rangeBad ? t('uiDesk.rangeInvalid') : undefined}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: f.filters.from || undefined } }} sx={{ width: 190 }} />
      </FilterBar>
      {!rangeBad && !q.isPending && !q.isError && (q.data?.items ?? []).length === 0 ? (
        <EmptyState
          icon={<EventBusyOutlined />}
          title={t('frontDesk.rules.noBlocks')}
          description={t(filtered ? 'uiCommon.emptyFiltered' : readOnly ? 'uiDesk.rules.noBlocksReadOnly' : 'uiDesk.rules.noBlocksHint')}
          action={filtered ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button>
            : !readOnly ? <Button variant="outlined" size="small" startIcon={<AddOutlined />} onClick={() => setAdding(true)}>{t('frontDesk.rules.addBlock')}</Button> : undefined}
          minHeight={160}
        />
      ) : (
        <DataTable columns={cols} rows={rangeBad ? [] : q.data?.items ?? undefined} getRowId={(b) => b.id} loading={!rangeBad && q.isPending} fetching={q.isFetching}
          error={q.isError} onRetry={() => void q.refetch()} emptyTitle={t('frontDesk.rules.noBlocks')} emptyDescription={rangeBad ? t('uiDesk.rangeInvalid') : undefined}
          footer={q.data && !rangeBad ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      )}
      {adding && <BlockDialog doctorId={doctorId} branchId={branchId} onClose={() => setAdding(false)} />}
      <ConfirmDialog open={Boolean(deleting)} title={t('frontDesk.rules.deleteTitle')} message={t('frontDesk.rules.deleteConfirm')} confirmLabel={t('frontDesk.common.delete')}
        destructive loading={del.isPending} onConfirm={() => deleting && del.mutate(deleting.id)} onClose={() => setDeleting(null)} />
    </DeskSection>
  );
}

function BlockDialog({ doctorId, branchId, onClose }: { doctorId: string; branchId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useDeskContext();
  const [kind, setKind] = useState<ScheduleBlockKind>('Vacation');
  const [allBranches, setAllBranches] = useState(false);
  const [start, setStart] = useState(() => toDateTimeInput());
  const [end, setEnd] = useState(() => toDateTimeInput(new Date(Date.now() + 86_400_000)));
  const [reason, setReason] = useState('');
  const s = fromDateTimeInput(start);
  const e = fromDateTimeInput(end);
  const span = s && e ? new Date(e).getTime() - new Date(s).getTime() : 0;
  const valid = s && e && span > 0 && span <= 366 * 86_400_000 && reason.trim() && (kind === 'Holiday' || doctorId);
  const create = useApiMutation({
    mutationFn: () => frontDeskApi.createBlock({
      kind, startUtc: s!, endUtc: e!, reason: reason.trim(),
      doctorUserId: kind === 'Vacation' ? doctorId : null, hospitalCenterId: allBranches ? null : branchId,
    }),
    invalidate: [['front-desk', 'blocks'], ['hospital-bookings']], errorCodes: FRONT_DESK_ERRORS,
    success: (r) => [
      t('frontDesk.rules.blockCreated', { withdrawn: r.withdrawnSlotIds.length }),
      r.affectedBookingIds.length ? t('frontDesk.rules.affected', { count: r.affectedBookingIds.length }) : '',
    ].filter(Boolean).join(' '),
    onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !create.isPending && onClose()} fullWidth maxWidth="sm">
      <DialogTitle>{t('frontDesk.rules.addBlock')}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField select label={t('frontDesk.rules.kind')} value={kind} onChange={(ev) => setKind(ev.target.value as ScheduleBlockKind)}
            helperText={ctx.isDoctor ? t('frontDesk.rules.doctorVacationOnly') : undefined}>
            <MenuItem value="Vacation" disabled={!doctorId}>{t('frontDesk.rules.Vacation')}</MenuItem>
            <MenuItem value="Holiday" disabled={ctx.isDoctor}>{t('frontDesk.rules.Holiday')}</MenuItem>
          </TextField>
          {kind === 'Vacation' && !doctorId && <Alert severity="info">{t('frontDesk.rules.pickDoctor')}</Alert>}
          <TextField select label={t('frontDesk.rules.scope')} value={allBranches ? 'all' : 'branch'} onChange={(ev) => setAllBranches(ev.target.value === 'all')}>
            <MenuItem value="branch">{t('frontDesk.rules.thisBranch')}</MenuItem>
            <MenuItem value="all">{t('frontDesk.rules.allBranches')}</MenuItem>
          </TextField>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField fullWidth type="datetime-local" label={t('frontDesk.common.from')} value={start} onChange={(ev) => setStart(ev.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
            <TextField fullWidth type="datetime-local" label={t('frontDesk.common.to')} value={end} onChange={(ev) => setEnd(ev.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
          </Stack>
          <TextField required multiline minRows={2} label={t('frontDesk.common.reason')} value={reason} onChange={(ev) => setReason(ev.target.value.slice(0, 1000))} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={create.isPending}>{t('frontDesk.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || create.isPending} onClick={() => create.mutate()}>{t('frontDesk.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
