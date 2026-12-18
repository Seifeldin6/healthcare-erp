import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useRef, useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, Grid, MenuItem, Stack, Tab, Tabs, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import HistoryOutlined from '@mui/icons-material/HistoryOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import {
  adminBillingApi, adminBillingKeys, BILLING_LIMITS, BILLING_PERIODS, SELLABLE_MODULES,
  type BillingPeriod, type ModuleCatalogEntryResponse, type ModulePriceResponse, type TenantPlanLimits, type TenantPlanResponse,
} from '../api/adminBillingApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';

const PAGE_SIZE = 20;
const MB = 1024 * 1024;

const PRICE_ERRORS: Record<string, string> = {
  INVALID_AMOUNT: 'platformBilling.errors.INVALID_AMOUNT',
  DUPLICATE_RESOURCE: 'platformBilling.errors.priceConflict',
};
const CREATE_PLAN_ERRORS: Record<string, string> = {
  DUPLICATE_RESOURCE: 'platformBilling.errors.planCodeTaken',
};
// On update the code never changes: a 409 DUPLICATE_RESOURCE can only come from the one-default-plan index
// (another default plan saved at the same time).
const UPDATE_PLAN_ERRORS: Record<string, string> = {
  DUPLICATE_RESOURCE: 'platformBilling.errors.planConflict',
  PLAN_NOT_FOUND: 'platformBilling.errors.PLAN_NOT_FOUND',
};

/** Numbers and money: left-to-right with tabular digits so columns line up. */
function Num({ children }: { children: ReactNode }) {
  return <Box component="span" dir="ltr" sx={{ ...numericSx, whiteSpace: 'nowrap' }}>{children}</Box>;
}

function useModuleLabel() {
  const { t } = useTranslation();
  return (name: string) => t(`platformBilling.module.${name}`, { defaultValue: name });
}

/**
 * Platform catalog (SuperAdmin): module prices per billing period and the
 * tenant plans (limits). Backed by `/api/admin/billing/module-prices` and
 * `/api/admin/billing/plans` (`BillingEndpoints.cs`, SuperAdmin policy).
 *
 * The tabs sit on the faceplate's bottom edge; the open tab and the price
 * history filters live in the URL.
 */
export function PlansAndPricesPage() {
  const { t } = useTranslation();
  const { filters, setFilter } = useUrlFilters({ tab: 'prices' });
  const tab = filters.tab === 'plans' ? 'plans' : 'prices';
  return (
    <Box>
      <PageHeader
        title={t('platformBilling.catalog.title')}
        subtitle={t('platformBilling.catalog.subtitle')}
        tabs={
          <Tabs value={tab} onChange={(_, v: 'prices' | 'plans') => setFilter('tab', v)} aria-label={t('platformBilling.catalog.title')}>
            <Tab value="prices" label={t('platformBilling.catalog.tabPrices')} />
            <Tab value="plans" label={t('platformBilling.catalog.tabPlans')} />
          </Tabs>
        }
      />
      {tab === 'prices' ? <ModulePricesSection /> : <PlansSection />}
    </Box>
  );
}

// ---------------- Module prices ----------------

