import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Chip, Dialog, DialogActions, DialogContent, IconButton, MenuItem, Stack, TextField, Tooltip, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import CampaignOutlined from '@mui/icons-material/CampaignOutlined';
import ConfirmationNumberOutlined from '@mui/icons-material/ConfirmationNumberOutlined';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import QrCodeScannerOutlined from '@mui/icons-material/QrCodeScannerOutlined';
import MeetingRoomOutlined from '@mui/icons-material/MeetingRoomOutlined';
import GroupOutlined from '@mui/icons-material/GroupOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { FilterBar } from '@/shared/components/FilterBar';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { PrintableDocumentDialog } from '@/shared/components/PrintableDocumentView';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { ltrIsolateSx, numericSx, readoutSx, tokens } from '@/shared/theme/theme';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '@/features/hospital-bookings/api/directoryApi';
import type { BookingResponse } from '@/features/hospital-bookings/api/types';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { FRONT_DESK_ERRORS } from '@/shared/i18n/locales/modules/frontDesk';
import { frontDeskApi, frontDeskKeys, type QueueDisplayDepartment } from '../api/frontDeskApi';
import { printApi, printKeys } from '../api/printApi';
import { useDeskContext } from '../hooks/useDeskContext';
import { DeskSection, NoBranchState } from '../components/deskUi';

function todayRange() {
  const start = new Date();
  start.setHours(0, 0, 0, 0);
  const end = new Date(start.getTime() + 86_400_000 - 1);
  return { from: start.toISOString(), to: end.toISOString() };
}

/** The queue board of the session branch (polled), optionally for one department. */
function useQueueBoard(branchId: string, departmentId: string) {
  return useQuery({
    queryKey: frontDeskKeys.queue(branchId, departmentId),
    queryFn: () => frontDeskApi.queueDisplay(branchId, departmentId || undefined),
    refetchInterval: 10_000,
  });
}

/** Today's arrived patients at the branch: checked in, or confirmed with an arrival time. */
function useArrived(branchId: string) {
  const range = useMemo(todayRange, []);
  const checkedIn = useQuery({
    queryKey: ['hospital-bookings', 'arrived', branchId, 'CheckedIn', range.from],
    queryFn: () => bookingsApi.listBookings({ hospitalCenterId: branchId, status: 'CheckedIn', from: range.from, to: range.to, pageSize: 100 }),
    refetchInterval: 15_000,
  });
  const confirmed = useQuery({
    queryKey: ['hospital-bookings', 'arrived', branchId, 'Confirmed', range.from],
    queryFn: () => bookingsApi.listBookings({ hospitalCenterId: branchId, status: 'Confirmed', from: range.from, to: range.to, pageSize: 100 }),
    refetchInterval: 15_000,
  });
  const rows = useMemo(() => {
    if (!checkedIn.data || !confirmed.data) return undefined;
    const all = [...(checkedIn.data.items ?? []), ...(confirmed.data.items ?? []).filter((b) => b.arrivedAtUtc)];
    return all.sort((a, b) => (a.calledInAtUtc ? 1 : 0) - (b.calledInAtUtc ? 1 : 0) || a.queueNumber - b.queueNumber);
  }, [checkedIn.data, confirmed.data]);
  return {
    rows,
    isPending: checkedIn.isPending || confirmed.isPending,
    isError: checkedIn.isError || confirmed.isError,
    refetch: () => { void checkedIn.refetch(); void confirmed.refetch(); },
  };
}

/** The session branch's departments, from the hospital directory (shared cache with the bookings pages). */
function useBranchDepartments(branchId: string) {
  const hospitals = useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
    staleTime: 5 * 60_000,
  });
  const departments = useMemo(
    () => (hospitals.data?.items ?? []).find((h) => h.id === branchId)?.departments.filter((d) => d.isActive) ?? [],
    [hospitals.data, branchId],
  );
  return { departments, isPending: hospitals.isPending, isError: hospitals.isError };
}

