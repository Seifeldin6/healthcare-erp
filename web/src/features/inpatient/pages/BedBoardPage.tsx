import { useMemo, useState, type ReactNode } from 'react';
import {
  Box, Button, ButtonBase, Link, ListItemIcon, ListItemText, Menu, MenuItem, Stack, Tooltip, Typography,
} from '@mui/material';
import BedOutlined from '@mui/icons-material/BedOutlined';
import CleaningServicesOutlined from '@mui/icons-material/CleaningServicesOutlined';
import BuildOutlined from '@mui/icons-material/BuildOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import LoginOutlined from '@mui/icons-material/LoginOutlined';
import LogoutOutlined from '@mui/icons-material/LogoutOutlined';
import OpenInNewOutlined from '@mui/icons-material/OpenInNewOutlined';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import AssignmentTurnedInOutlined from '@mui/icons-material/AssignmentTurnedInOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { PageHeader } from '@/shared/components/PageHeader';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { Readout } from '@/shared/components/Readout';
import { FilterChip } from '@/shared/components/FilterChip';
import { StatusIndicator } from '@/shared/components/StatusBadge';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { inlineNumSx, ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import { formatDate } from '@/shared/utils/format';
import { BED_STATUSES, inpatientApi, inpatientKeys, type BedBoardBed, type BedBoardWard, type BedStatus } from '../api/inpatientApi';
import { AdmitDialog } from '../components/AdmitDialog';
import {
  BED_STATE, INPATIENT_ERRORS, NoBranchNotice, ReadOnlyNotice, formatTime, offServiceHatch, toDateInput,
} from '../components/inpatientUi';
import { useInpatientContext } from '../hooks/useInpatientContext';

type Lang = 'ar' | 'en';
const byCode = (a: string, b: string) => a.localeCompare(b, undefined, { numeric: true, sensitivity: 'base' });

interface RoomGroup { roomId: string; roomCode: string; roomTypeCode: string; beds: BedBoardBed[] }

/** Beds of a ward grouped into their real rooms, rooms and beds in natural code order. */
function roomsOf(ward: BedBoardWard): RoomGroup[] {
  const map = new Map<string, RoomGroup>();
  for (const b of ward.beds) {
    const g = map.get(b.roomId) ?? { roomId: b.roomId, roomCode: b.roomCode, roomTypeCode: b.roomTypeCode, beds: [] };
    g.beds.push(b);
    map.set(b.roomId, g);
  }
  const rooms = [...map.values()].sort((x, y) => byCode(x.roomCode, y.roomCode));
  for (const r of rooms) r.beds.sort((x, y) => byCode(x.label, y.label));
  return rooms;
}

/** The ward's most common room type: only rooms that differ from it show their type. */
function defaultRoomType(rooms: RoomGroup[]): string | null {
  const counts = new Map<string, number>();
  for (const r of rooms) counts.set(r.roomTypeCode, (counts.get(r.roomTypeCode) ?? 0) + r.beds.length);
  let best: string | null = null;
  let max = -1;
  for (const [code, n] of counts) if (n > max) { best = code; max = n; }
  return best;
}

/**
 * GET /inpatient/bed-board?branchId= — the live board of the session branch,
 * refreshed every 30 s. Bed actions follow the backend state machine:
 * Cleaning → mark clean; Available/Cleaning → out of service (reason);
 * OutOfService → back in service (TenantAdmin, Reception, Nurse only).
 *
 * The faceplate carries the bed scale (one segment per bed, in ward and
 * room order); its legend chips filter the board (`?status=` in the URL).
 */
export function BedBoardPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const language = useUiStore((s) => s.language) as Lang;
  const ctx = useInpatientContext();
  const { filters, setFilter, clear } = useUrlFilters({ status: '' });
  const statusFilter = (BED_STATUSES as readonly string[]).includes(filters.status) ? (filters.status as BedStatus) : null;
  const [menu, setMenu] = useState<{ el: HTMLElement; bed: BedBoardBed } | null>(null);
  const [outOfService, setOutOfService] = useState<BedBoardBed | null>(null);
  const [admitBed, setAdmitBed] = useState<string | null>(null);

  const board = useQuery({
    queryKey: inpatientKeys.bedBoard(ctx.branchId),
    queryFn: () => inpatientApi.bedBoard(ctx.branchId as string),
    enabled: Boolean(ctx.branchId),
    refetchInterval: 30_000,
  });

  const invalidate = [inpatientKeys.all];
  const clean = useApiMutation({
    mutationFn: (b: BedBoardBed) => inpatientApi.markBedClean(b.bedId),
    invalidate, errorCodes: INPATIENT_ERRORS, success: (_, b) => t('inpatient.board.cleaned', { bed: b.label }),
  });
  const oos = useApiMutation({
    mutationFn: (v: { bed: BedBoardBed; reason: string }) => inpatientApi.bedOutOfService(v.bed.bedId, v.reason),
    invalidate, errorCodes: INPATIENT_ERRORS, success: (_, v) => t('inpatient.board.outOfServiceDone', { bed: v.bed.label }),
    onSuccess: () => setOutOfService(null),
  });
  const back = useApiMutation({
    mutationFn: (b: BedBoardBed) => inpatientApi.bedBackInService(b.bedId),
    invalidate, errorCodes: INPATIENT_ERRORS, success: (_, b) => t('inpatient.board.backDone', { bed: b.label }),
  });

  const wards = useMemo(() => (board.data?.wards ?? []).map((w) => {
    const rooms = roomsOf(w);
    return { ward: w, rooms, defaultType: defaultRoomType(rooms) };
  }), [board.data]);

  if (!ctx.branchId) return (<><PageHeader title={t('inpatient.board.title')} /><NoBranchNotice /></>);
  if (board.isPending) return (<><PageHeader title={t('inpatient.board.title')} /><LoadingState /></>);
  if (board.isError) return (<><PageHeader title={t('inpatient.board.title')} /><ErrorState onRetry={() => void board.refetch()} /></>);

  const data = board.data;
  const counts = Object.fromEntries(BED_STATUSES.map((s) => [s, 0])) as Record<BedStatus, number>;
  let total = 0;
  let dischargeOrdered = 0;
  let discharges = 0;
  for (const { ward } of wards) {
    discharges += ward.expectedDischargesToday;
    for (const b of ward.beds) {
      counts[b.status] += 1;
      total += 1;
      if (b.dischargeOrdered) dischargeOrdered += 1;
    }
  }
  const usable = total - counts.OutOfService;
  const occupancy = usable > 0 ? Math.round((counts.Occupied / usable) * 1000) / 10 : 0;
  const busy = clean.isPending || back.isPending || oos.isPending;
  const canWrite = !ctx.readOnly;
  const m = menu?.bed;
  const today = (data.today || '').slice(0, 10) || toDateInput();

  const visibleWards = wards
    .map((w) => ({ ...w, rooms: statusFilter ? w.rooms.map((r) => ({ ...r, beds: r.beds.filter((b) => b.status === statusFilter) })).filter((r) => r.beds.length > 0) : w.rooms }))
    .filter((w) => !statusFilter || w.rooms.length > 0);

  const instrument = (
    <Box>
      <Box
        sx={{
          display: 'flex',
          flexWrap: 'wrap',
          alignItems: 'stretch',
          rowGap: '14px',
          '@media (max-width: 1100px)': { '& > [data-part="scale"]': { order: 3, flexBasis: '100%', paddingInline: 0, borderInlineStart: 0 } },
        }}
      >
        <Box sx={{ flex: '0 0 auto', paddingInlineEnd: '24px', display: 'flex', flexDirection: 'column', justifyContent: 'flex-end' }}>
          <Readout
            label={t('inpatient.board.occupancy')}
            value={usable > 0 ? occupancy.toFixed(1) : null}
            unit="%"
            size="xl"
            caption={t('inpatient.board.wardStats', { occupied: counts.Occupied, total: usable })}
            testId="board-occupancy"
          />
        </Box>
        {total > 0 && (
          <Box data-part="scale" sx={{ flex: '1 1 360px', minWidth: 0, paddingInline: '24px', borderInlineStart: '1px solid', borderColor: 'surface.faceplateLine', display: 'flex', alignItems: 'flex-end' }}>
            <BedScale wards={wards} filter={statusFilter} language={language} />
          </Box>
        )}
        <Box sx={{ flex: '0 0 auto', display: 'flex', borderInlineStart: '1px solid', borderColor: 'surface.faceplateLine', '@media (max-width: 640px)': { borderInlineStart: 0, width: '100%' } }}>
          <Box sx={{ paddingInlineStart: '22px', minWidth: 132, display: 'flex', flexDirection: 'column', justifyContent: 'flex-end', '@media (max-width: 640px)': { paddingInlineStart: 0 } }}>
            <Readout
              label={t('inpatient.board.pendingRequests')}
              value={data.pendingAdmissionRequests}
              size="md"
              action={
                <Link component={RouterLink} to="/app/inpatient/requests" underline="hover" sx={{ fontWeight: 600, fontSize: 12.5 }}>
                  {t('uiInpatient.board.openRequests')}
                </Link>
              }
            />
          </Box>
          <Box sx={{ paddingInlineStart: '22px', marginInlineStart: '22px', borderInlineStart: '1px solid', borderColor: 'surface.faceplateLine', minWidth: 132, display: 'flex', flexDirection: 'column', justifyContent: 'flex-end' }}>
            <Readout
              label={t('inpatient.board.dischargesToday')}
              value={discharges}
              size="md"
              caption={t('uiInpatient.board.dischargeOrderedCount', { count: dischargeOrdered })}
            />
          </Box>
        </Box>
      </Box>

      {total > 0 && (
        <Box
          role="group"
          aria-label={t('uiInpatient.board.filterBeds')}
          sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: '6px', py: '12px' }}
        >
          <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary', marginInlineEnd: '4px' }}>
            {t('uiInpatient.board.show')}
          </Typography>
          <FilterChip label={t('uiInpatient.board.all')} count={total} selected={!statusFilter} onClick={() => clear()} />
          {BED_STATUSES.filter((s) => counts[s] > 0 || s === statusFilter).map((s) => (
            <FilterChip
              key={s}
              label={t(`inpatient.bedStatus.${s}`)}
              indicator={BED_STATE[s].shape}
              tone={BED_STATE[s].tone}
              count={counts[s]}
              selected={statusFilter === s}
              onClick={() => setFilter('status', statusFilter === s ? '' : s)}
              testId={`bed-filter-${s}`}
            />
          ))}
        </Box>
      )}
    </Box>
  );

  return (
    <Box>
      <PageHeader
        title={t('inpatient.board.title')}
        subtitle={t('inpatient.board.subtitle', { branch: ctx.branchName ?? '' })}
        actions={
          <Stack direction="row" sx={{ alignItems: 'center', gap: 1.5, flexWrap: 'wrap' }}>
            <Box sx={{ display: 'inline-flex', alignItems: 'center', gap: 1, fontSize: 13, color: 'text.secondary' }} aria-live="polite">
              <StatusIndicator tone={board.isRefetchError ? 'error' : 'success'} size={8} />
              {board.isRefetchError
                ? t('uiInpatient.board.refreshFailed')
                : t('uiInpatient.board.updatedAt', { time: formatTime(new Date(board.dataUpdatedAt).toISOString(), language) })}
            </Box>
            <Button variant="outlined" startIcon={<RefreshOutlined />} onClick={() => void board.refetch()} disabled={board.isFetching}>
              {t('inpatient.common.refresh')}
            </Button>
          </Stack>
        }
        instrument={instrument}
      />
      <ReadOnlyNotice show={ctx.readOnly} />

      {data.wards.length === 0 ? (
        <EmptyState
          icon={<BedOutlined />}
          title={t('inpatient.board.empty')}
          description={ctx.isAdmin ? t('inpatient.board.emptyAdmin') : t('uiInpatient.board.emptyStaff')}
          action={ctx.isAdmin ? <Button component={RouterLink} to="/app/inpatient/setup" variant="contained">{t('inpatient.board.setupLink')}</Button> : undefined}
        />
      ) : visibleWards.length === 0 ? (
        <EmptyState
          icon={<BedOutlined />}
          title={t('uiInpatient.board.noMatch', { status: statusFilter ? t(`inpatient.bedStatus.${statusFilter}`) : '' })}
          description={t('uiInpatient.board.noMatchHint')}
          action={<Button variant="outlined" onClick={() => clear()}>{t('uiCommon.clearFilters')}</Button>}
        />
      ) : (
        <Box>
          {visibleWards.map((w) => (
            <WardSection
              key={w.ward.wardId}
              ward={w.ward}
              rooms={w.rooms}
              defaultType={w.defaultType}
              today={today}
              language={language}
              onBed={(el, bed) => setMenu({ el, bed })}
            />
          ))}
        </Box>
      )}

      <Menu anchorEl={menu?.el} open={Boolean(menu)} onClose={() => setMenu(null)}>
        {m?.admissionId && (
          <MenuItem onClick={() => { navigate(`/app/inpatient/admissions/${m.admissionId}`); setMenu(null); }}>
            <ListItemIcon><OpenInNewOutlined fontSize="small" /></ListItemIcon>{t('inpatient.board.actions.open')}
          </MenuItem>
        )}
        {m?.status === 'Available' && canWrite && (
          <MenuItem onClick={() => { setAdmitBed(m.bedId); setMenu(null); }}>
            <ListItemIcon><LoginOutlined fontSize="small" /></ListItemIcon>{t('inpatient.board.actions.admit')}
          </MenuItem>
        )}
        {m?.status === 'Cleaning' && ctx.canBedStatus && canWrite && (
          <MenuItem disabled={busy} onClick={() => { clean.mutate(m); setMenu(null); }}>
            <ListItemIcon><CleaningServicesOutlined fontSize="small" /></ListItemIcon>{t('inpatient.board.actions.clean')}
          </MenuItem>
        )}
        {(m?.status === 'Available' || m?.status === 'Cleaning') && ctx.canBedStatus && canWrite && (
          <MenuItem onClick={() => { setOutOfService(m); setMenu(null); }}>
            <ListItemIcon><BuildOutlined fontSize="small" /></ListItemIcon>{t('inpatient.board.actions.outOfService')}
          </MenuItem>
        )}
        {m?.status === 'OutOfService' && ctx.canBedStatus && canWrite && (
          <MenuItem disabled={busy} onClick={() => { back.mutate(m); setMenu(null); }}>
            <ListItemIcon><CheckCircleOutlined fontSize="small" /></ListItemIcon>{t('inpatient.board.actions.backInService')}
          </MenuItem>
        )}
        {m && !m.admissionId && !(canWrite && (m.status === 'Available' || ctx.canBedStatus)) && (
          <MenuItem disabled>
            <ListItemText primary={t(`inpatient.bedStatus.${m.status}`)} secondary={t('inpatient.board.since', { time: sinceText(m.statusSinceUtc, today, language) })} />
          </MenuItem>
        )}
      </Menu>

      <ReasonDialog
        open={Boolean(outOfService)}
        title={t('inpatient.board.outOfServiceTitle', { bed: outOfService?.label ?? '' })}
        hint={t('inpatient.board.reasonHint')}
        loading={oos.isPending}
        onClose={() => setOutOfService(null)}
        onConfirm={(reason) => outOfService && oos.mutate({ bed: outOfService, reason })}
      />
      {admitBed && <AdmitDialog open bedId={admitBed} onClose={() => setAdmitBed(null)} />}
    </Box>
  );
}

