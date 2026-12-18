import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Box, Button, ButtonBase, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, Grid, MenuItem,
  Stack, Switch, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import { formatMoney } from '@/shared/utils/format';
import {
  GENDER_POLICIES, WARD_TYPES, inpatientApi, inpatientKeys,
  type BedBoardBed, type GenderPolicy, type InpatientSettingsResponse, type RoomTypeResponse, type WardResponse, type WardType,
} from '../api/inpatientApi';
import { BED_STATE, CODE_PATTERN, INPATIENT_ERRORS, NoBranchNotice, ReadOnlyNotice, numOrNull } from '../components/inpatientUi';
import { ChartSection, Empty } from '../components/chart/chartShared';
import { useInpatientContext, useWards } from '../hooks/useInpatientContext';

/**
 * TenantAdmin setup: settings, room types, wards (session branch), rooms and
 * beds. The backend has no room/bed list endpoint, so rooms and beds are read
 * from the bed board (active wards, rooms and beds only).
 */
export function InpatientSetupPage() {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  if (!ctx.branchId) return (<><PageHeader title={t('inpatient.setup.title')} /><NoBranchNotice /></>);
  return (
    <Box>
      <PageHeader title={t('inpatient.setup.title')} subtitle={t('inpatient.setup.subtitle')} />
      <ReadOnlyNotice show={ctx.readOnly} />
      <Stack spacing={2.5}>
        <SettingsSection />
        <RoomTypesSection />
        <WardsSection branchId={ctx.branchId} />
      </Stack>
    </Box>
  );
}

function SettingsSection() {
  const { t } = useTranslation();
  const q = useQuery({ queryKey: inpatientKeys.settings, queryFn: inpatientApi.getSettings });
  return (
    <ChartSection first title={t('inpatient.setup.settings')}>
      {q.isPending ? <LoadingState /> : q.isError ? <ErrorState onRetry={() => void q.refetch()} minHeight={120} /> : <SettingsForm key={JSON.stringify(q.data)} initial={q.data} />}
    </ChartSection>
  );
}

function SettingsForm({ initial }: { initial: InpatientSettingsResponse }) {
  const { t } = useTranslation();
  const [census, setCensus] = useState(initial.censusLocalTime);
  const [minDays, setMinDays] = useState(String(initial.minimumChargedDays));
  const [deposit, setDeposit] = useState(initial.requireElectiveDeposit);
  const n = numOrNull(minDays);
  const censusOk = /^([01]\d|2[0-3]):[0-5]\d$/.test(census);
  const minOk = n !== null && Number.isInteger(n) && n >= 0 && n <= 30;
  const valid = censusOk && minOk;
  const save = useApiMutation({
    mutationFn: () => inpatientApi.updateSettings({ censusLocalTime: census, minimumChargedDays: n!, requireElectiveDeposit: deposit }),
    invalidate: [inpatientKeys.settings], errorCodes: INPATIENT_ERRORS, success: 'inpatient.setup.settingsSaved',
  });
  return (
    <Grid container spacing={2} sx={{ alignItems: 'flex-start' }}>
      <Grid size={{ xs: 12, sm: 4, md: 3 }}>
        <TextField fullWidth type="time" label={t('inpatient.setup.census')} value={census} onChange={(e) => setCensus(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}
          helperText={t('inpatient.setup.timeZone', { tz: initial.timeZone })} />
      </Grid>
      <Grid size={{ xs: 12, sm: 4, md: 3 }}>
        <TextField fullWidth type="number" label={t('inpatient.setup.minDays')} value={minDays} onChange={(e) => setMinDays(e.target.value)}
          error={!minOk} helperText={!minOk ? t('uiInpatient.setup.minDaysHint') : undefined} slotProps={{ htmlInput: { min: 0, max: 30 } }} />
      </Grid>
      <Grid size={{ xs: 12, sm: 4, md: 4 }}>
        <FormControlLabel control={<Switch checked={deposit} onChange={(e) => setDeposit(e.target.checked)} />} label={t('inpatient.setup.requireDeposit')} />
      </Grid>
      <Grid size={{ xs: 12, md: 2 }} sx={{ textAlign: 'end' }}>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </Grid>
    </Grid>
  );
}

function RoomTypesSection() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useQuery({ queryKey: inpatientKeys.roomTypes, queryFn: inpatientApi.listRoomTypes });
  const [editing, setEditing] = useState<RoomTypeResponse | 'new' | null>(null);
  const cols: Column<RoomTypeResponse>[] = [
    { id: 'code', header: t('inpatient.common.code'), nowrap: true, render: (r) => <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600 }}>{r.code}</Box> },
    { id: 'name', header: t('inpatient.common.name'), render: (r) => r.name },
    { id: 'deposit', header: t('inpatient.setup.electiveDeposit'), numeric: true, nowrap: true, render: (r) => (r.electiveDepositAmount !== null ? formatMoney(r.electiveDepositAmount, null, language) : '—') },
    { id: 'active', header: t('inpatient.common.status'), render: (r) => <StatusBadge tone={r.isActive ? 'success' : 'neutral'} indicator={r.isActive ? 'dot' : 'square'} label={t(r.isActive ? 'inpatient.common.active' : 'inpatient.common.inactive')} /> },
    { id: 'edit', header: '', align: 'end', render: (r) => <Button size="small" startIcon={<EditOutlined />} onClick={() => setEditing(r)} aria-label={`${t('inpatient.setup.edit')} ${r.name}`}>{t('inpatient.setup.edit')}</Button> },
  ];
  return (
    <ChartSection
      title={t('inpatient.setup.roomTypes')}
      action={<Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('inpatient.setup.addRoomType')}</Button>}
    >
      <DataTable
        columns={cols} rows={q.data} getRowId={(r) => r.id} loading={q.isPending} error={q.isError} onRetry={() => void q.refetch()}
        emptyTitle={t('inpatient.setup.noRoomTypes')} emptyDescription={t('uiInpatient.setup.noRoomTypesHint')}
        emptyAction={<Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('inpatient.setup.addRoomType')}</Button>}
      />
      {editing && <RoomTypeDialog value={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
    </ChartSection>
  );
}

