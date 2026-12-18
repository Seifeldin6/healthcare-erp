import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, Divider, Grid, IconButton, MenuItem,
  Stack, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import CloseOutlined from '@mui/icons-material/CloseOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import type { StatusTone } from '@/shared/types/common';
import { ADMIN_TENANTS_X_ERRORS } from '@/shared/i18n/locales/modules/adminTenantsX';
import { numericSx, readoutSx, tokens } from '@/shared/theme/theme';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';
import {
  BILLING_PERIODS,
  PAYMENT_LIMITS,
  SUBSCRIPTION_PAYMENT_METHODS,
  adminTenantApi,
  adminTenantKeys,
  type AdminSubscriptionPaymentResponse,
  type BillingPeriod,
  type ModuleCatalogEntryResponse,
  type SubscriptionModuleResponse,
  type SubscriptionPaymentMethod,
  type TenantSubscriptionResponse,
} from '../api/adminTenantApi';

/** Module / summary state (SubscriptionModuleState and the summary status share these names). */
const STATE_TONE: Record<string, StatusTone> = {
  Active: 'success', Pending: 'info', PastDue: 'warning', Expired: 'error', Suspended: 'error', Removed: 'neutral',
};
/** ModuleAccess. */
const ACCESS_TONE: Record<string, StatusTone> = { Enabled: 'success', ReadOnly: 'warning', NotEnabled: 'neutral' };

const TENANT_TYPE_KEY: Record<string, string> = {
  Hospital: 'admin.tenants.types.Hospital',
  Clinic: 'admin.tenants.types.Clinic',
  Pharmacy: 'admin.tenants.types.Pharmacy',
};

const moduleLabel = (t: TFunction, m: string) => t(`tenantAdmin.subscription.mod_${m}`, { defaultValue: m });
const stateLabel = (t: TFunction, s: string) => t(`tenantAdmin.subscription.state_${s}`, { defaultValue: s });
const periodLabel = (t: TFunction, p: string | null) => (p ? t(`tenantAdmin.subscription.period_${p}`, { defaultValue: p }) : '—');
const methodLabel = (t: TFunction, m: string) => t(`tenantAdmin.subscription.method_${m}`, { defaultValue: m });

const TENANTS_PATH = '/app/admin/tenants';
const NUM_SX = numericSx;

/**
 * SuperAdmin console for one tenant's subscription (billing routes, all
 * behind the backend "SuperAdmin" policy): the plan and summary status,
 * the module rows (remove a module), the payments received (record a
 * payment with one line per module/period, void a payment), suspend /
 * resume, and change the plan (plans come from GET
 * /api/admin/billing/plans; plan editing lives elsewhere). Every change
 * takes the audit reason the backend requires.
 */
export function TenantSubscriptionAdminPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { id: tenantId = '' } = useParams<{ id: string }>();
  const [page, setPage] = useState(1);
  const [toggling, setToggling] = useState<'suspend' | 'resume' | null>(null);
  const [changingPlan, setChangingPlan] = useState(false);
  const [recording, setRecording] = useState(false);
  const [removing, setRemoving] = useState<string | null>(null);
  const [voiding, setVoiding] = useState<AdminSubscriptionPaymentResponse | null>(null);

  const sub = useQuery({
    queryKey: adminTenantKeys.subscription(tenantId),
    queryFn: () => adminTenantApi.getSubscription(tenantId),
    enabled: Boolean(tenantId),
  });
  const payments = useQuery({
    queryKey: adminTenantKeys.payments(tenantId, page),
    queryFn: () => adminTenantApi.listPayments(tenantId, page),
    placeholderData: keepPreviousData,
    enabled: Boolean(tenantId),
  });

  // The subscription key prefixes the payments key, so one invalidation refreshes both; the list shows plan/status.
  const invalidate = [adminTenantKeys.subscription(tenantId), adminTenantKeys.list];

  const toggle = useApiMutation({
    mutationFn: (v: { action: 'suspend' | 'resume'; reason: string }) =>
      v.action === 'suspend'
        ? adminTenantApi.suspendSubscription(tenantId, v.reason)
        : adminTenantApi.resumeSubscription(tenantId, v.reason),
    invalidate, errorCodes: ADMIN_TENANTS_X_ERRORS,
    success: (_r, v) => t(v.action === 'suspend' ? 'adminTenantsX.sub.suspended' : 'adminTenantsX.sub.resumed'),
    onSuccess: () => setToggling(null),
  });
  const remove = useApiMutation({
    mutationFn: (v: { module: string; reason: string }) => adminTenantApi.removeModule(tenantId, v.module, v.reason),
    invalidate, errorCodes: ADMIN_TENANTS_X_ERRORS, success: 'adminTenantsX.modules.removed', onSuccess: () => setRemoving(null),
  });
  const voidPayment = useApiMutation({
    mutationFn: (v: { paymentId: string; reason: string }) => adminTenantApi.voidPayment(tenantId, v.paymentId, v.reason),
    invalidate, errorCodes: ADMIN_TENANTS_X_ERRORS, success: 'adminTenantsX.payments.voided', onSuccess: () => setVoiding(null),
  });

  const data = sub.data;
  const money = (n: number | null | undefined, currency?: string) => formatMoney(n, currency ?? data?.currency, language);

  const moduleCols: Column<SubscriptionModuleResponse>[] = [
    { id: 'module', header: t('tenantAdmin.subscription.module'), render: (m) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{moduleLabel(t, m.module)}</Typography> },
    { id: 'state', header: t('tenantAdmin.subscription.state'), render: (m) => <StatusBadge tone={STATE_TONE[m.state] ?? 'neutral'} indicator={toneIndicator[STATE_TONE[m.state] ?? 'neutral']} label={stateLabel(t, m.state)} /> },
    {
      id: 'access', header: t('tenantAdmin.subscription.access'),
      render: (m) => <StatusBadge tone={ACCESS_TONE[m.access] ?? 'neutral'} indicator={toneIndicator[ACCESS_TONE[m.access] ?? 'neutral']} label={t(`tenantAdmin.subscription.access_${m.access}`, { defaultValue: m.access })} />,
    },
    { id: 'period', header: t('tenantAdmin.subscription.period'), render: (m) => periodLabel(t, m.billingPeriod) },
    { id: 'price', header: t('tenantAdmin.subscription.price'), numeric: true, nowrap: true, render: (m) => <Box component="span" dir="ltr" sx={NUM_SX}>{money(m.agreedPrice)}</Box> },
    {
      id: 'paid', header: t('tenantAdmin.subscription.paidThrough'), nowrap: true,
      render: (m) => (m.isLegacyOpenEnded && !m.paidThroughUtc ? t('tenantAdmin.subscription.openEnded') : <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(m.paidThroughUtc, language)}</Box>),
    },
    { id: 'grace', header: t('tenantAdmin.subscription.graceEnds'), nowrap: true, render: (m) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(m.graceEndsAtUtc, language)}</Box> },
    {
      id: 'act', header: '', align: 'end',
      render: (m) => (m.state !== 'Removed' ? (
        <Button size="small" color="error" variant="outlined" aria-label={t('adminTenantsX.modules.removeAria', { module: moduleLabel(t, m.module) })} onClick={() => setRemoving(m.module)}>
          {t('adminTenantsX.modules.remove')}
        </Button>
      ) : null),
    },
  ];

  const paymentCols: Column<AdminSubscriptionPaymentResponse>[] = [
    { id: 'received', header: t('tenantAdmin.subscription.received'), nowrap: true, render: (p) => <Box component="span" dir="ltr" sx={NUM_SX}>{formatDateTime(p.receivedAtUtc, language)}</Box> },
    {
      id: 'amount', header: t('tenantAdmin.subscription.amount'), numeric: true, nowrap: true,
      render: (p) => <Box component="span" dir="ltr" sx={{ ...NUM_SX, fontWeight: 600 }}>{money(p.amountReceived, p.currency)}</Box>,
    },
    { id: 'method', header: t('tenantAdmin.subscription.method'), render: (p) => methodLabel(t, p.method) },
    { id: 'reference', header: t('tenantAdmin.subscription.reference'), render: (p) => (p.reference ? <span dir="ltr">{p.reference}</span> : '—') },
    {
      id: 'covers', header: t('tenantAdmin.subscription.covers'),
      render: (p) => (
        <Stack spacing={0.25}>
          {p.lines.map((l) => (
            <Typography key={l.module} variant="caption" sx={{ display: 'block' }}>
              {t('adminTenantsX.payments.line', {
                module: moduleLabel(t, l.module), period: periodLabel(t, l.billingPeriod), count: l.periodsCount, to: formatDate(l.coversToUtc, language),
              })}
            </Typography>
          ))}
        </Stack>
      ),
    },
    {
      id: 'status', header: t('adminTenantsX.payments.status'),
      render: (p) => (
        <Stack spacing={0.25}>
          <StatusBadge
            tone={p.status === 'Recorded' ? 'success' : 'neutral'}
            indicator={p.status === 'Recorded' ? 'dot' : 'ring'}
            label={p.status === 'Recorded' ? t('tenantAdmin.subscription.payment_Recorded') : t('tenantAdmin.subscription.voided')}
          />
          {p.voidReason && <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>{p.voidReason}</Typography>}
        </Stack>
      ),
    },
    { id: 'notes', header: t('adminTenantsX.payments.notes'), render: (p) => (p.notes ? <Typography variant="body2" dir="auto">{p.notes}</Typography> : '—') },
    {
      id: 'act', header: '', align: 'end',
      render: (p) => (p.status === 'Recorded' ? (
        <Button size="small" color="error" variant="outlined" aria-label={t('adminTenantsX.payments.voidAria', { amount: money(p.amountReceived, p.currency) })} onClick={() => setVoiding(p)}>
          {t('adminTenantsX.payments.voidAction')}
        </Button>
      ) : null),
    },
  ];

  const ready = Boolean(data);
  const typeKey = data ? TENANT_TYPE_KEY[data.tenantType] : undefined;
  const statusTone = data ? STATE_TONE[data.status] ?? 'neutral' : 'neutral';
  const header = (
    <PageHeader
      title={data ? t('adminTenantsX.sub.title', { name: data.tenantName }) : t('adminTenantsX.sub.titleFallback')}
      subtitle={t('adminTenantsX.sub.subtitle')}
      back={{ to: TENANTS_PATH, label: t('adminTenantsX.sub.back') }}
      titleAdornment={data && <StatusBadge tone={statusTone} indicator={toneIndicator[statusTone]} label={stateLabel(t, data.status)} />}
      actions={ready && (
        <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1 }}>
          <Button variant="outlined" onClick={() => setChangingPlan(true)}>{t('adminTenantsX.plan.change')}</Button>
          <Button
            variant="outlined"
            color={data?.isSuspended ? 'primary' : 'warning'}
            onClick={() => setToggling(data?.isSuspended ? 'resume' : 'suspend')}
          >
            {t(data?.isSuspended ? 'adminTenantsX.sub.resume' : 'adminTenantsX.sub.suspend')}
          </Button>
          <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setRecording(true)}>{t('adminTenantsX.record.action')}</Button>
        </Stack>
      )}
      meta={data ? [
        {
          id: 'plan', label: t('adminTenantsX.sub.plan'), emphasis: true,
          value: <span dir="auto">{data.plan.name}</span>,
          hint: <Box component="span" dir="ltr" sx={NUM_SX}>{data.plan.code}</Box>,
        },
        { id: 'type', label: t('adminTenantsX.sub.type'), value: typeKey ? t(typeKey) : data.tenantType },
        { id: 'paid', label: t('adminTenantsX.sub.paidThrough'), value: <Box component="span" dir="ltr" sx={NUM_SX}>{formatDate(data.earliestPaidThroughUtc, language)}</Box> },
        { id: 'grace', label: t('adminTenantsX.sub.graceDays'), value: <Box component="span" dir="ltr" sx={NUM_SX}>{data.graceDays}</Box> },
        { id: 'currency', label: t('adminTenantsX.sub.currency'), value: <Box component="span" dir="ltr" sx={NUM_SX}>{data.currency}</Box> },
      ] : undefined}
    />
  );

  return (
    <Box>
      {header}
      <ConsoleSurface>
        {sub.isPending ? (
          <LoadingState minHeight={180} />
        ) : sub.isError ? (
          <ErrorState description={apiErrorMessage(sub.error, t, ADMIN_TENANTS_X_ERRORS)} onRetry={() => void sub.refetch()} minHeight={200} />
        ) : (
          <>
            {sub.data.isSuspended && <Alert severity="error" variant="outlined">{t('adminTenantsX.sub.suspendedBanner')}</Alert>}
            <ConsoleSection title={t('tenantAdmin.subscription.modules')} hint={t('uiPlatform.tenantSub.modulesHint')} ruled={false}>
              <DataTable
                columns={moduleCols} rows={sub.data.modules} getRowId={(m) => m.module} fetching={sub.isFetching}
                caption={t('tenantAdmin.subscription.modules')} emptyTitle={t('tenantAdmin.subscription.noModules')}
                emptyDescription={t('uiPlatform.tenantSub.noModulesBody')}
                emptyAction={<Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setRecording(true)}>{t('adminTenantsX.record.action')}</Button>}
              />
            </ConsoleSection>
          </>
        )}

        <ConsoleSection title={t('tenantAdmin.subscription.payments')} ruled={!sub.isError && !sub.isPending}>
          <DataTable
            columns={paymentCols} rows={payments.data?.items ?? undefined} getRowId={(p) => p.id} loading={payments.isPending}
            fetching={payments.isFetching} error={payments.isError} onRetry={() => void payments.refetch()}
            caption={t('tenantAdmin.subscription.payments')} emptyTitle={t('tenantAdmin.subscription.noPayments')}
            emptyDescription={ready ? t('uiPlatform.tenantSub.noPaymentsBody') : undefined}
            footer={payments.data ? (
              <Pager pageNumber={payments.data.pageNumber} totalPages={payments.data.totalPages} totalCount={payments.data.totalCount} onChange={setPage} />
            ) : undefined}
          />
        </ConsoleSection>
      </ConsoleSurface>

      {/* Mounted per use: ReasonDialog keeps its typed reason until it is cancelled, so a dialog closed by a
          success would otherwise reopen pre-filled. */}
      {toggling && (
        <ReasonDialog
          open
          title={t(toggling === 'resume' ? 'adminTenantsX.sub.resume' : 'adminTenantsX.sub.suspend')}
          hint={t(toggling === 'resume' ? 'adminTenantsX.sub.resumeHint' : 'adminTenantsX.sub.suspendHint')}
          confirmLabel={t(toggling === 'resume' ? 'adminTenantsX.sub.resume' : 'adminTenantsX.sub.suspend')}
          destructive={toggling === 'suspend'}
          loading={toggle.isPending}
          onClose={() => setToggling(null)}
          onConfirm={(reason) => toggle.mutate({ action: toggling, reason })}
        />
      )}
      {removing && (
        <ReasonDialog
          open
          title={t('adminTenantsX.modules.removeTitle', { module: moduleLabel(t, removing) })}
          hint={t('adminTenantsX.modules.removeHint')}
          confirmLabel={t('adminTenantsX.modules.remove')}
          destructive
          loading={remove.isPending}
          onClose={() => setRemoving(null)}
          onConfirm={(reason) => remove.mutate({ module: removing, reason })}
        />
      )}
      {voiding && (
        <ReasonDialog
          open
          title={t('adminTenantsX.payments.voidTitle', { amount: money(voiding.amountReceived, voiding.currency) })}
          hint={t('adminTenantsX.payments.voidHint')}
          confirmLabel={t('adminTenantsX.payments.voidAction')}
          destructive
          loading={voidPayment.isPending}
          onClose={() => setVoiding(null)}
          onConfirm={(reason) => voidPayment.mutate({ paymentId: voiding.id, reason })}
        />
      )}
      {changingPlan && data && <ChangePlanDialog data={data} onClose={() => setChangingPlan(false)} />}
      {recording && data && (
        <RecordPaymentDialog
          data={data}
          onClose={() => setRecording(false)}
          onRecorded={() => {
            // Payments are listed newest received first: show the first page after a new one.
            setPage(1);
            setRecording(false);
          }}
        />
      )}
    </Box>
  );
}