/** "Since 09:40" for today, "Since 11 Dec" before. */
function sinceText(iso: string, today: string, language: Lang): string {
  return toDateInput(new Date(iso)) === today ? formatTime(iso, language) : formatDate(iso, language);
}

/* ------------------------------------------------------------------ */
/* Bed scale (faceplate instrument)                                    */
/* ------------------------------------------------------------------ */

function BedScale({ wards, filter, language }: { wards: { ward: BedBoardWard; rooms: RoomGroup[] }[]; filter: BedStatus | null; language: Lang }) {
  const { t } = useTranslation();
  const summary = BED_STATUSES.map((s) => {
    const n = wards.reduce((acc, w) => acc + w.ward.beds.filter((b) => b.status === s).length, 0);
    return n > 0 ? `${t(`inpatient.bedStatus.${s}`)} ${n}` : null;
  }).filter(Boolean).join(language === 'ar' ? '، ' : ', ');
  return (
    <Box role="img" aria-label={`${t('uiInpatient.board.scaleAria')}: ${summary}`} sx={{ display: 'flex', gap: '14px', width: '100%', minWidth: 0, alignItems: 'flex-end' }}>
      {wards.map(({ ward, rooms }) => {
        const beds = rooms.flatMap((r) => r.beds);
        if (beds.length === 0) return null;
        const usable = beds.length - beds.filter((b) => b.status === 'OutOfService').length;
        const occupied = beds.filter((b) => b.status === 'Occupied').length;
        return (
          <Box key={ward.wardId} sx={{ flex: `${beds.length} 1 0`, minWidth: 0, display: 'flex', flexDirection: 'column', gap: '7px' }}>
            <Box aria-hidden sx={{ display: 'flex', gap: beds.length > 40 ? '1px' : '3px', height: 26 }}>
              {beds.map((b) => <ScaleSegment key={b.bedId} status={b.status} dim={Boolean(filter) && b.status !== filter} />)}
            </Box>
            <Box
              aria-hidden
              sx={{
                display: 'flex', alignItems: 'baseline', gap: 1, fontSize: 12.5, color: 'text.secondary', whiteSpace: 'nowrap',
                borderTop: '1px solid', borderColor: 'surface.faceplateLine', pt: '4px', minWidth: 0,
              }}
            >
              <Box component="span" title={ward.name} sx={{ fontWeight: 600, color: 'text.primary', overflow: 'hidden', textOverflow: 'ellipsis', minWidth: 0 }}>
                {ward.name}
              </Box>
              <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, marginInlineStart: 'auto', fontWeight: 500, color: 'text.primary', flexShrink: 0 }}>
                {occupied}/{usable}
              </Box>
            </Box>
          </Box>
        );
      })}
    </Box>
  );
}

