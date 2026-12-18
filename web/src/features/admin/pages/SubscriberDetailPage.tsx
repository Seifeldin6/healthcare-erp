import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, Stack,
  TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import StarRounded from '@mui/icons-material/StarRounded';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Link as RouterLink, useLocation, useParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import { OWNER_CONSOLE_ERRORS } from '@/shared/i18n/locales/modules/ownerConsole';
import type { SubscriptionModuleResponse } from '../api/tenantAdminApi';
import { tenantSubscriptionPath } from './TenantsPage';
import { numericSx } from '@/shared/theme/theme';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';
import {
  CONSOLE_LIMITS,
  CONSOLE_PHONE_PATTERN,
  CONSOLE_STATE_TONE,
  adminConsoleApi,
  adminConsoleKeys,
  daysAgoLabel,
  healthFlagLabel,
  isConsoleEmail,
  moduleLabel,
  percentLabel,
  stateLabel,
  type ConsoleBranchInfo,
  type ConsolePaymentResponse,
  type MonthlyUsage,
  type StaffRoleCount,
  type SubscriberRouteState,
  type SubscriberRow,
  type SubscriberType,
  type TenantConsoleDetailResponse,
  type TenantContactRequest,
  type TenantContactResponse,
} from '../api/adminConsoleApi';
import { HealthCell, KpiCard, KpiRow } from './SubscribersPage';

const SUBSCRIBERS_PATH = '/app/admin/subscribers';
const NUM_SX = numericSx;
const ACCESS_TONE: Record<string, 'success' | 'warning' | 'neutral'> = { Enabled: 'success', ReadOnly: 'warning', NotEnabled: 'neutral' };

/** The route's `:type` (case-insensitive, like the backend's enum parse); only tenants and consultants have a page. */
function parseType(value: string | undefined): SubscriberType | null {
  const v = (value ?? '').toLowerCase();
  if (v === 'tenant') return 'Tenant';
  if (v === 'consultant') return 'Consultant';
  return null;
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  const units = ['KB', 'MB', 'GB', 'TB'];
  let v = bytes / 1024;
  let i = 0;
  while (v >= 1024 && i < units.length - 1) { v /= 1024; i += 1; }
  return `${new Intl.NumberFormat('en-US', { maximumFractionDigits: 1 }).format(v)} ${units[i]}`;
}

/**
 * One subscriber in the platform owner console (SuperAdmin only;
 * `OwnerConsoleEndpoints.cs`). Tenants: GET
 * /api/admin/console/tenants/{tenantId} — profile, health, business
 * contacts (POST/PUT/DELETE contacts), branches, staff counts, modules,
 * the latest payments, 12 months of usage — plus the internal notes.
 * Consultants have no detail endpoint (only `tenants/{tenantId}`), so
 * their page shows the subscriber-list row it was opened from (router
 * state; absent after a reload) and the internal notes (GET/POST
 * /subscribers/{type}/{id}/notes).
 */
export function SubscriberDetailPage() {
  const { t } = useTranslation();
  const params = useParams<{ type: string; subscriberId: string }>();
  const location = useLocation();
  const type = parseType(params.type);
  const id = params.subscriberId ?? '';
  const routeState = location.state as SubscriberRouteState | null;
  const stateName = routeState?.name || null;
  // Only a consultant row for this very id is shown (router state survives in-app navigation only).
  const stateRow = routeState?.row && routeState.row.type === 'Consultant' && routeState.row.id.toLowerCase() === id.toLowerCase() ? routeState.row : null;

  const back = { to: SUBSCRIBERS_PATH, label: t('ownerConsole.common.back') };

  if (!type || !id) {
    return (
      <Box>
        <PageHeader title={t('ownerConsole.subscribers.title')} back={back} />
        <Alert severity="warning">{t('ownerConsole.detail.notFound')}</Alert>
      </Box>
    );
  }

  if (type === 'Consultant') {
    return (
      <Box>
        <PageHeader
          title={stateName ?? t('ownerConsole.detail.titleConsultant')}
          subtitle={t(stateRow ? 'ownerConsole.detail.consultantFromList' : 'ownerConsole.detail.consultantNotesOnly')}
          back={back}
          titleAdornment={stateRow && (
            <StatusBadge tone={CONSOLE_STATE_TONE[stateRow.status] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[stateRow.status] ?? 'neutral']}
              label={stateLabel(t, stateRow.status)} />
          )}
        />
        <ConsoleSurface>
          {stateRow && <ConsultantCard row={stateRow} />}
          <NotesSection type="Consultant" subscriberId={id} ruled={Boolean(stateRow)} />
        </ConsoleSurface>
      </Box>
    );
  }

  return <TenantDetail tenantId={id} back={back} />;
}