function ModulePricesSection() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  const canWrite = useAccess().role === 'SuperAdmin';
  const sep = language === 'ar' ? '، ' : ', ';
  const q = useQuery({ queryKey: adminBillingKeys.modulePrices(), queryFn: () => adminBillingApi.getModulePrices() });
  const [setting, setSetting] = useState<ModuleCatalogEntryResponse | null>(null);
  // The history filters are also set from the table's History buttons, so they live here (in the URL); the page resets with them.
  const historyFilters = useUrlFilters({ module: '', period: '' });
  const historyModule = (SELLABLE_MODULES as readonly string[]).includes(historyFilters.filters.module) ? historyFilters.filters.module : '';
  const historyPeriod = (BILLING_PERIODS as readonly string[]).includes(historyFilters.filters.period) ? (historyFilters.filters.period as BillingPeriod) : '';
  const [historyPage, setHistoryPage] = useState(1);
  const setHistoryModule = (module: string) => { historyFilters.setFilter('module', module); setHistoryPage(1); };
  const historyRef = useRef<HTMLDivElement>(null);
  const currency = q.data?.currency ?? '';

  const priceCell = (p: ModulePriceResponse | null) => (p ? (
    <Stack spacing={0}>
      <Typography variant="body2" sx={{ fontWeight: 600 }}><Num>{formatMoney(p.amount, currency, language)}</Num></Typography>
      <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('platformBilling.prices.since', { date: formatDate(p.effectiveFromUtc, language) })}</Typography>
    </Stack>
  ) : <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('platformBilling.prices.notSet')}</Typography>);

  const showHistory = (name: string) => {
    setHistoryModule(name);
    historyRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  };

  const cols: Column<ModuleCatalogEntryResponse>[] = [
    {
      id: 'module', header: t('platformBilling.common.module'),
      render: (m) => (
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap' }}>
          <Typography variant="body2" sx={{ fontWeight: 600 }}>{moduleLabel(m.name)}</Typography>
          {!m.isBuilt && <StatusBadge tone="neutral" indicator="ring" label={t('platformBilling.prices.notBuilt')} />}
        </Stack>
      ),
    },
    { id: 'requires', header: t('platformBilling.prices.requires'), render: (m) => (m.requires.length ? m.requires.map(moduleLabel).join(sep) : '—') },
    { id: 'types', header: t('platformBilling.prices.tenantTypes'), render: (m) => m.allowedTenantTypes.map((x) => t(`platformBilling.tenantType.${x}`, { defaultValue: x })).join(sep) },
    { id: 'monthly', header: t('platformBilling.prices.monthly'), numeric: true, render: (m) => priceCell(m.currentMonthly) },
    { id: 'yearly', header: t('platformBilling.prices.yearly'), numeric: true, render: (m) => priceCell(m.currentYearly) },
    {
      id: 'act', header: '', align: 'end',
      render: (m) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" startIcon={<HistoryOutlined />} aria-label={t('platformBilling.prices.historyFor', { module: moduleLabel(m.name) })} onClick={() => showHistory(m.name)}>{t('platformBilling.prices.history')}</Button>
          {canWrite && <Button size="small" variant="outlined" aria-label={t('platformBilling.prices.dialogTitle', { module: moduleLabel(m.name) })} onClick={() => setSetting(m)}>{t('platformBilling.prices.setPrice')}</Button>}
        </Stack>
      ),
    },
  ];

  return (
    <ConsoleSurface>
      <ConsoleSection
        title={t('platformBilling.catalog.tabPrices')}
        hint={q.data ? t('platformBilling.prices.currencyNote', { currency: q.data.currency }) : undefined}
        ruled={false}
      >
        <DataTable columns={cols} rows={q.data?.modules} getRowId={(m) => m.name} loading={q.isPending} fetching={q.isFetching} error={q.isError}
          onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.prices.empty')} selectedRowId={historyModule || null}
          caption={t('platformBilling.catalog.tabPrices')} />
      </ConsoleSection>
      <Box ref={historyRef} sx={{ scrollMarginTop: 80 }}>
        <PriceHistory
          module={historyModule} period={historyPeriod} page={historyPage} currency={currency}
          onModuleChange={setHistoryModule}
          onPeriodChange={(period) => { historyFilters.setFilter('period', period); setHistoryPage(1); }}
          onClear={() => { historyFilters.clear(); setHistoryPage(1); }}
          canClear={historyFilters.activeCount > 0}
          onPageChange={setHistoryPage}
        />
      </Box>
      {setting && q.data && <SetPriceDialog entry={setting} currency={q.data.currency} onClose={() => setSetting(null)} />}
    </ConsoleSurface>
  );
}

interface PriceHistoryProps {
  module: string;
  period: BillingPeriod | '';
  page: number;
  onModuleChange: (m: string) => void;
  onPeriodChange: (p: string) => void;
  onClear: () => void;
  canClear: boolean;
  onPageChange: (p: number) => void;
  currency: string;
}

