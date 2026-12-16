import { useMemo, useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, InputAdornment, Radio, RadioGroup, Stack, Switch, TextField, Typography,
} from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import AdminPanelSettingsOutlined from '@mui/icons-material/AdminPanelSettingsOutlined';
import SupportAgentOutlined from '@mui/icons-material/SupportAgentOutlined';
import PinOutlined from '@mui/icons-material/PinOutlined';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { PersonCell } from '@/shared/components/PersonCell';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { numericSx } from '@/shared/theme/theme';
import { SurfaceSection } from '../components/SurfaceSection';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import {
  REFUND_APPROVAL_MODES, tenantAdminApi, tenantAdminKeys,
  type RefundApprovalMode, type RefundCodeIssuerResponse, type RefundSettingsResponse,
} from '../api/tenantAdminApi';
import { tenantStaffApi, tenantStaffKeys, type TenantStaffResponse, type TenantStaffRole } from '../api/tenantStaffApi';

/** Backend `CommonRules.MaxReasonLength` (OptionalReason on both refund requests). */
const MAX_REASON = 1000;
/** The frontend staff client caps pageSize at 50; stop after this many pages per role. */
const STAFF_PAGE_SIZE = 50;
const STAFF_MAX_PAGES = 40;
/** Only these roles may hold the grant (`RefundApprovalEndpoints.UpdateRefundCodePermission` → ROLE_NOT_ELIGIBLE otherwise). */
const ELIGIBLE_ROLES: readonly TenantStaffRole[] = ['Doctor', 'Nurse'];

const MODE_ICONS: Record<RefundApprovalMode, ReactNode> = {
  AdminOnly: <AdminPanelSettingsOutlined />,
  ReceptionAllowed: <SupportAgentOutlined />,
  ReceptionWithApprovalCode: <PinOutlined />,
};

/**
 * Under the staff-list prefix so creating/activating/deactivating staff refreshes it, and outside
 * `tenantAdminKeys.refundSettings` so saving a mode or grant does not re-page the whole staff list.
 */
const issuerCandidatesKey = [...tenantStaffKeys.list, 'refund-issuer-candidates'] as const;

/** Every active Doctor and Nurse of the tenant (GET /api/tenant/staff, role + isActive filters, all pages). */
async function listActiveEligibleStaff(): Promise<TenantStaffResponse[]> {
  const all: TenantStaffResponse[] = [];
  for (const role of ELIGIBLE_ROLES) {
    for (let page = 1; page <= STAFF_MAX_PAGES; page += 1) {
      const res = await tenantStaffApi.listTenantStaff({ pageNumber: page, pageSize: STAFF_PAGE_SIZE, role, isActive: true });
      all.push(...(res.items ?? []));
      if (page >= res.totalPages) break;
    }
  }
  return all;
}

interface IssuerRow {
  userId: string;
  fullName: string;
  role: string;
  /** False when the person holds the grant but is not in the active Doctor/Nurse list (deactivated). */
  active: boolean;
  eligible: boolean;
  granted: boolean;
}

/** Refund approval policy for the organization (TenantAdmin only). */
export function RefundSettingsPage() {
  const { t } = useTranslation();
  const { role } = useAccess();
  const isAdmin = role === 'TenantAdmin';

  const settings = useQuery({ queryKey: tenantAdminKeys.refundSettings, queryFn: tenantAdminApi.getRefundSettings, enabled: isAdmin });

  const meta = settings.data
    ? [
      { id: 'mode', label: t('tenantAdmin.refunds.mode'), value: t(`tenantAdmin.refunds.${settings.data.refundApprovalMode}`), emphasis: true },
      {
        id: 'issuers',
        label: t('tenantAdmin.ui.refundsIssuersMeta'),
        value: <Box component="span" sx={numericSx}>{settings.data.authorizedCodeIssuers.filter((i) => i.canIssueRefundApprovalCodes).length}</Box>,
      },
    ]
    : undefined;

  return (
    <Box>
      <PageHeader title={t('tenantAdmin.refunds.title')} subtitle={t('tenantAdmin.refunds.subtitle')} meta={meta} />
      {!isAdmin ? (
        <Alert severity="info">{t('tenantAdmin.refunds.adminOnlyNotice')}</Alert>
      ) : settings.isPending ? (
        <LoadingState />
      ) : settings.isError ? (
        <ErrorState onRetry={() => void settings.refetch()} />
      ) : (
        <Box sx={{ maxWidth: 880 }}>
          <ModeSection settings={settings.data} />
          <IssuersSection settings={settings.data} />
        </Box>
      )}
    </Box>
  );
}