function TenantDetail({ tenantId, back }: { tenantId: string; back: { to: string; label: string } }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useQuery({ queryKey: adminConsoleKeys.tenant(tenantId), queryFn: () => adminConsoleApi.tenantDetail(tenantId) });

  if (q.isPending) return <Box><PageHeader title={t('ownerConsole.detail.titleTenant')} back={back} /><LoadingState /></Box>;
  if (q.isError) {
    const notFound = q.error instanceof ApiError && q.error.code === 'TENANT_NOT_FOUND';
    return (
      <Box>
        <PageHeader title={t('ownerConsole.detail.titleTenant')} back={back} />
        {notFound ? <Alert severity="warning">{t('ownerConsole.detail.notFound')}</Alert> : <ErrorState onRetry={() => void q.refetch()} />}
      </Box>
    );
  }

  const d = q.data;
  const p = d.profile;
  const tone = CONSOLE_STATE_TONE[p.status] ?? 'neutral';
  return (
    <Box>
      <PageHeader
        title={p.name}
        subtitle={t(`admin.tenants.types.${p.tenantType}`, { defaultValue: p.tenantType })}
        back={back}
        titleAdornment={<StatusBadge tone={tone} indicator={toneIndicator[tone]} label={stateLabel(t, p.status)} />}
        actions={
          <Button variant="contained" component={RouterLink} to={tenantSubscriptionPath(tenantId)}>
            {t('ownerConsole.detail.subscription')}
          </Button>
        }
        meta={[
          { id: 'plan', label: t('ownerConsole.detail.plan'), value: <span dir="auto">{p.plan}</span>, emphasis: true },
          { id: 'expires', label: t('ownerConsole.detail.expires'), value: <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(p.expiresAtUtc, language)}</Box> },
          {
            id: 'lastPayment', label: t('ownerConsole.detail.lastPayment'),
            value: p.lastPaymentAtUtc
              ? <Box component="span" dir="ltr" sx={NUM_SX}>{formatMoney(p.lastPaymentAmount, p.currency, language)}</Box>
              : '—',
            hint: p.lastPaymentAtUtc ? <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(p.lastPaymentAtUtc, language)}</Box> : undefined,
          },
          { id: 'activity', label: t('ownerConsole.detail.lastActivity'), value: <Box component="span" dir="ltr" sx={NUM_SX}>{formatDateTime(p.lastActivityAtUtc, language)}</Box> },
        ]}
      />
      <ConsoleSurface>
        <ConsoleSection title={t('uiPlatform.subscriber.overview')} ruled={false}>
          <TwoColumns>
            <ProfileCard detail={d} />
            <HealthCard detail={d} />
          </TwoColumns>
        </ConsoleSection>
        <ContactsSection tenantId={tenantId} contacts={d.contacts} />
        <TwoColumns ruled>
          <BranchesCard branches={d.branches} />
          <StaffCard staff={d.staffCounts} />
        </TwoColumns>
        <ModulesSection modules={d.subscription.modules} />
        <PaymentsSection payments={d.payments.items ?? []} total={d.payments.totalCount} />
        <UsageSection usage={d.usage} />
        <NotesSection type="Tenant" subscriberId={tenantId} />
      </ConsoleSurface>
    </Box>
  );
}