/** Waiting room: queue board (polled), arrived patients with call-in, QR check-in at the desk. */
export function QueuePage() {
  const { t } = useTranslation();
  const ctx = useDeskContext();
  if (!ctx.branchId) {
    return (
      <Box>
        <PageHeader title={t('frontDesk.queue.title')} subtitle={t('frontDesk.queue.subtitle')} />
        <NoBranchState />
      </Box>
    );
  }
  return <QueueWorkspace branchId={ctx.branchId} isDesk={ctx.isDesk} />;
}

function QueueWorkspace({ branchId, isDesk }: { branchId: string; isDesk: boolean }) {
  const { t } = useTranslation();
  const f = useUrlFilters({ department: '' });
  const branchDepts = useBranchDepartments(branchId);
  const known = branchDepts.departments.some((d) => d.id === f.filters.department);
  // An unknown id from an old link is ignored once the directory has loaded.
  const departmentId = f.filters.department && (known || branchDepts.isPending || branchDepts.isError) ? f.filters.department : '';
  const board = useQueueBoard(branchId, departmentId);
  const arrived = useArrived(branchId);
  const rows = useMemo(
    () => (arrived.rows && departmentId ? arrived.rows.filter((b) => b.departmentId === departmentId) : arrived.rows),
    [arrived.rows, departmentId],
  );
  const depts = board.data?.departments ?? [];
  const waiting = board.data ? depts.reduce((s, d) => s + d.waitingCount, 0) : null;
  const serving = board.data ? depts.reduce((s, d) => s + d.nowServing.length, 0) : null;
  const calledIn = rows ? rows.filter((b) => b.calledInAtUtc).length : null;

  return (
    <Box>
      <PageHeader
        title={t('frontDesk.queue.title')}
        subtitle={t('frontDesk.queue.subtitle')}
        instrument={(
          <ReadoutStrip variant="inline" aria-label={t('frontDesk.queue.board')}>
            <Readout size="lg" label={t('frontDesk.queue.waiting')} value={waiting} />
            <Readout size="lg" label={t('frontDesk.queue.nowServing')} value={serving} />
            <Readout size="lg" label={t('frontDesk.queue.arrived')} value={rows ? rows.length : null} />
            <Readout size="lg" label={t('uiDesk.queue.calledIn')} value={calledIn} />
          </ReadoutStrip>
        )}
      />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={f.activeCount > 0}>
        <TextField select size="small" name="department" label={t('frontDesk.feedback.department')} value={known ? f.filters.department : ''}
          onChange={(e) => f.setFilter('department', e.target.value)} sx={{ minWidth: 240 }} disabled={branchDepts.isPending && !branchDepts.isError}
          error={branchDepts.isError} helperText={branchDepts.isError ? t('uiDesk.queue.departmentsFailed') : undefined}>
          <MenuItem value="">{t('uiDesk.queue.allDepartments')}</MenuItem>
          {branchDepts.departments.map((d) => (
            <MenuItem key={d.id} value={d.id}>
              {d.name}
              {d.roomNumber && <Box component="span" sx={{ color: 'text.secondary', marginInlineStart: 1, fontSize: 12.5 }}>{t('frontDesk.queue.room', { room: d.roomNumber })}</Box>}
            </MenuItem>
          ))}
        </TextField>
      </FilterBar>
      {isDesk && <QrCheckIn />}
      <QueueBoard board={board} filtered={Boolean(departmentId)} onClear={f.clear} />
      <ArrivedList rows={rows} loading={arrived.isPending} error={arrived.isError} onRetry={arrived.refetch} filtered={Boolean(departmentId)} />
    </Box>
  );
}