function ScaleSegment({ status, dim }: { status: BedStatus; dim: boolean }) {
  return (
    <Box
      component="span"
      sx={(theme) => ({
        flex: 1,
        minWidth: 0,
        display: 'block',
        borderRadius: tokens.radiusXs,
        opacity: dim ? 0.22 : 1,
        transition: 'opacity .12s',
        '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
        ...(status === 'Occupied' && { bgcolor: 'status.occupied' }),
        ...(status === 'Available' && { bgcolor: 'status.ok' }),
        ...(status === 'Cleaning' && { bgcolor: 'status.warnDot' }),
        ...(status === 'Reserved' && { bgcolor: 'background.paper', boxShadow: `inset 0 0 0 2px ${theme.palette.primary.main}` }),
        ...(status === 'OutOfService' && {
          background: `repeating-linear-gradient(135deg, ${theme.palette.status?.off ?? theme.palette.text.disabled} 0 2px, ${theme.palette.status?.offFill ?? theme.palette.divider} 2px 5px)`,
        }),
      })}
    />
  );
}

/* ------------------------------------------------------------------ */
/* Ward → rooms → beds (work surface)                                  */
/* ------------------------------------------------------------------ */

function Tag({ children, strong, ltr }: { children: ReactNode; strong?: boolean; ltr?: boolean }) {
  return (
    <Box
      component="span"
      sx={{
        display: 'inline-flex', alignItems: 'center', height: 22, px: '7px', borderRadius: tokens.radiusSm,
        border: '1px solid', borderColor: strong ? 'surface.frame' : 'divider',
        fontSize: 12, fontWeight: strong ? 600 : 400, color: strong ? 'text.primary' : 'text.secondary', whiteSpace: 'nowrap',
        ...(ltr && { ...numericSx, direction: 'ltr', unicodeBidi: 'isolate' }),
      }}
    >
      {children}
    </Box>
  );
}