/** Two side-by-side columns on wide screens, stacked below md; `ruled` draws the section hairline above the pair. */
function TwoColumns({ children, ruled }: { children: ReactNode; ruled?: boolean }) {
  return (
    <Box
      sx={{
        display: 'grid', gridTemplateColumns: { xs: '1fr', md: 'repeat(2, minmax(0, 1fr))' }, columnGap: 4, rowGap: 3, minWidth: 0,
        ...(ruled && { borderTop: '1px solid', borderColor: 'divider', pt: '20px' }),
      }}
    >
      {children}
    </Box>
  );
}

function ProfileCard({ detail }: { detail: TenantConsoleDetailResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const p = detail.profile;
  return (
    <KpiCard title={t('ownerConsole.detail.profile')}>
      <KpiRow label={t('ownerConsole.detail.status')} value={<StatusBadge tone={CONSOLE_STATE_TONE[p.status] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[p.status] ?? 'neutral']} label={stateLabel(t, p.status)} />} />
      <KpiRow
        label={t('ownerConsole.detail.organizationAccount')}
        value={<StatusBadge tone={p.isActive ? 'success' : 'neutral'} indicator={p.isActive ? 'dot' : 'ring'} label={t(p.isActive ? 'ownerConsole.common.active' : 'ownerConsole.common.inactive')} />}
      />
      <KpiRow label={t('ownerConsole.detail.plan')} value={<span dir="auto">{p.plan}</span>} />
      <KpiRow label={t('ownerConsole.detail.expires')} value={formatDate(p.expiresAtUtc, language)} />
      <KpiRow
        label={t('ownerConsole.detail.lastPayment')}
        value={p.lastPaymentAtUtc ? `${formatDate(p.lastPaymentAtUtc, language)} · ${formatMoney(p.lastPaymentAmount, p.currency, language)}` : '—'}
      />
      <KpiRow label={t('ownerConsole.detail.lastActivity')} value={formatDateTime(p.lastActivityAtUtc, language)} />
      <KpiRow label={t('ownerConsole.detail.created')} value={formatDate(p.createdAtUtc, language)} />
    </KpiCard>
  );
}

/** The consultant's subscriber-list row (Consultations module business data only; never patient data). */
function ConsultantCard({ row }: { row: SubscriberRow }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  return (
    <ConsoleSection title={t('uiPlatform.subscriber.overview')} ruled={false}>
    <TwoColumns>
        <KpiCard title={t('ownerConsole.detail.profile')}>
          <KpiRow label={t('ownerConsole.subscribers.col_status')} value={<StatusBadge tone={CONSOLE_STATE_TONE[row.status] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[row.status] ?? 'neutral']} label={stateLabel(t, row.status)} />} />
          {row.statusReason && <Typography variant="caption" sx={{ color: 'text.secondary' }} dir="auto">{row.statusReason}</Typography>}
          <KpiRow
            label={t('ownerConsole.subscribers.col_account')}
            value={<StatusBadge tone={row.isActive ? 'success' : 'neutral'} indicator={row.isActive ? 'dot' : 'ring'} label={t(row.isActive ? 'ownerConsole.subscribers.accountEnabled' : 'ownerConsole.subscribers.accountDisabled')} />}
          />
          <KpiRow label={t('ownerConsole.common.email')} value={row.contactEmail ?? '—'} />
          <KpiRow label={t('ownerConsole.common.phone')} value={row.contactPhone ?? '—'} />
          <KpiRow label={t('ownerConsole.subscribers.col_created')} value={formatDate(row.createdAtUtc, language)} />
          <KpiRow label={t('ownerConsole.subscribers.col_lastActivity')} value={daysAgoLabel(t, row.daysSinceLastActivity)} />
        </KpiCard>
        <KpiCard title={t('ownerConsole.detail.practice')}>
          <KpiRow label={t('ownerConsole.subscribers.col_specialization')} value={<span dir="auto">{row.specialization ?? '—'}</span>} />
          <KpiRow
            label={t('ownerConsole.subscribers.col_verification')}
            value={row.verificationStatus ? t(`ownerConsole.subscribers.verification_${row.verificationStatus}`, { defaultValue: row.verificationStatus }) : '—'}
          />
          <KpiRow label={t('ownerConsole.subscribers.col_affiliated')} value={<span dir="auto">{row.affiliatedTenantName ?? t('ownerConsole.subscribers.independent')}</span>} />
          <KpiRow label={t('ownerConsole.subscribers.col_consultations30')} value={row.consultationsCompletedLast30Days ?? 0} />
          <KpiRow
            label={t('ownerConsole.subscribers.col_commission')}
            value={row.commissionPercent === null ? t('ownerConsole.subscribers.noCommission') : percentLabel(t, row.commissionPercent)}
            tone={row.commissionPercent === null ? 'warning' : undefined}
          />
        </KpiCard>
    </TwoColumns>
    </ConsoleSection>
  );
}