function QrCheckIn() {
  const { t } = useTranslation();
  const [token, setToken] = useState('');
  const checkIn = useApiMutation({
    mutationFn: (v: string) => frontDeskApi.qrCheckIn(v),
    invalidate: [frontDeskKeys.all, ['hospital-bookings']], errorCodes: FRONT_DESK_ERRORS,
    success: (b) => t('frontDesk.queue.qrDone', { name: b.patientName ?? b.bookingNumber, n: b.queueNumber }),
    onSuccess: () => setToken(''),
  });
  return (
    <DeskSection id="queue-qr" title={t('frontDesk.queue.qr')}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ alignItems: { sm: 'flex-start' }, maxWidth: 760 }}>
        <TextField fullWidth size="small" name="qrToken" label={t('uiDesk.queue.qrCode')} helperText={t('frontDesk.queue.qrHint')} value={token}
          onChange={(e) => setToken(e.target.value.slice(0, 1024))}
          onKeyDown={(e) => { if (e.key === 'Enter' && token.trim() && !checkIn.isPending) checkIn.mutate(token.trim()); }}
          slotProps={{
            htmlInput: { dir: 'ltr', autoComplete: 'off', spellCheck: false },
            input: { startAdornment: <QrCodeScannerOutlined aria-hidden sx={{ color: 'text.secondary', fontSize: 20, marginInlineEnd: 1 }} /> },
          }} />
        <Button variant="contained" sx={{ flexShrink: 0, minHeight: 40 }} disabled={!token.trim() || checkIn.isPending} onClick={() => checkIn.mutate(token.trim())}>
          {t('uiDesk.queue.checkIn')}
        </Button>
      </Stack>
    </DeskSection>
  );
}

function QueueBoard({ board, filtered, onClear }: { board: ReturnType<typeof useQueueBoard>; filtered: boolean; onClear: () => void }) {
  const { t } = useTranslation();
  return (
    <DeskSection id="queue-board" title={t('frontDesk.queue.board')} note={t('frontDesk.queue.autoRefresh')}>
      {board.isPending ? <LoadingState /> : board.isError ? (
        <ErrorState onRetry={() => void board.refetch()} minHeight={120} />
      ) : board.data.departments.length === 0 ? (
        <EmptyState
          icon={<MeetingRoomOutlined />}
          title={t('frontDesk.queue.noDepartments')}
          description={t(filtered ? 'uiCommon.emptyFiltered' : 'uiDesk.queue.boardEmptyHint')}
          action={filtered ? <Button variant="outlined" size="small" onClick={onClear}>{t('uiCommon.clearFilters')}</Button> : undefined}
          minHeight={140}
        />
      ) : (
        <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0,1fr))', lg: 'repeat(3, minmax(0,1fr))' }, gap: 2 }}>
          {board.data.departments.map((d) => <DepartmentUnit key={d.departmentId} d={d} />)}
        </Box>
      )}
    </DeskSection>
  );
}