function PriceHistory({ module, period, page, onModuleChange, onPeriodChange, onClear, canClear, onPageChange: setPage, currency }: PriceHistoryProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  const query = { module: module || undefined, billingPeriod: period || undefined, pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({ queryKey: adminBillingKeys.priceHistory(query), queryFn: () => adminBillingApi.getModulePriceHistory(query), placeholderData: keepPreviousData });

  const cols: Column<ModulePriceResponse>[] = [
    { id: 'module', header: t('platformBilling.common.module'), render: (p) => moduleLabel(p.module) },
    { id: 'period', header: t('platformBilling.common.period'), render: (p) => t(`platformBilling.period.${p.billingPeriod}`) },
    { id: 'amount', header: t('platformBilling.common.amount'), numeric: true, render: (p) => <Num>{formatMoney(p.amount, currency, language)}</Num> },
    { id: 'from', header: t('platformBilling.prices.effectiveFrom'), nowrap: true, render: (p) => <Num>{formatDateTime(p.effectiveFromUtc, language)}</Num> },
    {
      id: 'to', header: t('platformBilling.prices.effectiveTo'), nowrap: true,
      render: (p) => (p.effectiveToUtc ? <Num>{formatDateTime(p.effectiveToUtc, language)}</Num> : <StatusBadge tone="success" indicator="dot" label={t('platformBilling.prices.inForce')} />),
    },
  ];

  return (
    <ConsoleSection title={t('platformBilling.prices.historyTitle')} hint={t('uiPlatform.catalog.historyHint')}>
      <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }} onClear={onClear} canClear={canClear}>
        <TextField select size="small" label={t('platformBilling.common.module')} value={module} sx={{ minWidth: 200 }}
          onChange={(e) => onModuleChange(e.target.value)}>
          <MenuItem value="">{t('platformBilling.common.all')}</MenuItem>
          {SELLABLE_MODULES.map((m) => <MenuItem key={m} value={m}>{moduleLabel(m)}</MenuItem>)}
        </TextField>
        <TextField select size="small" label={t('platformBilling.common.period')} value={period} sx={{ minWidth: 160 }}
          onChange={(e) => onPeriodChange(e.target.value)}>
          <MenuItem value="">{t('platformBilling.common.all')}</MenuItem>
          {BILLING_PERIODS.map((p) => <MenuItem key={p} value={p}>{t(`platformBilling.period.${p}`)}</MenuItem>)}
        </TextField>
      </FilterBar>
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(p) => p.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.prices.historyEmpty')}
        emptyDescription={canClear ? t('uiCommon.emptyFiltered') : undefined} caption={t('platformBilling.prices.historyTitle')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
    </ConsoleSection>
  );
}

const toCents = (n: number) => Math.round(n * 100);