function WardSection({ ward, rooms, defaultType, today, language, onBed }: {
  ward: BedBoardWard; rooms: RoomGroup[]; defaultType: string | null; today: string; language: Lang;
  onBed: (el: HTMLElement, bed: BedBoardBed) => void;
}) {
  const { t } = useTranslation();
  const occupied = ward.bedsByStatus.Occupied ?? 0;
  const usable = ward.beds.length - (ward.bedsByStatus.OutOfService ?? 0);
  const headingId = `ward-${ward.wardId}`;
  return (
    <Box
      component="section"
      aria-labelledby={headingId}
      sx={{ pt: '10px', pb: '14px', '& + &': { borderTop: '1px solid', borderColor: 'divider' } }}
    >
      <Stack direction="row" sx={{ alignItems: 'center', gap: 1, flexWrap: 'wrap', minHeight: 32, mb: '8px' }}>
        <Typography id={headingId} component="h2" sx={{ fontSize: 16, fontWeight: 600, marginInlineEnd: '6px' }}>{ward.name}</Typography>
        <Tag strong ltr>{ward.code}</Tag>
        <Tag>{t(`inpatient.wardType.${ward.wardType}`)}</Tag>
        <Tag>{t(`inpatient.gender.${ward.genderPolicy}`)}</Tag>
        <Stack direction="row" sx={{ marginInlineStart: 'auto', alignItems: 'center', gap: 2, fontSize: 13, color: 'text.secondary', flexWrap: 'wrap' }}>
          <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }}>
            <BedOutlined aria-hidden sx={{ fontSize: 17, color: 'text.disabled' }} />
            {t('inpatient.board.wardStats', { occupied, total: usable })}
            <Box component="span" sx={{ ...numericSx, fontWeight: 600, color: 'text.primary' }}>{ward.occupancyRate}%</Box>
          </Box>
          <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: '6px' }}>
            <LogoutOutlined aria-hidden sx={{ fontSize: 17, color: 'text.disabled', transform: (th) => (th.direction === 'rtl' ? 'scaleX(-1)' : 'none') }} />
            {t('inpatient.board.dischargesToday')}
            <Box component="span" sx={{ ...numericSx, fontWeight: 600, color: 'text.primary' }}>{ward.expectedDischargesToday}</Box>
          </Box>
        </Stack>
      </Stack>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: '16px 10px', pt: '6px' }}>
        {rooms.map((r) => (
          <RoomFrame key={r.roomId} room={r} showType={r.roomTypeCode !== defaultType} today={today} language={language} onBed={onBed} />
        ))}
      </Box>
    </Box>
  );
}