function ChangePlanDialog({ data, onClose }: { data: TenantSubscriptionResponse; onClose: () => void }) {
  const { t } = useTranslation();
  const [planId, setPlanId] = useState('');
  const [reason, setReason] = useState('');
  const plans = useQuery({ queryKey: adminTenantKeys.plans, queryFn: () => adminTenantApi.listPlans() });
  const options = (plans.data?.items ?? []).filter((p) => p.id !== data.plan.id);
  const save = useApiMutation({
    mutationFn: () => adminTenantApi.changePlan(data.tenantId, planId, reason.trim()),
    invalidate: [adminTenantKeys.subscription(data.tenantId), adminTenantKeys.list],
    errorCodes: ADMIN_TENANTS_X_ERRORS, success: 'adminTenantsX.plan.changed', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('adminTenantsX.plan.change')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('adminTenantsX.plan.current', { name: data.plan.name })}</Typography>
          {plans.isPending ? <LoadingState minHeight={80} /> : plans.isError ? (
            <Alert severity="error" action={<Button size="small" onClick={() => void plans.refetch()}>{t('common.retry')}</Button>}>
              {t('adminTenantsX.plan.loadFailed')}
            </Alert>
          ) : options.length === 0 ? (
            <Alert severity="info">{t('adminTenantsX.plan.none')}</Alert>
          ) : (
            <TextField select required label={t('adminTenantsX.plan.select')} value={planId} onChange={(e) => setPlanId(e.target.value)}>
              {options.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name}&nbsp;<Box component="span" dir="ltr" sx={{ color: 'text.secondary' }}>({p.code})</Box>
                  {p.isDefault && <>&nbsp;· {t('adminTenantsX.plan.isDefault')}</>}
                </MenuItem>
              ))}
            </TextField>
          )}
          <TextField
            required multiline minRows={2} label={t('tenantAdmin.common.reason')} value={reason}
            helperText={t('uiPlatform.common.reasonAudited')}
            onChange={(e) => setReason(e.target.value.slice(0, PAYMENT_LIMITS.reasonMax))}
            slotProps={{ htmlInput: { dir: 'auto' } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('tenantAdmin.common.cancel')}</Button>
        <Button variant="contained" disabled={!planId || !reason.trim() || save.isPending} onClick={() => save.mutate()}>
          {t('adminTenantsX.plan.change')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

interface LineDraft {
  key: number;
  module: string;
  period: BillingPeriod;
  periods: string;
  discount: string;
}

const round2 = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;
const MONEY_RE = /^\d+(\.\d{1,2})?$/;
const FIVE_MINUTES = 5 * 60_000;

/** `YYYY-MM-DDTHH:mm` for a datetime-local input, in the device zone. */
function toLocalInput(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

function priceOf(entry: ModuleCatalogEntryResponse | undefined, period: BillingPeriod) {
  if (!entry) return null;
  return period === 'Monthly' ? entry.currentMonthly : entry.currentYearly;
}

/**
 * POST /api/admin/tenants/{id}/subscription/payments. One line per
 * module (unique, 1–10 lines) with its billing period, 1–36 periods and
 * an optional discount; the server prices each line from the module's
 * current price (GET /api/admin/billing/module-prices) and requires the
 * amount received to equal the sum of the agreed amounts, so the total is
 * computed here from the same prices and not typed by hand.
 */
function RecordPaymentDialog({ data, onClose, onRecorded }: { data: TenantSubscriptionResponse; onClose: () => void; onRecorded: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const catalog = useQuery({ queryKey: adminTenantKeys.modulePrices, queryFn: () => adminTenantApi.getModulePrices() });
  const [receivedAt, setReceivedAt] = useState(() => toLocalInput(new Date()));
  const [method, setMethod] = useState<SubscriptionPaymentMethod | ''>('');
  const [reference, setReference] = useState('');
  const [notes, setNotes] = useState('');
  const [reason, setReason] = useState('');
  const [nextKey, setNextKey] = useState(2);
  const [lines, setLines] = useState<LineDraft[]>([{ key: 1, module: '', period: 'Monthly', periods: '1', discount: '' }]);

  const currency = catalog.data?.currency ?? data.currency;
  const money = (n: number | null) => formatMoney(n, currency, language);
  const sellable = useMemo(
    () => (catalog.data?.modules ?? []).filter((m) => (m.allowedTenantTypes as string[]).includes(data.tenantType)),
    [catalog.data, data.tenantType],
  );

  const computed = lines.map((l) => {
    const entry = sellable.find((m) => m.name === l.module);
    const price = priceOf(entry, l.period);
    const periodsN = Number(l.periods);
    const periodsOk = /^\d+$/.test(l.periods) && periodsN >= 1 && periodsN <= PAYMENT_LIMITS.maxPeriods;
    const listAmount = price && periodsOk ? round2(price.amount * periodsN) : null;
    const discountText = l.discount.trim();
    const discountN = discountText === '' ? 0 : Number(discountText);
    const discountFormatOk = discountText === '' || MONEY_RE.test(discountText);
    const discountOk = discountFormatOk && (listAmount === null || discountN <= listAmount);
    const agreed = listAmount !== null && discountOk ? round2(listAmount - discountN) : null;
    return {
      l, entry, price, periodsN, periodsOk, listAmount, discountN, discountFormatOk, discountOk, agreed,
      valid: Boolean(entry) && Boolean(price) && periodsOk && discountOk && agreed !== null,
    };
  });
  const total = round2(computed.reduce((sum, c) => sum + (c.agreed ?? 0), 0));

  const receivedDate = receivedAt ? new Date(receivedAt) : null;
  const dateValid = receivedDate !== null && !Number.isNaN(receivedDate.getTime()) && receivedDate.getFullYear() >= 2000;
  const dateFuture = dateValid && receivedDate!.getTime() > Date.now() + FIVE_MINUTES;
  const canSubmit = dateValid && !dateFuture && method !== '' && lines.length > 0 && computed.every((c) => c.valid) && total <= PAYMENT_LIMITS.maxAmount;

  const record = useApiMutation({
    mutationFn: () => adminTenantApi.recordPayment(data.tenantId, {
      amountReceived: total,
      method: method as SubscriptionPaymentMethod,
      receivedAtUtc: receivedDate!.toISOString(),
      lines: computed.map((c) => ({
        module: c.l.module,
        billingPeriod: c.l.period,
        periodsCount: c.periodsN,
        discountAmount: c.discountN > 0 ? c.discountN : null,
      })),
      reference: reference.trim() || null,
      notes: notes.trim() || null,
      reason: reason.trim() || null,
    }),
    invalidate: [adminTenantKeys.subscription(data.tenantId), adminTenantKeys.list],
    errorCodes: ADMIN_TENANTS_X_ERRORS, success: 'adminTenantsX.record.recorded', onSuccess: onRecorded,
  });

  const update = (key: number, patch: Partial<LineDraft>) => setLines((ls) => ls.map((l) => (l.key === key ? { ...l, ...patch } : l)));
  const addLine = () => {
    setLines((ls) => [...ls, { key: nextKey, module: '', period: 'Monthly', periods: '1', discount: '' }]);
    setNextKey((k) => k + 1);
  };

  return (
    <Dialog open onClose={() => !record.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader title={t('adminTenantsX.record.title', { name: data.tenantName })} onClose={() => !record.isPending && onClose()} />
      <DialogContent>
        {catalog.isPending ? <LoadingState minHeight={160} /> : catalog.isError ? (
          <ErrorState description={t('adminTenantsX.record.catalogFailed')} onRetry={() => void catalog.refetch()} minHeight={160} />
        ) : sellable.length === 0 ? (
          <Alert severity="info">{t('adminTenantsX.record.noModules')}</Alert>
        ) : (
          <Stack spacing={2.5} sx={{ pt: 1 }}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth required type="datetime-local" label={t('adminTenantsX.record.receivedAt')} value={receivedAt}
                  onChange={(e) => setReceivedAt(e.target.value)}
                  error={!dateValid || dateFuture}
                  helperText={!dateValid ? t('adminTenantsX.record.invalidDate') : dateFuture ? t('adminTenantsX.record.futureDate') : undefined}
                  slotProps={{ inputLabel: { shrink: true }, htmlInput: { max: toLocalInput(new Date()), dir: 'ltr' } }}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth select required label={t('adminTenantsX.record.method')} value={method}
                  onChange={(e) => setMethod(e.target.value as SubscriptionPaymentMethod)}
                >
                  {SUBSCRIPTION_PAYMENT_METHODS.map((m) => <MenuItem key={m} value={m}>{methodLabel(t, m)}</MenuItem>)}
                </TextField>
              </Grid>
            </Grid>

            <Box>
              <Typography component="h3" sx={{ fontSize: 15, fontWeight: 600, mb: 1 }}>{t('adminTenantsX.record.lines')}</Typography>
              <Stack sx={{ borderTop: '1px solid', borderColor: 'divider' }}>
                {computed.map((c) => {
                  const l = c.l;
                  const usedElsewhere = new Set(lines.filter((o) => o.key !== l.key).map((o) => o.module));
                  return (
                    <Box key={l.key} sx={{ py: 1.5, borderBottom: '1px solid', borderColor: 'divider' }}>
                      <Grid container spacing={1.5} sx={{ alignItems: 'flex-start' }}>
                        <Grid size={{ xs: 12, md: 4 }}>
                          <TextField
                            fullWidth select required size="small" label={t('adminTenantsX.record.module')} value={l.module}
                            onChange={(e) => {
                              const entry = sellable.find((m) => m.name === e.target.value);
                              const period = priceOf(entry, l.period) ? l.period : (BILLING_PERIODS.find((p) => priceOf(entry, p)) ?? l.period);
                              update(l.key, { module: e.target.value, period });
                            }}
                          >
                            {sellable.map((m) => (
                              <MenuItem key={m.name} value={m.name} disabled={usedElsewhere.has(m.name)}>{moduleLabel(t, m.name)}</MenuItem>
                            ))}
                          </TextField>
                        </Grid>
                        <Grid size={{ xs: 12, sm: 6, md: 3 }}>
                          <TextField
                            fullWidth select required size="small" label={t('adminTenantsX.record.period')} value={l.period}
                            onChange={(e) => update(l.key, { period: e.target.value as BillingPeriod })}
                            error={Boolean(c.entry) && !c.price}
                            helperText={c.entry && !c.price ? t('adminTenantsX.record.noPrice') : undefined}
                          >
                            {BILLING_PERIODS.map((p) => {
                              const pr = priceOf(c.entry, p);
                              return (
                                <MenuItem key={p} value={p} disabled={Boolean(c.entry) && !pr}>
                                  {periodLabel(t, p)}
                                  {c.entry && (
                                    <Box component="span" dir="ltr" sx={{ ...NUM_SX, color: 'text.secondary', ml: 1 }}>
                                      {pr ? money(pr.amount) : t('adminTenantsX.record.noPrice')}
                                    </Box>
                                  )}
                                </MenuItem>
                              );
                            })}
                          </TextField>
                        </Grid>
                        <Grid size={{ xs: 6, sm: 3, md: 2 }}>
                          <TextField
                            fullWidth required size="small" label={t('adminTenantsX.record.periods')} value={l.periods}
                            onChange={(e) => update(l.key, { periods: e.target.value.replace(/[^\d]/g, '').slice(0, 2) })}
                            error={!c.periodsOk}
                            helperText={!c.periodsOk ? t('adminTenantsX.record.periodsRange', { max: PAYMENT_LIMITS.maxPeriods }) : undefined}
                            slotProps={{ htmlInput: { inputMode: 'numeric', dir: 'ltr', style: { fontVariantNumeric: 'tabular-nums lining-nums' } } }}
                          />
                        </Grid>
                        <Grid size={{ xs: 6, sm: 3, md: 2 }}>
                          <TextField
                            fullWidth size="small" label={t('adminTenantsX.record.discount')} value={l.discount}
                            onChange={(e) => update(l.key, { discount: e.target.value.replace(/[^\d.]/g, '').slice(0, 12) })}
                            error={!c.discountOk}
                            helperText={!c.discountFormatOk ? t('adminTenantsX.record.invalidAmount') : !c.discountOk ? t('adminTenantsX.record.discountTooHigh') : undefined}
                            slotProps={{ htmlInput: { inputMode: 'decimal', dir: 'ltr', style: { fontVariantNumeric: 'tabular-nums lining-nums' } } }}
                          />
                        </Grid>
                        <Grid size={{ xs: 12, md: 1 }} sx={{ display: 'flex', justifyContent: 'flex-end' }}>
                          <IconButton
                            size="small" aria-label={t('uiPlatform.tenantSub.removeLine', { module: l.module ? moduleLabel(t, l.module) : '' })} disabled={lines.length <= 1}
                            onClick={() => setLines((ls) => ls.filter((o) => o.key !== l.key))}
                          >
                            <CloseOutlined fontSize="small" />
                          </IconButton>
                        </Grid>
                      </Grid>
                      <Stack direction="row" spacing={2} sx={{ mt: 1, flexWrap: 'wrap', rowGap: 0.5 }}>
                        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
                          {t('adminTenantsX.record.listAmount')}: <Box component="span" dir="ltr" sx={NUM_SX}>{money(c.listAmount)}</Box>
                        </Typography>
                        <Typography variant="caption" sx={{ fontWeight: 600 }}>
                          {t('adminTenantsX.record.agreedAmount')}: <Box component="span" dir="ltr" sx={NUM_SX}>{money(c.agreed)}</Box>
                        </Typography>
                      </Stack>
                      {c.entry && c.entry.requires.length > 0 && (
                        <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block', mt: 0.5 }}>
                          {t('adminTenantsX.record.requires', { modules: c.entry.requires.map((r) => moduleLabel(t, r)).join(language === 'ar' ? '، ' : ', ') })}
                        </Typography>
                      )}
                      {c.entry && !c.entry.isBuilt && (
                        <Typography variant="caption" sx={{ color: 'status.warn', display: 'block', mt: 0.5 }}>{t('adminTenantsX.record.notBuilt')}</Typography>
                      )}
                    </Box>
                  );
                })}
              </Stack>
              <Button
                size="small" startIcon={<AddOutlined />} sx={{ mt: 1 }} onClick={addLine}
                disabled={lines.length >= Math.min(PAYMENT_LIMITS.maxLines, sellable.length)}
              >
                {t('adminTenantsX.record.addLine')}
              </Button>
            </Box>

            <Divider />
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'baseline' }}>
              <Box>
                <Typography variant="subtitle2" sx={{ fontWeight: 600 }}>{t('adminTenantsX.record.total')}</Typography>
                <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('adminTenantsX.record.totalHint')}</Typography>
              </Box>
              <Typography dir="ltr" sx={{ ...readoutSx, fontSize: tokens.readoutSize.sm }}>{money(total)}</Typography>
            </Stack>

            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth label={t('adminTenantsX.record.reference')} helperText={t('adminTenantsX.record.referenceHint')} value={reference}
                  onChange={(e) => setReference(e.target.value.slice(0, PAYMENT_LIMITS.referenceMax))}
                  slotProps={{ htmlInput: { dir: 'ltr' } }}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth label={t('adminTenantsX.record.reason')} value={reason} helperText={t('uiPlatform.common.reasonOptionalAudited')}
                  onChange={(e) => setReason(e.target.value.slice(0, PAYMENT_LIMITS.reasonMax))}
                  slotProps={{ htmlInput: { dir: 'auto' } }}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <TextField
                  fullWidth multiline minRows={2} label={t('adminTenantsX.record.notes')} helperText={t('adminTenantsX.record.notesHint')} value={notes}
                  onChange={(e) => setNotes(e.target.value.slice(0, PAYMENT_LIMITS.notesMax))}
                  slotProps={{ htmlInput: { dir: 'auto' } }}
                />
              </Grid>
            </Grid>
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={record.isPending}>{t('tenantAdmin.common.cancel')}</Button>
        <Button variant="contained" disabled={!canSubmit || record.isPending || !catalog.isSuccess} onClick={() => record.mutate()}>
          {t('adminTenantsX.record.action')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