function HealthCard({ detail }: { detail: TenantConsoleDetailResponse }) {
  const { t } = useTranslation();
  const h = detail.health;
  return (
    <KpiCard title={t('ownerConsole.detail.health')}>
      <HealthCell health={h} />
      <KpiRow label={t('ownerConsole.health.overdueModules')} value={h.overdueModules} tone={h.overdueModules > 0 ? 'error' : undefined} />
      <KpiRow label={t('ownerConsole.health.renewalDue')} value={t(h.renewalDue ? 'ownerConsole.common.yes' : 'ownerConsole.common.no')} />
      <KpiRow label={t('ownerConsole.health.daysSinceLastActivity')} value={daysAgoLabel(t, h.daysSinceLastActivity)} />
      <KpiRow label={t('ownerConsole.health.usageLast30')} value={h.usageLast30Days} />
      <KpiRow label={t('ownerConsole.health.usagePrevious30')} value={h.usagePrevious30Days} />
      <KpiRow label={t('ownerConsole.health.trend')} value={percentLabel(t, h.usageTrendPercent)} tone={h.flags.includes('UsageDropping') ? 'warning' : undefined} />
      {h.flags.length > 0 && (
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>{h.flags.map((f) => healthFlagLabel(t, f)).join(' · ')}</Typography>
      )}
      <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('ownerConsole.health.activityHint')}</Typography>
    </KpiCard>
  );
}

// ---- Contacts --------------------------------------------------------------