function RoomFrame({ room, showType, today, language, onBed }: {
  room: RoomGroup; showType: boolean; today: string; language: Lang; onBed: (el: HTMLElement, bed: BedBoardBed) => void;
}) {
  const { t } = useTranslation();
  const n = room.beds.length;
  // Eight bed columns per row on desktop, four at ≤1100px, two on phones.
  const width = (cols: number, gap: number) => `min(100%, calc((100% - ${gap}px) / ${cols} * ${n}))`;
  return (
    <Box
      role="group"
      aria-label={t('uiInpatient.board.room', { code: room.roomCode })}
      sx={{
        position: 'relative',
        display: 'flex',
        width: width(8, 30),
        '@media (max-width: 1100px)': { width: width(4, 10) },
        '@media (max-width: 640px)': { width: width(2, 10) },
        border: '1px solid',
        borderColor: showType ? 'surface.primaryLine' : 'surface.frame',
        borderRadius: tokens.radius,
        bgcolor: 'background.paper',
        '& > .ip-bed + .ip-bed': { borderInlineStart: '1px solid', borderColor: 'surface.line2' },
        '& > .ip-bed:first-of-type': { borderStartStartRadius: '5px', borderEndStartRadius: '5px' },
        '& > .ip-bed:last-of-type': { borderStartEndRadius: '5px', borderEndEndRadius: '5px' },
      }}
    >
      <Box
        component="span"
        aria-hidden
        sx={{
          position: 'absolute', top: -9, insetInlineStart: 8, zIndex: 1, height: 17, px: '5px',
          display: 'flex', alignItems: 'center', gap: '5px', bgcolor: 'background.paper',
          ...numericSx, fontSize: 12, fontWeight: 600, color: 'text.secondary', lineHeight: '17px',
        }}
      >
        <Box component="span" sx={ltrIsolateSx}>{room.roomCode}</Box>
        {showType && (
          <Box component="span" translate="no" sx={{ fontSize: 11, fontWeight: 600, color: 'primary.main', border: '1px solid', borderColor: 'surface.primaryLine', borderRadius: tokens.radiusXs, px: '3px', lineHeight: '13px' }}>
            {room.roomTypeCode}
          </Box>
        )}
      </Box>
      {room.beds.map((b) => (
        <BedCell key={b.bedId} bed={b} roomCode={room.roomCode} today={today} language={language} onClick={(el) => onBed(el, b)} />
      ))}
    </Box>
  );
}