function SetPriceDialog({ entry, currency, onClose }: { entry: ModuleCatalogEntryResponse; currency: string; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const moduleLabel = useModuleLabel();
  const [period, setPeriod] = useState<BillingPeriod>('Monthly');
  const [amount, setAmount] = useState('');
  const [confirming, setConfirming] = useState(false);

  const current = period === 'Monthly' ? entry.currentMonthly : entry.currentYearly;
  const other = period === 'Monthly' ? entry.currentYearly : entry.currentMonthly;
  const trimmed = amount.trim();
  const wellFormed = /^\d+(\.\d{1,2})?$/.test(trimmed);
  const value = wellFormed ? Number(trimmed) : NaN;
  const formatError = trimmed !== '' && (!wellFormed || value <= 0);
  const tooLarge = wellFormed && value > BILLING_LIMITS.maxAmount;
  // Backend rule (SetModulePrice): yearly must stay below 12 monthly prices.
  const monthlyCents = period === 'Monthly' ? (wellFormed ? toCents(value) : null) : other ? toCents(other.amount) : null;
  const yearlyCents = period === 'Yearly' ? (wellFormed ? toCents(value) : null) : other ? toCents(other.amount) : null;
  const breaksYearlyRule = monthlyCents !== null && yearlyCents !== null && yearlyCents >= monthlyCents * 12;
  const ruleHint = other
    ? period === 'Yearly'
      ? t('platformBilling.prices.yearlyRule', { limit: formatMoney(other.amount * 12, currency, language) })
      : t('platformBilling.prices.monthlyRule', { limit: formatMoney(other.amount / 12, currency, language) })
    : null;
  const valid = wellFormed && value > 0 && !tooLarge && !breaksYearlyRule;

  const save = useApiMutation({
    mutationFn: (reason: string) => adminBillingApi.setModulePrice({ module: entry.name, billingPeriod: period, amount: value, reason: reason.trim() }),
    invalidate: [adminBillingKeys.modulePrices()],
    errorCodes: PRICE_ERRORS,
    success: 'platformBilling.prices.saved',
    onSuccess: () => { setConfirming(false); onClose(); },
  });

  return (
    <>
      <Dialog open={!confirming} onClose={onClose} fullWidth maxWidth="xs">
        <FormDialogHeader title={t('platformBilling.prices.dialogTitle', { module: moduleLabel(entry.name) })} onClose={onClose} />
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField select label={t('platformBilling.common.period')} value={period} onChange={(e) => setPeriod(e.target.value as BillingPeriod)}>
              {BILLING_PERIODS.map((p) => <MenuItem key={p} value={p}>{t(`platformBilling.period.${p}`)}</MenuItem>)}
            </TextField>
            <Box sx={{ p: 1.25, borderRadius: tokens.radius, bgcolor: 'surface.sunk', border: '1px solid', borderColor: 'divider' }}>
              <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t(`platformBilling.prices.current_${period}`)}</Typography>
              <Typography variant="body1" sx={{ fontWeight: 600 }}>
                {current ? <Num>{formatMoney(current.amount, currency, language)}</Num> : t('platformBilling.prices.notSet')}
              </Typography>
            </Box>
            <TextField
              required autoFocus label={t('platformBilling.prices.newAmount', { currency })} value={amount}
              onChange={(e) => setAmount(e.target.value.replace(/[^\d.]/g, '').slice(0, 13))}
              error={formatError || tooLarge || breaksYearlyRule}
              helperText={formatError ? t('platformBilling.prices.amountInvalid') : tooLarge ? t('platformBilling.prices.amountTooLarge') : ruleHint}
              slotProps={{ htmlInput: { inputMode: 'decimal', dir: 'ltr', style: { fontVariantNumeric: 'tabular-nums lining-nums' } } }}
            />
            <Alert severity="info">{t('platformBilling.prices.effectHint')}</Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{t('platformBilling.common.cancel')}</Button>
          <Button variant="contained" disabled={!valid} onClick={() => setConfirming(true)}>{t('platformBilling.common.save')}</Button>
        </DialogActions>
      </Dialog>
      <ReasonDialog
        open={confirming}
        title={t('platformBilling.prices.dialogTitle', { module: moduleLabel(entry.name) })}
        label={t('platformBilling.common.reason')}
        hint={t('platformBilling.prices.reasonHint')}
        maxLength={BILLING_LIMITS.maxReasonLength}
        loading={save.isPending}
        onClose={() => setConfirming(false)}
        onConfirm={(reason) => save.mutate(reason)}
      >
        <Typography variant="body2">
          {t(`platformBilling.period.${period}`)}: <Num>{formatMoney(valid ? value : null, currency, language)}</Num>
        </Typography>
      </ReasonDialog>
    </>
  );
}

// ---------------- Plans ----------------

/** Bytes as GB (from 1 GB) or MB, with a localized unit. */
function formatBytes(bytes: number, t: TFunction): string {
  const gb = bytes / (1024 * MB);
  const fmt = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });
  return gb >= 1 ? t('platformBilling.plans.sizeGb', { value: fmt.format(gb) }) : t('platformBilling.plans.sizeMb', { value: fmt.format(bytes / MB) });
}