function ContactsSection({ tenantId, contacts }: { tenantId: string; contacts: TenantContactResponse[] }) {
  const { t } = useTranslation();
  const [editing, setEditing] = useState<TenantContactResponse | 'new' | null>(null);
  const [deleting, setDeleting] = useState<TenantContactResponse | null>(null);
  const remove = useApiMutation({
    mutationFn: (v: { contactId: string; reason: string }) => adminConsoleApi.deleteContact(tenantId, v.contactId, v.reason || null),
    invalidate: [adminConsoleKeys.tenant(tenantId), adminConsoleKeys.subscribersRoot],
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: 'ownerConsole.detail.contactDeleted',
    onSuccess: () => setDeleting(null),
  });

  const cols: Column<TenantContactResponse>[] = [
    {
      id: 'name', header: t('ownerConsole.detail.contactName'),
      render: (c) => (
        <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center' }}>
          {c.isPrimary && <StarRounded fontSize="small" sx={{ color: 'status.warnDot' }} titleAccess={t('ownerConsole.detail.primary')} />}
          <Typography variant="body2" sx={{ fontWeight: c.isPrimary ? 600 : 500 }} dir="auto">{c.name}</Typography>
        </Stack>
      ),
    },
    { id: 'title', header: t('ownerConsole.detail.contactTitle'), render: (c) => <span dir="auto">{c.title ?? '—'}</span> },
    { id: 'phone', header: t('ownerConsole.common.phone'), nowrap: true, render: (c) => <span dir="ltr">{c.phone ?? '—'}</span> },
    { id: 'email', header: t('ownerConsole.common.email'), render: (c) => <span dir="ltr">{c.email ?? '—'}</span> },
    {
      id: 'act', header: '', align: 'end',
      render: (c) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" onClick={() => setEditing(c)} aria-label={`${t('ownerConsole.detail.editContact')} — ${c.name}`}>
            {t('ownerConsole.detail.edit')}
          </Button>
          <Button size="small" color="error" onClick={() => setDeleting(c)} aria-label={`${t('ownerConsole.detail.deleteContact')} — ${c.name}`}>
            {t('ownerConsole.detail.remove')}
          </Button>
        </Stack>
      ),
    },
  ];

  return (
    <ConsoleSection
      title={t('ownerConsole.detail.contacts')}
      actions={<Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('ownerConsole.detail.addContact')}</Button>}
    >
      <DataTable columns={cols} rows={contacts} getRowId={(c) => c.id} emptyTitle={t('ownerConsole.detail.noContacts')}
        emptyDescription={t('uiPlatform.subscriber.noContactsBody')} caption={t('ownerConsole.detail.contacts')} />
      {editing && <ContactDialog tenantId={tenantId} contact={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
      <ReasonDialog
        key={deleting?.id ?? 'none'}
        open={Boolean(deleting)}
        title={`${t('ownerConsole.detail.deleteContact')}${deleting ? ` — ${deleting.name}` : ''}`}
        label={t('ownerConsole.common.reasonOptional')}
        hint={t('ownerConsole.detail.deleteContactHint')}
        required={false}
        destructive
        confirmLabel={t('ownerConsole.detail.remove')}
        maxLength={CONSOLE_LIMITS.reasonMax}
        loading={remove.isPending}
        onClose={() => !remove.isPending && setDeleting(null)}
        onConfirm={(reason) => deleting && remove.mutate({ contactId: deleting.id, reason })}
      />
    </ConsoleSection>
  );
}