function BedCell({ bed: b, roomCode, today, language, onClick }: {
  bed: BedBoardBed; roomCode: string; today: string; language: Lang; onClick: (el: HTMLElement) => void;
}) {
  const { t } = useTranslation();
  const st = BED_STATE[b.status];
  const statusWord = t(`inpatient.bedStatus.${b.status}`);
  const dischargeToday = !b.dischargeOrdered && b.expectedDischargeDate?.slice(0, 10) === today;
  const oos = b.status === 'OutOfService';
  const reserved = b.status === 'Reserved';
  const ariaLabel = [
    t('uiInpatient.board.bedAria', { room: roomCode, bed: b.label, status: statusWord }),
    b.patientName,
    b.fileNumber !== null ? `${t('inpatient.common.fileNumber')} ${b.fileNumber}` : null,
    b.dischargeOrdered ? t('inpatient.board.dischargeOrdered') : dischargeToday ? t('uiInpatient.board.expectedToday') : null,
  ].filter(Boolean).join(language === 'ar' ? '، ' : ', ');
  // On the hatch, text sits on an opaque patch so it stays readable.
  const patch = oos ? { bgcolor: 'status.offFill', borderRadius: tokens.radiusXs, px: '3px', mx: '-3px' } : {};

  return (
    <ButtonBase
      className="ip-bed"
      aria-label={ariaLabel}
      aria-haspopup="menu"
      onClick={(e) => onClick(e.currentTarget)}
      sx={(theme) => ({
        flex: '1 1 0',
        minWidth: 0,
        p: '12px 10px 8px',
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'stretch',
        justifyContent: 'flex-start',
        textAlign: 'start',
        gap: '1px',
        bgcolor: st.fill,
        transition: 'background-color .12s',
        '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
        '&:hover': { bgcolor: st.hover },
        '&.Mui-focusVisible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: '-2px' },
        ...(reserved && { outline: `1.5px dashed ${theme.palette.status?.reservedLine ?? theme.palette.primary.main}`, outlineOffset: '-4px' }),
        ...(oos && { background: offServiceHatch(theme), '&:hover': { background: offServiceHatch(theme) } }),
      })}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minHeight: 20 }}>
        <Box component="span" sx={{ ...numericSx, fontWeight: 650, fontSize: 15, color: 'text.primary', minWidth: 12, ...ltrIsolateSx }}>{b.label}</Box>
        <Box
          component="span"
          sx={{ marginInlineStart: 'auto', display: 'inline-flex', alignItems: 'center', gap: '6px', fontSize: 12, whiteSpace: 'nowrap', color: st.text, fontWeight: st.strong ? 600 : 400, ...patch }}
        >
          <StatusIndicator tone={st.tone} shape={st.shape} />
          {statusWord}
        </Box>
      </Box>
      {b.patientName ? (
        <>
          <Tooltip title={b.patientName} placement="top" enterDelay={400}>
            <Box
              component="span"
              sx={{
                mt: '4px', fontSize: 13.5, fontWeight: 600, lineHeight: 1.4, color: 'text.primary',
                display: '-webkit-box', WebkitLineClamp: 2, WebkitBoxOrient: 'vertical', overflow: 'hidden', overflowWrap: 'anywhere',
              }}
            >
              {b.patientName}
            </Box>
          </Tooltip>
          {b.fileNumber !== null && (
            <Box component="span" sx={{ fontSize: 12, color: 'text.secondary', lineHeight: 1.45, whiteSpace: 'nowrap' }}>
              {t('inpatient.common.fileNumber')}{' '}
              <Box component="span" sx={{ ...inlineNumSx, fontWeight: 500, color: 'text.primary' }}>{b.fileNumber}</Box>
            </Box>
          )}
          {(b.dischargeOrdered || dischargeToday) && (
            <Box component="span" sx={{ mt: 'auto', pt: '3px', display: 'flex', alignItems: 'center', gap: '4px', fontSize: 12, fontWeight: 600, lineHeight: 1.35, color: 'status.warn' }}>
              {b.dischargeOrdered
                ? <AssignmentTurnedInOutlined aria-hidden sx={{ fontSize: 15 }} />
                : <ScheduleOutlined aria-hidden sx={{ fontSize: 15 }} />}
              {b.dischargeOrdered ? t('inpatient.board.dischargeOrdered') : t('uiInpatient.board.expectedToday')}
            </Box>
          )}
        </>
      ) : (
        <Box component="span" sx={{ mt: '4px', fontSize: 12, color: 'text.secondary', lineHeight: 1.45, whiteSpace: 'nowrap', alignSelf: 'flex-start', ...patch }}>
          {t('inpatient.board.since', { time: sinceText(b.statusSinceUtc, today, language) })}
        </Box>
      )}
    </ButtonBase>
  );
}