/** A number with a localized unit: it follows the reading direction (the number leads in both languages); digits stay tabular. */
function Quantity({ children }: { children: ReactNode }) {
  return <Box component="span" sx={{ fontVariantNumeric: 'tabular-nums lining-nums', whiteSpace: 'nowrap' }}>{children}</Box>;
}

function PerMinute({ count }: { count: number }) {
  const { t } = useTranslation();
  return <Quantity>{t('platformBilling.plans.perMinute', { value: count })}</Quantity>;
}

function PlansSection() {
  const { t } = useTranslation();
  const canWrite = useAccess().role === 'SuperAdmin';
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<TenantPlanResponse | 'new' | null>(null);
  const query = { pageNumber: page, pageSize: PAGE_SIZE };
  const q = useQuery({ queryKey: adminBillingKeys.plans(query), queryFn: () => adminBillingApi.getPlans(query), placeholderData: keepPreviousData });

  const limit = (v: number | null) => (v === null ? <Typography variant="body2" component="span" sx={{ color: 'text.secondary' }}>{t('platformBilling.common.unlimited')}</Typography> : <Num>{v}</Num>);
  const withDefault = (own: number | null, effective: ReactNode) => (
    <Stack spacing={0}>
      <Typography variant="body2" component="span">{effective}</Typography>
      {own === null && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('platformBilling.common.platformDefault')}</Typography>}
    </Stack>
  );

  const cols: Column<TenantPlanResponse>[] = [
    { id: 'code', header: t('platformBilling.plans.code'), render: (p) => <Box component="span" dir="ltr" sx={numericSx}>{p.code}</Box> },
    {
      id: 'name', header: t('platformBilling.plans.name'),
      render: (p) => (
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{p.name}</Typography>
          {p.isDefault && <StatusBadge tone="info" indicator="ring" label={t('platformBilling.plans.defaultBadge')} />}
        </Stack>
      ),
    },
    { id: 'storage', header: t('platformBilling.plans.storage'), numeric: true, render: (p) => withDefault(p.storageQuotaBytes, <Quantity>{formatBytes(p.effectiveStorageQuotaBytes, t)}</Quantity>) },
    { id: 'upT', header: t('platformBilling.plans.uploadsTenant'), numeric: true, render: (p) => withDefault(p.uploadsPerMinutePerTenant, <PerMinute count={p.effectiveUploadsPerMinutePerTenant} />) },
    { id: 'upU', header: t('platformBilling.plans.uploadsUser'), numeric: true, render: (p) => withDefault(p.uploadsPerMinutePerUser, <PerMinute count={p.effectiveUploadsPerMinutePerUser} />) },
    { id: 'branches', header: t('platformBilling.plans.maxBranches'), numeric: true, render: (p) => limit(p.maxBranches) },
    { id: 'staff', header: t('platformBilling.plans.maxActiveStaff'), numeric: true, render: (p) => limit(p.maxActiveStaff) },
    { id: 'beds', header: t('platformBilling.plans.maxBeds'), numeric: true, render: (p) => limit(p.maxBeds) },
    {
      id: 'act', header: '', align: 'end',
      render: (p) => (canWrite ? <Button size="small" startIcon={<EditOutlined />} aria-label={t('platformBilling.plans.editTitle', { code: p.code })} onClick={() => setEditing(p)}>{t('platformBilling.common.edit')}</Button> : null),
    },
  ];

  return (
    <ConsoleSection
      title={t('platformBilling.catalog.tabPlans')}
      hint={t('uiPlatform.catalog.plansHint')}
      ruled={false}
      actions={canWrite && (
        <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('platformBilling.plans.add')}</Button>
      )}
    >
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(p) => p.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('platformBilling.plans.empty')} caption={t('platformBilling.catalog.tabPlans')}
        emptyAction={canWrite ? <Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setEditing('new')}>{t('platformBilling.plans.add')}</Button> : undefined}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      {editing && <PlanDialog plan={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
    </ConsoleSection>
  );
}