function ContactDialog({ tenantId, contact, onClose }: { tenantId: string; contact: TenantContactResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [name, setName] = useState(contact?.name ?? '');
  const [title, setTitle] = useState(contact?.title ?? '');
  const [phone, setPhone] = useState(contact?.phone ?? '');
  const [email, setEmail] = useState(contact?.email ?? '');
  const [isPrimary, setIsPrimary] = useState(contact?.isPrimary ?? false);
  const [reason, setReason] = useState('');

  const save = useApiMutation<void, TenantContactResponse>({
    mutationFn: () => {
      const body: TenantContactRequest = {
        name: name.trim(),
        title: title.trim() || null,
        phone: phone.trim() || null,
        email: email.trim() || null,
        isPrimary,
        reason: reason.trim() || null,
      };
      return contact ? adminConsoleApi.updateContact(tenantId, contact.id, body) : adminConsoleApi.createContact(tenantId, body);
    },
    invalidate: [adminConsoleKeys.tenant(tenantId), adminConsoleKeys.subscribersRoot],
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: contact ? 'ownerConsole.detail.contactSaved' : 'ownerConsole.detail.contactAdded',
    onSuccess: onClose,
  });

  const phoneError = phone.trim() !== '' && !CONSOLE_PHONE_PATTERN.test(phone);
  const emailError = email.trim() !== '' && !isConsoleEmail(email);
  const valid = name.trim() !== '' && !phoneError && !emailError;

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={contact ? t('ownerConsole.detail.editContact') : t('ownerConsole.detail.addContact')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('ownerConsole.detail.contactName')} value={name}
            onChange={(e) => setName(e.target.value.slice(0, CONSOLE_LIMITS.contactNameMax))} slotProps={{ htmlInput: { dir: 'auto' } }} />
          <TextField label={t('ownerConsole.detail.contactTitle')} value={title}
            onChange={(e) => setTitle(e.target.value.slice(0, CONSOLE_LIMITS.contactTitleMax))} slotProps={{ htmlInput: { dir: 'auto' } }} />
          <TextField label={t('ownerConsole.common.phone')} value={phone} onChange={(e) => setPhone(e.target.value.slice(0, 32))}
            error={phoneError} helperText={phoneError ? t('ownerConsole.detail.invalidPhone') : t('uiPlatform.subscriber.phoneHelp')}
            slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'tel' } }} />
          <TextField label={t('ownerConsole.common.email')} value={email} onChange={(e) => setEmail(e.target.value.slice(0, CONSOLE_LIMITS.emailMax))}
            error={emailError} helperText={emailError ? t('ownerConsole.detail.invalidEmail') : undefined}
            slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'email' } }} />
          <Box>
            <FormControlLabel control={<Checkbox checked={isPrimary} onChange={(e) => setIsPrimary(e.target.checked)} />} label={t('ownerConsole.detail.primary')} />
            <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('ownerConsole.detail.primaryHint')}</Typography>
          </Box>
          <TextField label={t('ownerConsole.common.reasonOptional')} value={reason} multiline minRows={2}
            onChange={(e) => setReason(e.target.value.slice(0, CONSOLE_LIMITS.reasonMax))} slotProps={{ htmlInput: { dir: 'auto' } }} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('ownerConsole.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('ownerConsole.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

// ---- Branches, staff, modules, payments, usage ------------------------------------

function BranchesCard({ branches }: { branches: ConsoleBranchInfo[] }) {
  const { t } = useTranslation();
  const cols: Column<ConsoleBranchInfo>[] = [
    { id: 'name', header: t('ownerConsole.common.name'), render: (b) => <span dir="auto">{b.name}</span> },
    { id: 'type', header: t('ownerConsole.detail.centerType'), render: (b) => t(`hospitalBookings.directory.types.${b.centerType}`, { defaultValue: b.centerType }) },
    {
      id: 'status', header: t('ownerConsole.common.status'),
      render: (b) => <StatusBadge tone={b.isActive ? 'success' : 'neutral'} indicator={b.isActive ? 'dot' : 'ring'} label={t(b.isActive ? 'ownerConsole.common.active' : 'ownerConsole.common.inactive')} />,
    },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.detail.branches')} ruled={false}>
      <DataTable columns={cols} rows={branches} getRowId={(b) => b.id} emptyTitle={t('ownerConsole.detail.noBranches')} caption={t('ownerConsole.detail.branches')} />
    </ConsoleSection>
  );
}

function StaffCard({ staff }: { staff: StaffRoleCount[] }) {
  const { t } = useTranslation();
  const cols: Column<StaffRoleCount>[] = [
    { id: 'role', header: t('ownerConsole.detail.role'), render: (s) => t(`tenantAdmin.roles.${s.role}`, { defaultValue: s.role }) },
    { id: 'active', header: t('ownerConsole.detail.activeCount'), numeric: true, render: (s) => <Box component="span" sx={NUM_SX}>{s.active}</Box> },
    { id: 'inactive', header: t('ownerConsole.detail.inactiveCount'), numeric: true, render: (s) => <Box component="span" sx={NUM_SX}>{s.inactive}</Box> },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.detail.staff')} ruled={false}>
      <DataTable columns={cols} rows={staff} getRowId={(s) => s.role} emptyTitle={t('ownerConsole.detail.noStaff')} caption={t('ownerConsole.detail.staff')} />
    </ConsoleSection>
  );
}

function ModulesSection({ modules }: { modules: SubscriptionModuleResponse[] }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const cols: Column<SubscriptionModuleResponse>[] = [
    { id: 'module', header: t('ownerConsole.detail.module'), render: (m) => moduleLabel(t, m.module) },
    { id: 'state', header: t('ownerConsole.detail.state'), render: (m) => <StatusBadge tone={CONSOLE_STATE_TONE[m.state] ?? 'neutral'} indicator={toneIndicator[CONSOLE_STATE_TONE[m.state] ?? 'neutral']} label={stateLabel(t, m.state)} /> },
    {
      id: 'access', header: t('ownerConsole.detail.access'),
      render: (m) => <StatusBadge tone={ACCESS_TONE[m.access] ?? 'neutral'} indicator={toneIndicator[ACCESS_TONE[m.access] ?? 'neutral']} label={t(`tenantAdmin.subscription.access_${m.access}`, { defaultValue: m.access })} />,
    },
    { id: 'paid', header: t('ownerConsole.detail.paidThrough'), nowrap: true, render: (m) => (m.isLegacyOpenEnded ? t('tenantAdmin.subscription.openEnded') : <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(m.paidThroughUtc, language)}</Box>) },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.detail.modules')}>
      <DataTable columns={cols} rows={modules} getRowId={(m) => m.module} emptyTitle={t('ownerConsole.detail.noModules')} caption={t('ownerConsole.detail.modules')} />
    </ConsoleSection>
  );
}