/** One department of the board: a framed unit (radius 6, frame border), now-serving numbers as readouts, waiting numbers as tags. */
function DepartmentUnit({ d }: { d: QueueDisplayDepartment }) {
  const { t } = useTranslation();
  const headingId = `queue-dept-${d.departmentId}`;
  return (
    <Box component="article" aria-labelledby={headingId} sx={{ border: 1, borderColor: 'surface.frame', borderRadius: tokens.radius, minWidth: 0, bgcolor: 'background.paper' }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, px: 2, py: 1.25, borderBottom: 1, borderColor: 'surface.line2' }}>
        <Box sx={{ minWidth: 0, flex: 1 }}>
          <Typography id={headingId} component="h3" sx={{ fontSize: 14, fontWeight: 600, overflowWrap: 'anywhere' }}>{d.departmentName}</Typography>
          {d.roomNumber && <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('frontDesk.queue.room', { room: d.roomNumber })}</Typography>}
        </Box>
        <Box sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.5, flexShrink: 0, fontSize: 12.5, color: 'text.secondary' }}>
          <GroupOutlined aria-hidden sx={{ fontSize: 17 }} />
          <Box component="span" sx={numericSx}>{t('frontDesk.queue.waitingCount', { count: d.waitingCount })}</Box>
        </Box>
      </Box>
      <Box sx={{ px: 2, py: 1.5 }}>
        <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{t('frontDesk.queue.nowServing')}</Typography>
        {d.nowServing.length === 0 ? (
          <Typography sx={{ fontSize: 13.5, color: 'text.secondary', py: 0.5 }}>{t('uiDesk.queue.nobodyServing')}</Typography>
        ) : (
          <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, display: 'flex', flexDirection: 'column', gap: 0.5, mb: 0.5 }}>
            {d.nowServing.map((n, i) => (
              <Box component="li" key={`${n.queueNumber}-${i}`} sx={{ display: 'flex', alignItems: 'baseline', gap: 1.25, minWidth: 0 }}>
                <Box component="span" sx={{ ...readoutSx, ...ltrIsolateSx, fontSize: i === 0 ? tokens.readoutSize.md : tokens.readoutSize.sm, color: i === 0 ? 'primary.main' : 'text.primary' }}>
                  {n.queueNumber}
                </Box>
                <Typography component="span" sx={{ fontSize: 13.5, minWidth: 0, overflowWrap: 'anywhere' }}>{n.doctorName}</Typography>
              </Box>
            ))}
          </Box>
        )}
        <Typography sx={{ fontSize: 12, color: 'text.secondary', mt: 1 }}>{t('frontDesk.queue.waiting')}</Typography>
        {d.waiting.length === 0 ? (
          <Typography sx={{ fontSize: 13.5, color: 'text.secondary', pt: 0.5 }}>{t('uiDesk.queue.nobodyWaiting')}</Typography>
        ) : (
          <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0, pt: 0.5, display: 'flex', flexWrap: 'wrap', gap: 0.75 }}>
            {d.waiting.map((n) => (
              <Box component="li" key={n.queueNumber}
                sx={{ ...numericSx, minWidth: 34, height: 24, px: 0.75, display: 'inline-grid', placeItems: 'center', fontSize: 13, fontWeight: 500, borderRadius: tokens.radiusSm, border: 1, borderColor: 'divider', bgcolor: 'surface.sunk' }}>
                {n.queueNumber}
              </Box>
            ))}
          </Box>
        )}
      </Box>
    </Box>
  );
}