function RoomTypeDialog({ value, onClose }: { value: RoomTypeResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [code, setCode] = useState(value?.code ?? '');
  const [name, setName] = useState(value?.name ?? '');
  const [deposit, setDeposit] = useState(value?.electiveDepositAmount != null ? String(value.electiveDepositAmount) : '');
  const [active, setActive] = useState(value?.isActive ?? true);
  const dep = numOrNull(deposit);
  const valid = name.trim() && (value || CODE_PATTERN.test(code.trim())) && (deposit.trim() === '' || (dep !== null && dep >= 0.01 && dep <= 10_000_000));
  const save = useApiMutation({
    mutationFn: () =>
      value
        ? inpatientApi.updateRoomType(value.id, { name: name.trim(), electiveDepositAmount: dep, isActive: active })
        : inpatientApi.createRoomType({ code: code.trim(), name: name.trim(), electiveDepositAmount: dep }),
    invalidate: [inpatientKeys.roomTypes], errorCodes: INPATIENT_ERRORS, success: 'inpatient.setup.roomTypeSaved', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={value ? t('inpatient.setup.edit') : t('inpatient.setup.addRoomType')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('inpatient.common.code')} value={code} disabled={Boolean(value)} onChange={(e) => setCode(e.target.value)} helperText={t('inpatient.setup.codeHint')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          <TextField required label={t('inpatient.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, 256))} />
          <TextField type="number" label={t('inpatient.setup.electiveDeposit')} value={deposit} onChange={(e) => setDeposit(e.target.value)} slotProps={{ htmlInput: { min: 0.01, step: '0.01' } }} />
          {value && <FormControlLabel control={<Checkbox checked={active} onChange={(e) => setActive(e.target.checked)} />} label={t('inpatient.common.active')} />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

const Tag = ({ children }: { children: string }) => (
  <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', height: 22, px: '7px', borderRadius: tokens.radiusSm, border: '1px solid', borderColor: 'divider', fontSize: 12, color: 'text.secondary', whiteSpace: 'nowrap' }}>
    {children}
  </Box>
);

function WardsSection({ branchId }: { branchId: string }) {
  const { t } = useTranslation();
  const wards = useWards(branchId);
  const board = useQuery({ queryKey: inpatientKeys.bedBoard(branchId), queryFn: () => inpatientApi.bedBoard(branchId) });
  const roomTypes = useQuery({ queryKey: inpatientKeys.roomTypes, queryFn: inpatientApi.listRoomTypes });
  const [editing, setEditing] = useState<WardResponse | 'new' | null>(null);
  const [roomFor, setRoomFor] = useState<WardResponse | null>(null);
  const [bedFor, setBedFor] = useState<{ roomId: string; roomCode: string } | null>(null);
  const [bedEdit, setBedEdit] = useState<BedBoardBed | null>(null);
  const addWard = <Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('inpatient.setup.addWard')}</Button>;

  return (
    <ChartSection title={t('inpatient.setup.wards')} meta={t('inpatient.setup.inactiveHidden')} action={addWard}>
      {wards.isPending ? <LoadingState /> : wards.isError ? <ErrorState onRetry={() => void wards.refetch()} minHeight={120} /> : wards.data.length === 0 ? (
        <Empty text={t('uiInpatient.setup.noWards')} action={<Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('inpatient.setup.addWard')}</Button>} />
      ) : (
        <Box sx={{ borderTop: '1px solid', borderColor: 'divider' }}>
          {wards.data.map((w) => {
            const bw = board.data?.wards.find((x) => x.wardId === w.id);
            const rooms = new Map<string, { roomCode: string; roomTypeCode: string; beds: BedBoardBed[] }>();
            for (const b of bw?.beds ?? []) {
              const r = rooms.get(b.roomId) ?? { roomCode: b.roomCode, roomTypeCode: b.roomTypeCode, beds: [] };
              r.beds.push(b);
              rooms.set(b.roomId, r);
            }
            return (
              <Box key={w.id} sx={{ py: 1.5, borderBottom: '1px solid', borderColor: 'divider' }}>
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ justifyContent: 'space-between', alignItems: { sm: 'center' } }}>
                  <Stack direction="row" sx={{ alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
                    <Typography component="h3" sx={{ fontSize: 15, fontWeight: 600 }}>{w.name}</Typography>
                    <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontSize: 12, fontWeight: 600, color: 'text.secondary' }}>{w.code}</Box>
                    <Tag>{t(`inpatient.wardType.${w.wardType}`)}</Tag>
                    <Tag>{t(`inpatient.gender.${w.genderPolicy}`)}</Tag>
                    {!w.isActive && <StatusBadge tone="neutral" indicator="square" label={t('inpatient.common.inactive')} />}
                  </Stack>
                  <Stack direction="row" spacing={1}>
                    <Button size="small" startIcon={<EditOutlined />} onClick={() => setEditing(w)} aria-label={`${t('inpatient.setup.edit')} ${w.name}`}>{t('inpatient.setup.edit')}</Button>
                    {w.isActive && <Button size="small" variant="outlined" startIcon={<AddOutlined />} onClick={() => setRoomFor(w)}>{t('inpatient.setup.addRoom')}</Button>}
                  </Stack>
                </Stack>
                {w.isActive && (
                  <Stack spacing={0.75} sx={{ mt: 1 }}>
                    {rooms.size === 0 ? <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.setup.noRooms')}</Typography> : [...rooms.entries()].map(([roomId, r]) => (
                      <Stack key={roomId} direction="row" useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center', gap: 0.75 }}>
                        <Box sx={{ minWidth: 96, display: 'inline-flex', alignItems: 'center', gap: 0.75 }}>
                          <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontSize: 13, fontWeight: 600 }}>{r.roomCode}</Box>
                          <Box component="span" translate="no" sx={{ ...ltrIsolateSx, fontSize: 11, fontWeight: 600, color: 'primary.main', border: '1px solid', borderColor: 'surface.primaryLine', borderRadius: tokens.radiusXs, px: '3px' }}>{r.roomTypeCode}</Box>
                        </Box>
                        {r.beds.map((b) => (
                          <ButtonBase
                            key={b.bedId}
                            onClick={() => setBedEdit(b)}
                            aria-label={t('uiInpatient.setup.editBed', { bed: b.label, status: t(`inpatient.bedStatus.${b.status}`) })}
                            sx={(theme) => ({
                              height: 28, px: '9px', gap: '6px', borderRadius: tokens.radius, border: '1px solid', borderColor: 'surface.controlBorder',
                              bgcolor: BED_STATE[b.status].fill, fontSize: 13, fontWeight: 600,
                              '&:hover': { borderColor: 'surface.controlBorderHover' },
                              '&.Mui-focusVisible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: 2 },
                            })}
                          >
                            <StatusIndicator tone={BED_STATE[b.status].tone} shape={BED_STATE[b.status].shape} />
                            <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>{b.label}</Box>
                          </ButtonBase>
                        ))}
                        <Button size="small" startIcon={<AddOutlined />} onClick={() => setBedFor({ roomId, roomCode: r.roomCode })}>{t('inpatient.setup.addBed')}</Button>
                      </Stack>
                    ))}
                  </Stack>
                )}
              </Box>
            );
          })}
        </Box>
      )}
      {editing && <WardDialog branchId={branchId} value={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      {roomFor && <RoomDialog ward={roomFor} roomTypes={(roomTypes.data ?? []).filter((r) => r.isActive)} onClose={() => setRoomFor(null)} />}
      {bedFor && <BedDialog roomId={bedFor.roomId} bed={null} onClose={() => setBedFor(null)} />}
      {bedEdit && <BedDialog roomId={bedEdit.roomId} bed={bedEdit} onClose={() => setBedEdit(null)} />}
    </ChartSection>
  );
}

function WardDialog({ branchId, value, onClose }: { branchId: string; value: WardResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [code, setCode] = useState(value?.code ?? '');
  const [name, setName] = useState(value?.name ?? '');
  const [type, setType] = useState<WardType>(value?.wardType ?? 'General');
  const [gender, setGender] = useState<GenderPolicy>(value?.genderPolicy ?? 'Mixed');
  const [active, setActive] = useState(value?.isActive ?? true);
  const valid = name.trim() && (value || CODE_PATTERN.test(code.trim()));
  const save = useApiMutation({
    mutationFn: () =>
      value
        ? inpatientApi.updateWard(value.id, { name: name.trim(), wardType: type, genderPolicy: gender, isActive: active })
        : inpatientApi.createWard({ branchId, code: code.trim(), name: name.trim(), wardType: type, genderPolicy: gender }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.setup.wardSaved', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={value ? t('inpatient.setup.edit') : t('inpatient.setup.addWard')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('inpatient.common.code')} value={code} disabled={Boolean(value)} onChange={(e) => setCode(e.target.value)} helperText={t('inpatient.setup.codeHint')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          <TextField required label={t('inpatient.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, 256))} />
          <TextField select label={t('inpatient.setup.wardType')} value={type} onChange={(e) => setType(e.target.value as WardType)}>
            {WARD_TYPES.map((w) => <MenuItem key={w} value={w}>{t(`inpatient.wardType.${w}`)}</MenuItem>)}
          </TextField>
          <TextField select label={t('inpatient.setup.genderPolicy')} value={gender} onChange={(e) => setGender(e.target.value as GenderPolicy)}>
            {GENDER_POLICIES.map((g) => <MenuItem key={g} value={g}>{t(`inpatient.gender.${g}`)}</MenuItem>)}
          </TextField>
          {value && <FormControlLabel control={<Checkbox checked={active} onChange={(e) => setActive(e.target.checked)} />} label={t('inpatient.common.active')} />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function RoomDialog({ ward, roomTypes, onClose }: { ward: WardResponse; roomTypes: RoomTypeResponse[]; onClose: () => void }) {
  const { t } = useTranslation();
  const [code, setCode] = useState('');
  const [roomTypeId, setRoomTypeId] = useState('');
  const save = useApiMutation({
    mutationFn: () => inpatientApi.createRoom(ward.id, { code: code.trim(), roomTypeId }),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.setup.roomSaved', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('uiInpatient.setup.addRoomTo', { ward: ward.name })} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('inpatient.common.code')} value={code} onChange={(e) => setCode(e.target.value)} helperText={t('inpatient.setup.codeHint')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          <TextField select required label={t('inpatient.common.roomType')} value={roomTypeId} onChange={(e) => setRoomTypeId(e.target.value)}
            helperText={roomTypes.length === 0 ? t('inpatient.setup.noRoomTypes') : undefined}>
            {roomTypes.map((r) => <MenuItem key={r.id} value={r.id}>{r.name} ({r.code})</MenuItem>)}
          </TextField>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!CODE_PATTERN.test(code.trim()) || !roomTypeId || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function BedDialog({ roomId, bed, onClose }: { roomId: string; bed: BedBoardBed | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [label, setLabel] = useState(bed?.label ?? '');
  const [active, setActive] = useState(true);
  const save = useApiMutation({
    mutationFn: () => (bed ? inpatientApi.updateBed(bed.bedId, { label: label.trim(), isActive: active }) : inpatientApi.createBed(roomId, { label: label.trim() })),
    invalidate: [inpatientKeys.all], errorCodes: INPATIENT_ERRORS, success: 'inpatient.setup.bedSaved', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={bed ? t('inpatient.setup.edit') : t('inpatient.setup.addBed')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('inpatient.setup.label')} value={label} onChange={(e) => setLabel(e.target.value.slice(0, 50))} />
          {bed && <FormControlLabel control={<Checkbox checked={active} onChange={(e) => setActive(e.target.checked)} />} label={t('inpatient.common.active')} />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!label.trim() || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