function PaymentsSection({ payments, total }: { payments: ConsolePaymentResponse[]; total: number }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const cols: Column<ConsolePaymentResponse>[] = [
    { id: 'received', header: t('ownerConsole.detail.received'), nowrap: true, render: (p) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(p.receivedAtUtc, language)}</Box> },
    {
      id: 'amount', header: t('ownerConsole.detail.amount'), numeric: true, nowrap: true,
      render: (p) => <Box component="span" dir="ltr" sx={{ ...NUM_SX, textDecoration: p.status === 'Voided' ? 'line-through' : 'none' }}>{formatMoney(p.amountReceived, p.currency, language)}</Box>,
    },
    { id: 'method', header: t('ownerConsole.detail.method'), render: (p) => t(`tenantAdmin.subscription.method_${p.method}`, { defaultValue: p.method }) },
    {
      id: 'status', header: t('ownerConsole.common.status'),
      render: (p) => <StatusBadge tone={p.status === 'Voided' ? 'neutral' : 'success'} indicator={p.status === 'Voided' ? 'ring' : 'dot'} label={t(p.status === 'Voided' ? 'tenantAdmin.subscription.voided' : 'tenantAdmin.subscription.payment_Recorded', { defaultValue: p.status })} />,
    },
    { id: 'reference', header: t('ownerConsole.detail.reference'), render: (p) => <span dir="ltr">{p.reference ?? '—'}</span> },
    { id: 'notes', header: t('ownerConsole.detail.internalNote'), render: (p) => <Typography variant="caption" dir="auto">{p.notes ?? p.voidReason ?? '—'}</Typography> },
  ];
  return (
    <ConsoleSection
      title={t('ownerConsole.detail.payments')}
      hint={total > payments.length ? t('ownerConsole.detail.paymentsMore', { shown: payments.length, total }) : undefined}
    >
      <DataTable columns={cols} rows={payments} getRowId={(p) => p.id} emptyTitle={t('ownerConsole.detail.noPayments')} caption={t('ownerConsole.detail.payments')} />
    </ConsoleSection>
  );
}

function UsageSection({ usage }: { usage: MonthlyUsage[] }) {
  const { t } = useTranslation();
  const num = (v: number) => <Box component="span" sx={NUM_SX}>{v}</Box>;
  const cols: Column<MonthlyUsage>[] = [
    { id: 'month', header: t('ownerConsole.detail.month'), nowrap: true, render: (u) => <span dir="ltr">{u.month}</span> },
    { id: 'staff', header: t('ownerConsole.detail.peakStaff'), numeric: true, render: (u) => num(u.peakActiveStaffUsers) },
    { id: 'signIns', header: t('ownerConsole.detail.signIns'), numeric: true, render: (u) => num(u.signIns) },
    { id: 'bookings', header: t('ownerConsole.detail.bookings'), numeric: true, render: (u) => num(u.bookingsCreated) },
    { id: 'visits', header: t('ownerConsole.detail.visits'), numeric: true, render: (u) => num(u.visitsCompleted) },
    { id: 'consultations', header: t('ownerConsole.detail.consultations'), numeric: true, render: (u) => num(u.consultationsCompleted) },
    { id: 'storage', header: t('ownerConsole.detail.storage'), numeric: true, nowrap: true, render: (u) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatBytes(u.storageBytes)}</Box> },
    { id: 'days', header: t('ownerConsole.detail.daysRecorded'), numeric: true, render: (u) => num(u.daysRecorded) },
  ];
  return (
    <ConsoleSection title={t('ownerConsole.detail.usage')} hint={t('ownerConsole.detail.usageHint')}>
      <DataTable columns={cols} rows={usage} getRowId={(u) => u.month} caption={t('ownerConsole.detail.usage')}
        emptyTitle={t('uiPlatform.subscriber.noUsage')} />
    </ConsoleSection>
  );
}

