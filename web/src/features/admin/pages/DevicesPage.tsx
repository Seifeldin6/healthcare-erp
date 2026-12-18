import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, MenuItem, Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import ContentCopyOutlined from '@mui/icons-material/ContentCopyOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { useToast } from '@/shared/components/toastContext';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useBranches } from '@/features/session/hooks/useBranches';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import { setDeviceKey } from '@/shared/api/deviceKey';
import { tenantAdminApi, tenantAdminKeys, type DeviceKeyResponse, type DeviceKind, type DeviceResponse, type DeviceStatus } from '../api/tenantAdminApi';

const KINDS: readonly DeviceKind[] = ['Workstation', 'QueueDisplay'];

/**
 * Registered devices (TenantAdmin): workstations and queue display screens.
 * Filters (status, branch, kind) live in the URL and are sent to
 * GET /tenant/devices, which filters by exact branchId, status and kind.
 */
export function DevicesPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const branches = useBranches();
  const f = useUrlFilters({ status: 'Active', branchId: '', kind: '' });
  const status = f.filters.status as DeviceStatus | '';
  const kind = f.filters.kind as DeviceKind | '';
  const [page, setPage] = useState(1);
  const [registering, setRegistering] = useState(false);
  const [editing, setEditing] = useState<DeviceResponse | null>(null);
  const [rotating, setRotating] = useState<DeviceResponse | null>(null);
  const [revoking, setRevoking] = useState<DeviceResponse | null>(null);
  const [newKey, setNewKey] = useState<DeviceKeyResponse | null>(null);
  const query = {
    pageNumber: page, pageSize: 20, status: status || undefined, branchId: f.filters.branchId || undefined, kind: kind || undefined,
  };
  const q = useQuery({ queryKey: tenantAdminKeys.devices(query), queryFn: () => tenantAdminApi.listDevices(query), placeholderData: keepPreviousData });

  const setFilter = (patch: Partial<typeof f.filters>) => {
    f.setFilters(patch);
    setPage(1);
  };
  const clearFilters = () => {
    f.clear();
    setPage(1);
  };

  const rotate = useApiMutation({
    mutationFn: (id: string) => tenantAdminApi.rotateDeviceKey(id),
    invalidate: [['tenant-admin', 'devices']], errorCodes: TENANT_ADMIN_ERRORS,
    onSuccess: (r) => { setRotating(null); setNewKey(r); },
  });
  const revoke = useApiMutation({
    mutationFn: (v: { id: string; reason: string }) => tenantAdminApi.revokeDevice(v.id, v.reason),
    invalidate: [['tenant-admin', 'devices']], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.devices.revoked', onSuccess: () => setRevoking(null),
  });

  const statusBadge = (d: DeviceResponse) => (
    <StatusBadge tone={d.status === 'Active' ? 'success' : 'neutral'} indicator={d.status === 'Active' ? 'dot' : 'square'} label={t(`tenantAdmin.devices.${d.status}`)} />
  );
  const lastSeen = (d: DeviceResponse) => (d.lastSeenAtUtc
    ? <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(d.lastSeenAtUtc, language)}</Box>
    : t('tenantAdmin.common.never'));
  const keyPrefix = (d: DeviceResponse) => <Box component="span" dir="ltr" sx={numericSx}>{d.keyPrefix}…</Box>;
  const actions = (d: DeviceResponse) => (d.status === 'Active' ? (
    <Stack direction="row" spacing={0.5} useFlexGap sx={{ justifyContent: { xs: 'flex-start', md: 'flex-end' }, flexWrap: 'wrap' }}>
      <Button size="small" onClick={() => setEditing(d)}>{t('tenantAdmin.devices.edit')}</Button>
      <Button size="small" onClick={() => setRotating(d)}>{t('tenantAdmin.devices.rotate')}</Button>
      <Button size="small" color="error" onClick={() => setRevoking(d)}>{t('tenantAdmin.devices.revoke')}</Button>
    </Stack>
  ) : <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>{d.revokeReason}</Typography>);

  const cols: Column<DeviceResponse>[] = [
    { id: 'name', header: t('tenantAdmin.common.name'), render: (d) => <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{d.name}</Typography> },
    { id: 'kind', header: t('tenantAdmin.devices.kind'), render: (d) => t(`tenantAdmin.devices.${d.kind}`) },
    { id: 'branch', header: t('tenantAdmin.common.branch'), render: (d) => <span dir="auto">{d.branchName ?? '—'}</span> },
    { id: 'key', header: t('tenantAdmin.devices.keyPrefix'), nowrap: true, render: keyPrefix },
    { id: 'status', header: t('tenantAdmin.common.status'), render: statusBadge },
    { id: 'seen', header: t('tenantAdmin.devices.lastSeen'), nowrap: true, render: lastSeen },
    { id: 'act', header: '', align: 'end', render: actions },
  ];

  const renderCard = (d: DeviceResponse) => (
    <Stack spacing={1}>
      <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 1 }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{d.name}</Typography>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t(`tenantAdmin.devices.${d.kind}`)}</Typography>
        </Box>
        {statusBadge(d)}
      </Stack>
      <Box sx={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 1 }}>
        <CardField label={t('tenantAdmin.common.branch')}><span dir="auto">{d.branchName ?? '—'}</span></CardField>
        <CardField label={t('tenantAdmin.devices.keyPrefix')}>{keyPrefix(d)}</CardField>
        <CardField label={t('tenantAdmin.devices.lastSeen')}>{lastSeen(d)}</CardField>
      </Box>
      {actions(d)}
    </Stack>
  );

  const filtered = !f.isDefault;
  const registerButton = (
    <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setRegistering(true)}>{t('tenantAdmin.devices.register')}</Button>
  );

  return (
    <Box>
      <PageHeader title={t('tenantAdmin.devices.title')} subtitle={t('tenantAdmin.devices.subtitle')} actions={registerButton} />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clearFilters} canClear={filtered}>
        <TextField select size="small" label={t('tenantAdmin.common.status')} value={status}
          onChange={(e) => setFilter({ status: e.target.value })} sx={{ minWidth: 150 }}>
          <MenuItem value="">{t('tenantAdmin.common.all')}</MenuItem>
          <MenuItem value="Active">{t('tenantAdmin.devices.Active')}</MenuItem>
          <MenuItem value="Revoked">{t('tenantAdmin.devices.Revoked')}</MenuItem>
        </TextField>
        <TextField select size="small" label={t('tenantAdmin.common.branch')} value={f.filters.branchId}
          onChange={(e) => setFilter({ branchId: e.target.value })} sx={{ minWidth: 200 }}>
          <MenuItem value="">{t('tenantAdmin.common.all')}</MenuItem>
          {(branches.data ?? []).map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
        </TextField>
        <Stack direction="row" role="group" aria-label={t('tenantAdmin.devices.kind')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('tenantAdmin.common.all')} selected={kind === ''} onClick={() => setFilter({ kind: '' })} />
          {KINDS.map((k) => (
            <FilterChip key={k} label={t(`tenantAdmin.devices.${k}`)} selected={kind === k} onClick={() => setFilter({ kind: k })} />
          ))}
        </Stack>
      </FilterBar>
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(d) => d.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} caption={t('tenantAdmin.devices.title')} renderCard={renderCard}
        emptyTitle={t('tenantAdmin.devices.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('tenantAdmin.ui.devicesEmptyHint')}
        emptyAction={filtered
          ? <Button variant="outlined" onClick={clearFilters}>{t('uiCommon.clearFilters')}</Button>
          : registerButton}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} disabled={q.isFetching} onChange={setPage} /> : undefined} />

      {registering && <DeviceDialog branches={branches.data ?? []} device={null} onClose={() => setRegistering(false)} onKey={(k) => { setRegistering(false); setNewKey(k); }} />}
      {editing && <DeviceDialog branches={branches.data ?? []} device={editing} onClose={() => setEditing(null)} onKey={() => setEditing(null)} />}
      <ConfirmDialog open={Boolean(rotating)} title={t('tenantAdmin.devices.rotate')} message={t('tenantAdmin.devices.rotateConfirm')} confirmLabel={t('tenantAdmin.devices.rotate')}
        destructive loading={rotate.isPending} onConfirm={() => rotating && rotate.mutate(rotating.id)} onClose={() => setRotating(null)} />
      <ReasonDialog open={Boolean(revoking)} title={t('tenantAdmin.devices.revokeTitle')} hint={t('tenantAdmin.devices.revokeHint')} destructive loading={revoke.isPending}
        onClose={() => setRevoking(null)} onConfirm={(reason) => revoking && revoke.mutate({ id: revoking.id, reason })} />
      {newKey && <KeyDialog value={newKey} onClose={() => setNewKey(null)} />}
    </Box>
  );
}