function ModeSection({ settings }: { settings: RefundSettingsResponse }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const saved = settings.refundApprovalMode;
  // Only the admin's unsaved choice is local; the saved mode always comes from the query, so a refetch never leaves a stale draft.
  const [draft, setDraft] = useState<RefundApprovalMode | null>(null);
  const mode = draft ?? saved;
  const [reason, setReason] = useState('');
  const changed = mode !== saved;

  const save = useApiMutation({
    mutationFn: (v: { mode: RefundApprovalMode; reason: string | null }) => tenantAdminApi.updateRefundSettings(v.mode, v.reason),
    invalidate: [tenantAdminKeys.refundSettings], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.refunds.saved',
    onSuccess: (r) => {
      qc.setQueryData(tenantAdminKeys.refundSettings, r);
      setDraft(null);
      setReason('');
    },
  });

  return (
    <SurfaceSection title={t('tenantAdmin.refunds.mode')}>
        <RadioGroup value={mode} onChange={(e) => setDraft(e.target.value as RefundApprovalMode)} aria-label={t('tenantAdmin.refunds.mode')}>
          <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
            {REFUND_APPROVAL_MODES.map((m) => (
              <ModeOption key={m} mode={m} selected={mode === m} current={saved === m} disabled={save.isPending} />
            ))}
          </Box>
        </RadioGroup>
        <TextField
          fullWidth multiline minRows={2} sx={{ mt: 2.5 }}
          label={t('tenantAdmin.refunds.changeReason')} value={reason} disabled={!changed || save.isPending}
          onChange={(e) => setReason(e.target.value.slice(0, MAX_REASON))}
          slotProps={{ htmlInput: { dir: 'auto', maxLength: MAX_REASON } }}
        />
        <Stack direction={{ xs: 'column-reverse', sm: 'row' }} spacing={1} sx={{ mt: 2, justifyContent: 'flex-end' }}>
          <Button variant="outlined" disabled={!changed || save.isPending} onClick={() => { setDraft(null); setReason(''); }}>{t('tenantAdmin.common.cancel')}</Button>
          <Button variant="contained" disabled={!changed || save.isPending} onClick={() => save.mutate({ mode, reason: reason.trim() || null })}>
            {t('tenantAdmin.common.save')}
          </Button>
        </Stack>
    </SurfaceSection>
  );
}

function ModeOption({ mode, selected, current, disabled }: { mode: RefundApprovalMode; selected: boolean; current: boolean; disabled: boolean }) {
  const { t } = useTranslation();
  return (
    <Box
      component="label"
      sx={(theme) => ({
        display: 'flex', alignItems: 'flex-start', gap: 1.5, px: 1.5, py: 1.5, cursor: disabled ? 'default' : 'pointer',
        '& + &': { borderTop: '1px solid', borderColor: 'surface.line2' },
        transition: 'background-color 120ms',
        '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
        ...(selected
          ? {
            bgcolor: 'action.selected',
            // 3px inline-start bar drawn inside the row; the RTL style cache mirrors it.
            boxShadow: `inset 3px 0 0 ${theme.palette.primary.main}`,
          }
          : { '&:hover': disabled ? undefined : { bgcolor: 'surface.rowHover' } }),
      })}
    >
      <Box aria-hidden sx={{ display: 'flex', pt: '2px', color: selected ? 'primary.main' : 'text.secondary', '& svg': { fontSize: 20 } }}>
        {MODE_ICONS[mode]}
      </Box>
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5 }}>
          <Typography variant="body1" sx={{ fontWeight: 600, fontSize: 14 }}>{t(`tenantAdmin.refunds.${mode}`)}</Typography>
          {current && <StatusBadge tone="info" indicator="ring" label={t('tenantAdmin.refunds.currentMode')} />}
        </Stack>
        <Typography variant="body2" sx={{ color: 'text.secondary', mt: 0.25 }}>{t(`tenantAdmin.refunds.${mode}Hint`)}</Typography>
      </Box>
      <Radio value={mode} disabled={disabled} sx={{ mt: -0.75, mx: -0.5 }} />
    </Box>
  );
}