// ---- Notes -----------------------------------------------------------------

function NotesSection({ type, subscriberId, ruled = true }: { type: SubscriberType; subscriberId: string; ruled?: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const [body, setBody] = useState('');
  const q = useQuery({
    queryKey: adminConsoleKeys.notes(type, subscriberId, page),
    queryFn: () => adminConsoleApi.notes(type, subscriberId, page),
    placeholderData: keepPreviousData,
  });
  const add = useApiMutation<string, unknown>({
    mutationFn: (text) => adminConsoleApi.addNote(type, subscriberId, text),
    invalidate: [adminConsoleKeys.notesRoot(type, subscriberId), ...(type === 'Tenant' ? [adminConsoleKeys.tenant(subscriberId)] : [])],
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: 'ownerConsole.detail.noteAdded',
    onSuccess: () => { setBody(''); setPage(1); },
  });
  const notFound = q.error instanceof ApiError && q.error.code === 'SUBSCRIBER_NOT_FOUND';

  return (
    <ConsoleSection title={t('ownerConsole.detail.notes')} hint={t('ownerConsole.detail.notesHint')} ruled={ruled}>
        {notFound ? <Alert severity="warning">{t('ownerConsole.detail.notFound')}</Alert> : (
          <>
            <Stack spacing={1} sx={{ mb: 2 }}>
              <TextField
                label={t('ownerConsole.detail.noteBody')}
                value={body}
                multiline
                minRows={2}
                onChange={(e) => setBody(e.target.value.slice(0, CONSOLE_LIMITS.noteMax))}
                helperText={<Box component="span" dir="ltr" sx={NUM_SX}>{`${body.length}/${CONSOLE_LIMITS.noteMax}`}</Box>}
                slotProps={{ htmlInput: { dir: 'auto' } }}
              />
              <Box>
                <Button variant="contained" disabled={!body.trim() || add.isPending} onClick={() => add.mutate(body.trim())}>
                  {t('ownerConsole.detail.addNote')}
                </Button>
              </Box>
            </Stack>
            {q.isPending ? <LoadingState /> : q.isError ? <ErrorState onRetry={() => void q.refetch()} minHeight={120} /> : (q.data.items ?? []).length === 0 ? (
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('uiPlatform.subscriber.noNotesBody')}</Typography>
            ) : (
              <Stack component="ul" sx={{ listStyle: 'none', m: 0, p: 0, borderTop: '1px solid', borderColor: 'divider' }}>
                {(q.data.items ?? []).map((n) => (
                  <Box component="li" key={n.id} sx={{ py: 1.5, borderBottom: '1px solid', borderColor: 'surface.line2' }}>
                    <Typography variant="caption" sx={{ color: 'text.secondary' }}>
                      {n.authorName ?? t('ownerConsole.detail.unknownAuthor')} · <Box component="span" dir="ltr" sx={NUM_SX}>{formatDateTime(n.createdAtUtc, language)}</Box>
                    </Typography>
                    <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap', mt: 0.5 }}>{n.body}</Typography>
                  </Box>
                ))}
                {q.data.totalPages > 1 && (
                  <Box component="li" sx={{ pt: 1 }}><Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /></Box>
                )}
              </Stack>
            )}
          </>
        )}
    </ConsoleSection>
  );
}