function ArrivedList({ rows, loading, error, onRetry, filtered }: { rows: BookingResponse[] | undefined; loading: boolean; error: boolean; onRetry: () => void; filtered: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useDeskContext();
  const [nurseFor, setNurseFor] = useState<BookingResponse | null>(null);
  const [printing, setPrinting] = useState<{ b: BookingResponse; kind: 'ticket' | 'receipt' } | null>(null);

  const call = useApiMutation({
    mutationFn: (b: BookingResponse) => frontDeskApi.callIn(b.id),
    invalidate: [frontDeskKeys.all, ['hospital-bookings']], errorCodes: FRONT_DESK_ERRORS,
    success: (b) => t('frontDesk.queue.calledIn', { n: b.queueNumber }),
  });
  const doc = useApiMutation({
    mutationFn: async (v: { b: BookingResponse; kind: 'ticket' | 'receipt' }) =>
      ({ blob: await (v.kind === 'ticket' ? frontDeskApi.queueTicketPdf(v.b.id) : frontDeskApi.receiptPdf(v.b.id)), v }),
    errorCodes: FRONT_DESK_ERRORS,
    onSuccess: ({ blob, v }) => saveBlob(blob, v.kind === 'ticket' ? `queue-ticket-${v.b.bookingNumber}.pdf` : `receipt-${v.b.receiptNumber ?? v.b.bookingNumber}.pdf`),
  });

  const canCall = (b: BookingResponse) => !ctx.isDoctor || b.doctorUserId === ctx.userId;
  // Receipts: TenantAdmin/Reception (HospitalReceiptRead minus Patient), and only once money was received —
  // the backend answers RECEIPT_NOT_AVAILABLE while the payment is Pending or has no paid time.
  const hasReceipt = (b: BookingResponse) => ctx.isDesk && b.paymentStatus !== 'Pending' && Boolean(b.paidAtUtc);
  const canEditTeam = (b: BookingResponse) => ctx.isDesk || (ctx.isDoctor && b.doctorUserId === ctx.userId);
  const cols: Column<BookingResponse>[] = [
    { id: 'q', header: t('uiDesk.queue.number'), numeric: true, width: 64, render: (b) => <Box component="span" sx={{ ...readoutSx, fontSize: 20 }}>{b.queueNumber}</Box> },
    {
      id: 'patient', header: t('patients.fields.fullName'),
      render: (b) => (
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{b.patientName ?? '—'}</Typography>
          <Typography component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontSize: 12, color: 'text.secondary' }}>{b.bookingNumber}</Typography>
        </Box>
      ),
    },
    {
      id: 'doctor', header: t('frontDesk.common.doctor'),
      render: (b) => (
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2">{b.doctorName}</Typography>
          <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>{b.departmentName}</Typography>
        </Box>
      ),
    },
    { id: 'called', header: t('frontDesk.queue.calledAt'), nowrap: true, render: (b) => <Box component="span" sx={numericSx}>{b.calledInAtUtc ? formatDateTime(b.calledInAtUtc, language) : '—'}</Box> },
    {
      id: 'team', header: t('frontDesk.queue.nurses'),
      render: (b) => (
        <Stack direction="row" spacing={0.5} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
          {(b.careTeam ?? []).map((n) => <Chip key={n.assignmentId} size="small" label={n.nurseName ?? '—'} />)}
          {canEditTeam(b) && (
            <Tooltip title={t('frontDesk.queue.assignNurse')}>
              <IconButton size="small" aria-label={t('uiDesk.queue.editCareTeam', { name: b.patientName ?? b.bookingNumber })} onClick={() => setNurseFor(b)}>
                <AddOutlined fontSize="small" />
              </IconButton>
            </Tooltip>
          )}
        </Stack>
      ),
    },
    {
      id: 'act', header: t('uiDesk.actions'), align: 'end',
      render: (b) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end', alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5 }}>
          {canCall(b) && (
            <Button size="small" variant={b.calledInAtUtc ? 'outlined' : 'contained'} startIcon={<CampaignOutlined />} disabled={call.isPending} onClick={() => call.mutate(b)}>
              {b.calledInAtUtc ? t('frontDesk.queue.recall') : t('frontDesk.queue.callIn')}
            </Button>
          )}
          <Button size="small" startIcon={<ConfirmationNumberOutlined />} disabled={doc.isPending} onClick={() => doc.mutate({ b, kind: 'ticket' })}>{t('frontDesk.queue.ticket')}</Button>
          <Tooltip title={t('thermalPrint.printTicket')}>
            <IconButton size="small" aria-label={t('thermalPrint.printTicket')} onClick={() => setPrinting({ b, kind: 'ticket' })}><LocalPrintshopOutlined fontSize="small" /></IconButton>
          </Tooltip>
          {hasReceipt(b) && (
            <>
              <Button size="small" startIcon={<ReceiptLongOutlined />} disabled={doc.isPending} onClick={() => doc.mutate({ b, kind: 'receipt' })}>{t('frontDesk.queue.receipt')}</Button>
              <Tooltip title={t('thermalPrint.printReceipt')}>
                <IconButton size="small" aria-label={t('thermalPrint.printReceipt')} onClick={() => setPrinting({ b, kind: 'receipt' })}><LocalPrintshopOutlined fontSize="small" /></IconButton>
              </Tooltip>
            </>
          )}
        </Stack>
      ),
    },
  ];
  return (
    <DeskSection id="queue-arrived" title={t('frontDesk.queue.arrived')}>
      <DataTable columns={cols} rows={rows} getRowId={(b) => b.id} loading={loading} error={error} onRetry={onRetry}
        emptyTitle={t('frontDesk.queue.noArrived')} emptyDescription={t(filtered ? 'uiCommon.emptyFiltered' : 'uiDesk.queue.arrivedEmptyHint')} />
      {nurseFor && <CareTeamDialog booking={nurseFor} onClose={() => setNurseFor(null)} />}
      {printing && (
        <PrintableDocumentDialog open onClose={() => setPrinting(null)} errorCodes={FRONT_DESK_ERRORS}
          queryKey={printing.kind === 'ticket' ? printKeys.queueTicket(printing.b.id) : printKeys.bookingReceipt(printing.b.id)}
          load={(columns) => (printing.kind === 'ticket' ? printApi.queueTicket(printing.b.id, columns) : printApi.bookingReceipt(printing.b.id, columns))} />
      )}
    </DeskSection>
  );
}