function IssuersSection({ settings }: { settings: RefundSettingsResponse }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const [search, setSearch] = useState('');
  const [pending, setPending] = useState<IssuerRow | null>(null);
  const staff = useQuery({ queryKey: issuerCandidatesKey, queryFn: listActiveEligibleStaff });
  const codeMode = settings.refundApprovalMode === 'ReceptionWithApprovalCode';

  const rows = useMemo<IssuerRow[]>(() => {
    const grants = new Map(settings.authorizedCodeIssuers.map((i) => [i.userId, i]));
    const list: IssuerRow[] = (staff.data ?? []).map((s) => ({
      userId: s.id, fullName: s.fullName, role: s.role, active: true, eligible: true,
      granted: grants.get(s.id)?.canIssueRefundApprovalCodes ?? false,
    }));
    const seen = new Set(list.map((r) => r.userId));
    for (const i of settings.authorizedCodeIssuers) {
      if (seen.has(i.userId)) continue;
      list.push({
        userId: i.userId, fullName: i.fullName, role: i.role, active: false,
        eligible: (ELIGIBLE_ROLES as readonly string[]).includes(i.role), granted: i.canIssueRefundApprovalCodes,
      });
    }
    return list.sort((a, b) => Number(b.granted) - Number(a.granted) || a.fullName.localeCompare(b.fullName));
  }, [settings.authorizedCodeIssuers, staff.data]);

  const searchable = rows.length > 8;
  const needle = searchable ? search.trim().toLocaleLowerCase() : '';
  const visible = needle ? rows.filter((r) => r.fullName.toLocaleLowerCase().includes(needle)) : rows;
  const grantedCount = rows.filter((r) => r.granted).length;

  const toggle = useApiMutation({
    mutationFn: (v: { userId: string; grant: boolean; reason: string | null }) => tenantAdminApi.setRefundCodePermission(v.userId, v.grant, v.reason),
    invalidate: [tenantAdminKeys.refundSettings], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.refunds.granted',
    onSuccess: (r: RefundCodeIssuerResponse) => {
      qc.setQueryData<RefundSettingsResponse>(tenantAdminKeys.refundSettings, (old) => {
        if (!old) return old;
        const others = old.authorizedCodeIssuers.filter((i) => i.userId !== r.userId);
        return { ...old, authorizedCodeIssuers: r.canIssueRefundApprovalCodes ? [...others, r] : others };
      });
      setPending(null);
    },
  });

  return (
    <SurfaceSection
      title={t('tenantAdmin.refunds.issuers')} description={t('tenantAdmin.refunds.issuersHint')}
      actions={staff.isSuccess ? <StatusBadge tone={grantedCount > 0 ? 'info' : 'neutral'} indicator={grantedCount > 0 ? 'ring' : 'square'} label={t('tenantAdmin.refunds.grantedCount', { count: grantedCount })} /> : undefined}
    >
        <Alert severity={codeMode ? 'info' : 'warning'} icon={<InfoOutlined fontSize="inherit" />} sx={{ mb: 2 }}>
          {t(codeMode ? 'tenantAdmin.refunds.issuersActive' : 'tenantAdmin.refunds.issuersOnlyInCodeMode')}
        </Alert>

        {staff.isPending ? (
          <LoadingState minHeight={160} />
        ) : staff.isError ? (
          <ErrorState minHeight={160} onRetry={() => void staff.refetch()} />
        ) : rows.length === 0 ? (
          <EmptyState title={t('tenantAdmin.refunds.noStaff')} description={t('admin.tenantStaff.subtitle')} minHeight={160}
            action={<Button component={RouterLink} to="/app/tenant/staff" variant="outlined">{t('admin.tenantStaff.title')}</Button>} />
        ) : (
          <>
            {searchable && (
              <TextField
                fullWidth size="small" sx={{ mb: 1.5 }} placeholder={t('tenantAdmin.refunds.searchStaff')} value={search}
                onChange={(e) => setSearch(e.target.value)}
                slotProps={{
                  htmlInput: { dir: 'auto', 'aria-label': t('tenantAdmin.refunds.searchStaff') },
                  input: { startAdornment: <InputAdornment position="start"><SearchOutlined fontSize="small" /></InputAdornment> },
                }}
              />
            )}
            <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
              {visible.map((r) => (
                <Box key={r.userId} sx={{ '& + &': { borderTop: '1px solid', borderColor: 'surface.line2' } }}>
                  <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', px: { xs: 0.5, sm: 1.5 }, py: 1.25 }}>
                    <Box sx={{ flex: 1, minWidth: 0 }}>
                      <PersonCell name={r.fullName}>
                        <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }} noWrap>{r.fullName}</Typography>
                        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5 }}>
                          <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t(`tenantAdmin.roles.${r.role}`, { defaultValue: r.role })}</Typography>
                          {!r.active && <StatusBadge tone="neutral" indicator="square" label={t('tenantAdmin.staff.inactive')} />}
                        </Stack>
                        {!r.eligible && (
                          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('tenantAdmin.errors.ROLE_NOT_ELIGIBLE')}</Typography>
                        )}
                      </PersonCell>
                    </Box>
                    <Switch
                      checked={r.granted} disabled={!r.eligible || toggle.isPending}
                      onChange={() => setPending(r)}
                      slotProps={{ input: { 'aria-label': `${t('tenantAdmin.refunds.canIssue')} — ${r.fullName}` } }}
                    />
                  </Stack>
                </Box>
              ))}
              {visible.length === 0 && (
                <Typography variant="body2" sx={{ color: 'text.secondary', py: 3, textAlign: 'center' }}>{t('tenantAdmin.refunds.noMatch')}</Typography>
              )}
            </Box>
          </>
        )}

      <ReasonDialog
        key={pending?.userId ?? 'none'}
        open={Boolean(pending)} required={false} loading={toggle.isPending} destructive={Boolean(pending?.granted)}
        title={pending ? t(pending.granted ? 'tenantAdmin.refunds.revokeTitle' : 'tenantAdmin.refunds.grantTitle', { name: pending.fullName }) : ''}
        label={t('tenantAdmin.refunds.changeReason')}
        hint={pending?.granted ? t('tenantAdmin.refunds.revokeHint') : t('tenantAdmin.refunds.grantHint')}
        confirmLabel={t('tenantAdmin.common.save')} maxLength={MAX_REASON}
        onClose={() => setPending(null)}
        onConfirm={(reason) => pending && toggle.mutate({ userId: pending.userId, grant: !pending.granted, reason: reason || null })}
      />
    </SurfaceSection>
  );
}