function CardField({ label, children }: { label: string; children: ReactNode }) {
  return (
    <Box sx={{ minWidth: 0 }}>
      <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{label}</Typography>
      <Typography variant="body2" component="div">{children}</Typography>
    </Box>
  );
}

function DeviceDialog({ branches, device, onClose, onKey }: {
  branches: { id: string; name: string }[]; device: DeviceResponse | null; onClose: () => void; onKey: (k: DeviceKeyResponse) => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(device?.name ?? '');
  const [branchId, setBranchId] = useState(device?.branchId ?? '');
  const [kind, setKind] = useState<DeviceKind>(device?.kind ?? 'Workstation');
  const save = useApiMutation<void, DeviceKeyResponse | DeviceResponse>({
    mutationFn: () =>
      device
        ? tenantAdminApi.updateDevice(device.id, { name: name.trim() !== device.name ? name.trim() : null, branchId: branchId !== device.branchId ? branchId : null })
        : tenantAdminApi.registerDevice({ name: name.trim(), branchId, kind }),
    invalidate: [['tenant-admin', 'devices']], errorCodes: TENANT_ADMIN_ERRORS, success: device ? 'tenantAdmin.devices.saved' : undefined,
    onSuccess: (r) => ('deviceKey' in r ? onKey(r) : onClose()),
  });
  const changed = !device || name.trim() !== device.name || branchId !== device.branchId;
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={device ? t('tenantAdmin.devices.edit') : t('tenantAdmin.devices.register')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('tenantAdmin.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, 120))} />
          <TextField select required label={t('tenantAdmin.common.branch')} value={branchId} onChange={(e) => setBranchId(e.target.value)}>
            {branches.map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
          </TextField>
          {!device && (
            <TextField select label={t('tenantAdmin.devices.kind')} value={kind} onChange={(e) => setKind(e.target.value as DeviceKind)}>
              <MenuItem value="Workstation">{t('tenantAdmin.devices.Workstation')}</MenuItem>
              <MenuItem value="QueueDisplay">{t('tenantAdmin.devices.QueueDisplay')}</MenuItem>
            </TextField>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>{t('tenantAdmin.common.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || !branchId || !changed || save.isPending} onClick={() => save.mutate()}>{t('tenantAdmin.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function KeyDialog({ value, onClose }: { value: DeviceKeyResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const { notify } = useToast();
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(value.deviceKey);
      notify(t('tenantAdmin.common.copied'));
    } catch {
      /* clipboard blocked: the key stays visible for manual copy */
    }
  };
  const enroll = () => {
    setDeviceKey(value.deviceKey);
    notify(t('contractFixes.device.enrolled'));
  };
  return (
    <Dialog open fullWidth maxWidth="sm">
      <FormDialogHeader title={t('tenantAdmin.devices.keyTitle')} />
      <DialogContent>
        <Stack spacing={2}>
          <Alert severity="warning">{t('tenantAdmin.devices.keyHint')}</Alert>
          <Box>
            <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{value.device.name}</Typography>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>
              {t(value.device.kind === 'Workstation' ? 'tenantAdmin.devices.keyUsageWorkstation' : 'tenantAdmin.devices.keyUsageDisplay')}
            </Typography>
          </Box>
          <Box dir="ltr" sx={{ p: 1.5, borderRadius: tokens.radius, border: '1px solid', borderColor: 'surface.frame', bgcolor: 'surface.sunk', fontFamily: 'monospace', fontSize: 14, wordBreak: 'break-all', userSelect: 'all' }}>{value.deviceKey}</Box>
        </Stack>
      </DialogContent>
      <DialogActions>
        {value.device.kind === 'Workstation' && <Button onClick={enroll}>{t('contractFixes.device.useHere')}</Button>}
        <Button startIcon={<ContentCopyOutlined />} onClick={() => void copy()}>{t('tenantAdmin.common.copy')}</Button>
        <Button variant="contained" onClick={onClose}>{t('tenantAdmin.common.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