type IntRule = 'uploads' | 'nonNegative';

/** The plan limits are C# `int?` (Int32): a larger number fails JSON binding on the server. */
const MAX_INT32 = 2_147_483_647;

/** '' → null (blank = platform default / no limit); otherwise a whole number checked against the backend rule, or undefined when invalid. */
function parseLimit(raw: string, rule: IntRule): number | null | undefined {
  const s = raw.trim();
  if (s === '') return null;
  if (!/^\d+$/.test(s)) return undefined;
  const n = Number(s);
  if (!Number.isSafeInteger(n) || n > MAX_INT32) return undefined;
  if (rule === 'uploads' && (n < BILLING_LIMITS.minUploadsPerMinute || n > BILLING_LIMITS.maxUploadsPerMinute)) return undefined;
  return n;
}

const toText = (v: number | null | undefined) => (v === null || v === undefined ? '' : String(v));

function PlanDialog({ plan, onClose }: { plan: TenantPlanResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const initialStorage = plan?.storageQuotaBytes != null ? String(plan.storageQuotaBytes / MB) : '';
  const [code, setCode] = useState(plan?.code ?? '');
  const [name, setName] = useState(plan?.name ?? '');
  const [isDefault, setIsDefault] = useState(plan?.isDefault ?? false);
  const [storage, setStorage] = useState(initialStorage);
  const [upTenant, setUpTenant] = useState(toText(plan?.uploadsPerMinutePerTenant));
  const [upUser, setUpUser] = useState(toText(plan?.uploadsPerMinutePerUser));
  const [branches, setBranches] = useState(toText(plan?.maxBranches));
  const [staff, setStaff] = useState(toText(plan?.maxActiveStaff));
  const [beds, setBeds] = useState(toText(plan?.maxBeds));
  const [reason, setReason] = useState('');

  // Storage is entered in MB; an unchanged value keeps the stored byte count exactly.
  // The quota is a C# `long?` sent as a JSON number: it must stay a safe integer to reach the server exactly.
  const storageMb = /^\d+(\.\d+)?$/.test(storage.trim()) ? Number(storage.trim()) : storage.trim() === '' ? null : NaN;
  const newStorageBytes = storageMb === null || Number.isNaN(storageMb) ? NaN : Math.round(storageMb * MB);
  const storageBytes: number | null | undefined = storage === initialStorage && plan
    ? plan.storageQuotaBytes
    : storageMb === null ? null : Number.isSafeInteger(newStorageBytes) && newStorageBytes > 0 ? newStorageBytes : undefined;

  const limits = {
    storageQuotaBytes: storageBytes,
    uploadsPerMinutePerTenant: parseLimit(upTenant, 'uploads'),
    uploadsPerMinutePerUser: parseLimit(upUser, 'uploads'),
    maxBranches: parseLimit(branches, 'nonNegative'),
    maxActiveStaff: parseLimit(staff, 'nonNegative'),
    maxBeds: parseLimit(beds, 'nonNegative'),
  };
  const codeOk = plan !== null || BILLING_LIMITS.planCodePattern.test(code.trim());
  const nameOk = name.trim().length > 0 && name.trim().length <= BILLING_LIMITS.maxPlanNameLength;
  const limitsOk = Object.values(limits).every((v) => v !== undefined);
  const valid = codeOk && nameOk && limitsOk;

  const save = useApiMutation<void, TenantPlanResponse>({
    mutationFn: () => {
      const body = { ...(limits as TenantPlanLimits), name: name.trim(), isDefault, reason: reason.trim() || null };
      return plan ? adminBillingApi.updatePlan(plan.id, body) : adminBillingApi.createPlan({ ...body, code: code.trim() });
    },
    invalidate: [adminBillingKeys.plansAll],
    errorCodes: plan ? UPDATE_PLAN_ERRORS : CREATE_PLAN_ERRORS,
    success: plan ? 'platformBilling.plans.saved' : 'platformBilling.plans.created',
    onSuccess: onClose,
  });

  const numField = (label: string, value: string, set: (v: string) => void, bad: boolean, badText: string, blankText: string, decimal = false) => (
    <TextField
      fullWidth size="small" label={label} value={value}
      onChange={(e) => set(e.target.value.replace(decimal ? /[^\d.]/g : /\D/g, '').slice(0, 15))}
      error={bad} helperText={bad ? badText : blankText}
      slotProps={{ htmlInput: { inputMode: decimal ? 'decimal' : 'numeric', dir: 'ltr', style: { fontVariantNumeric: 'tabular-nums' } } }}
    />
  );

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader title={plan ? t('platformBilling.plans.editTitle', { code: plan.code }) : t('platformBilling.plans.createTitle')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 5 }}>
              <TextField
                fullWidth required={!plan} disabled={Boolean(plan)} label={t('platformBilling.plans.code')} value={code}
                onChange={(e) => setCode(e.target.value.slice(0, 40))}
                error={!plan && code.trim() !== '' && !codeOk}
                helperText={plan ? undefined : !codeOk && code.trim() !== '' ? t('platformBilling.plans.codeInvalid') : t('platformBilling.plans.codeHint')}
                slotProps={{ htmlInput: { dir: 'ltr', style: { fontFamily: 'monospace' } } }}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 7 }}>
              <TextField
                fullWidth required label={t('platformBilling.plans.name')} value={name}
                onChange={(e) => setName(e.target.value.slice(0, BILLING_LIMITS.maxPlanNameLength))}
                error={name !== '' && !nameOk} helperText={name !== '' && !nameOk ? t('platformBilling.plans.nameRequired') : undefined}
                slotProps={{ htmlInput: { dir: 'auto' } }}
              />
            </Grid>
          </Grid>
          <Box>
            <FormControlLabel control={<Checkbox checked={isDefault} onChange={(e) => setIsDefault(e.target.checked)} />} label={t('platformBilling.plans.isDefault')} />
            <Typography variant="caption" sx={{ display: 'block', color: 'text.secondary' }}>{t('platformBilling.plans.defaultHint')}</Typography>
          </Box>
          <Typography variant="subtitle2">{t('platformBilling.plans.limits')}</Typography>
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.storageMb'), storage, setStorage, limits.storageQuotaBytes === undefined, t('platformBilling.plans.storageInvalid'), t('platformBilling.plans.blankDefault'), true)}
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.uploadsTenant'), upTenant, setUpTenant, limits.uploadsPerMinutePerTenant === undefined, t('platformBilling.plans.uploadsRange'), t('platformBilling.plans.blankDefault'))}
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.uploadsUser'), upUser, setUpUser, limits.uploadsPerMinutePerUser === undefined, t('platformBilling.plans.uploadsRange'), t('platformBilling.plans.blankDefault'))}
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.maxBranches'), branches, setBranches, limits.maxBranches === undefined, t('platformBilling.plans.nonNegativeInt'), t('platformBilling.plans.blankUnlimited'))}
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.maxActiveStaff'), staff, setStaff, limits.maxActiveStaff === undefined, t('platformBilling.plans.nonNegativeInt'), t('platformBilling.plans.blankUnlimited'))}
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              {numField(t('platformBilling.plans.maxBeds'), beds, setBeds, limits.maxBeds === undefined, t('platformBilling.plans.nonNegativeInt'), t('platformBilling.plans.blankUnlimited'))}
            </Grid>
          </Grid>
          {plan && <Alert severity="info">{t('platformBilling.plans.replaceHint')}</Alert>}
          <TextField
            multiline minRows={2} label={t('platformBilling.common.reasonOptional')} value={reason}
            onChange={(e) => setReason(e.target.value.slice(0, BILLING_LIMITS.maxReasonLength))}
            slotProps={{ htmlInput: { dir: 'auto' } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('platformBilling.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('platformBilling.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