function CareTeamDialog({ booking, onClose }: { booking: BookingResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useDeskContext();
  const [team, setTeam] = useState(booking.careTeam ?? []);
  const [nurseId, setNurseId] = useState('');
  // Only TenantAdmin can list staff (`/tenant/staff`); other roles can remove but not pick new nurses.
  const nurses = useQuery({
    queryKey: ['front-desk', 'nurses'],
    queryFn: () => tenantStaffApi.listTenantStaff({ role: 'Nurse', isActive: true, pageSize: 100 }),
    enabled: ctx.isAdmin,
    staleTime: 5 * 60_000,
  });
  const assign = useApiMutation({
    mutationFn: () => frontDeskApi.assignNurse(booking.id, nurseId),
    invalidate: [['hospital-bookings']], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.queue.nurseAssigned',
    onSuccess: (b) => { setTeam(b.careTeam ?? []); setNurseId(''); },
  });
  const remove = useApiMutation({
    mutationFn: (assignmentId: string) => frontDeskApi.unassignNurse(booking.id, assignmentId),
    invalidate: [['hospital-bookings']], errorCodes: FRONT_DESK_ERRORS, success: 'frontDesk.queue.nurseRemoved',
    onSuccess: (b) => setTeam(b.careTeam ?? []),
  });
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('frontDesk.queue.nurses')} onClose={onClose} />
      <DialogContent>
        <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mb: 1.5 }}>{booking.patientName ?? booking.bookingNumber}</Typography>
        <Stack spacing={1}>
          {team.length === 0 && <Typography sx={{ fontSize: 13.5, color: 'text.secondary' }}>{t('uiDesk.queue.noNurses')}</Typography>}
          <Stack direction="row" spacing={0.75} useFlexGap sx={{ flexWrap: 'wrap' }}>
            {team.map((n) => (
              <Chip key={n.assignmentId} label={n.nurseName ?? '—'} onDelete={remove.isPending ? undefined : () => remove.mutate(n.assignmentId)} />
            ))}
          </Stack>
          {ctx.isAdmin ? (
            <Stack direction="row" spacing={1} sx={{ pt: 1, alignItems: 'flex-start' }}>
              <TextField select fullWidth size="small" name="nurse" label={t('frontDesk.queue.nurse')} value={nurseId} onChange={(e) => setNurseId(e.target.value)}
                error={nurses.isError} helperText={nurses.isError ? t('uiDesk.queue.nursesFailed') : undefined}>
                {(nurses.data?.items ?? []).filter((n) => !team.some((m) => m.nurseUserId === n.id)).map((n) => <MenuItem key={n.id} value={n.id}>{n.fullName}</MenuItem>)}
              </TextField>
              <Button variant="contained" sx={{ flexShrink: 0, minHeight: 40 }} disabled={!nurseId || assign.isPending} onClick={() => assign.mutate()}>{t('frontDesk.queue.assignNurse')}</Button>
            </Stack>
          ) : (
            <Alert severity="info" variant="outlined">{t('frontDesk.queue.noNurseDirectory')}</Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions><Button variant="outlined" onClick={onClose}>{t('uiDesk.close')}</Button></DialogActions>
    </Dialog>
  );
}
