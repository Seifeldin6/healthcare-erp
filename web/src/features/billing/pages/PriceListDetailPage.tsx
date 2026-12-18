import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, InputAdornment, Stack, TextField, Tooltip, Typography,
} from '@mui/material';
import ArchiveOutlined from '@mui/icons-material/ArchiveOutlined';
import HistoryOutlined from '@mui/icons-material/HistoryOutlined';
import SellOutlined from '@mui/icons-material/SellOutlined';
import StarOutlined from '@mui/icons-material/StarOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney, shortId } from '@/shared/utils/format';
import { numericSx, readoutSx } from '@/shared/theme/theme';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useBranches } from '@/features/session/hooks/useBranches';
import { BILLING_ERRORS } from '@/shared/i18n/locales/modules/billing';
import {
  billingApi, billingKeys,
  type BillableServiceResponse, type BillingUnit, type ChargeableServiceType, type PriceListItemResponse, type PriceListResponse,
} from '../api/billingApi';
import { Code, Section, useAllPayers } from '../components/billingUi';

const LIST_PATH = '/app/billing/price-lists';
const MAX_PRICE = 10_000_000;
/** Backend SetPriceRequestValidator: 0..10,000,000, at most 2 decimals. */
const PRICE_PATTERN = /^\d{1,8}(\.\d{1,2})?$/;

/** A service row that can be priced: either a current item of the list or a catalog service without a price yet. */
interface PriceTarget {
  serviceId: string; code: string; name: string; serviceType: ChargeableServiceType; unit: BillingUnit;
  currentPrice: number | null; currentItemId: string | null;
}

const money = { ...numericSx, whiteSpace: 'nowrap' } as const;

/** Client-side filter over fully loaded rows (code or name contains the text). */
function matchesSearch(needle: string, code: string, name: string): boolean {
  return !needle || code.toLowerCase().includes(needle) || name.toLowerCase().includes(needle);
}

/** Arabic-Indic / Persian digits and the Arabic decimal separator → ASCII, so an Arabic keyboard can type prices. */
function toAsciiNumber(value: string): string {
  return value
    .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/[\u06F0-\u06F9]/g, (d) => String(d.charCodeAt(0) - 0x06F0))
    .replace(/[\u066B,]/g, '.');
}

/** `YYYY-MM-DDTHH:mm` (datetime-local, device zone) → ISO instant, or undefined when empty/invalid. */
function localToIso(value: string): string | undefined {
  if (!value) return undefined;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? undefined : d.toISOString();
}

/**
 * One price list: its scope, the prices valid now (or at a chosen instant),
 * the active catalog services it does not price yet, and — for the tenant
 * admin — setting prices, price history, make-default and archive.
 */
export function PriceListDetailPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams<{ id: string }>();
  const language = useUiStore((s) => s.language);
  const { role, isReadOnly, profile } = useAccess();
  const isAdmin = role === 'TenantAdmin';
  const readOnly = isReadOnly?.('hospitalBookings') ?? false;
  const branches = useBranches();
  // The "as of" instant and the search text live in the URL, so a past view can be shared or reloaded.
  const f = useUrlFilters({ at: '', q: '' });
  const atInput = f.filters.at;
  const at = localToIso(atInput);
  const isNow = at === undefined;
  const search = f.filters.q;
  const [pricing, setPricing] = useState<PriceTarget | null>(null);
  const [history, setHistory] = useState<PriceTarget | null>(null);
  const [confirmDefault, setConfirmDefault] = useState(false);
  const [archiving, setArchiving] = useState(false);

  const q = useQuery({
    queryKey: billingKeys.priceList(id, at),
    queryFn: () => billingApi.getPriceList(id, at),
    enabled: Boolean(id),
    // Keep the page (and the "as of" picker) on screen while another instant of the SAME list loads.
    placeholderData: (prev) => (prev?.priceList.id === id ? prev : undefined),
  });
  const payerQ = useAllPayers(Boolean(q.data?.priceList.payerId));
  // Active catalog, all pages — to find the services this list does not price yet.
  const servicesQ = useQuery({
    queryKey: billingKeys.services({ activeOnly: true, all: true }),
    queryFn: async () => {
      const out: BillableServiceResponse[] = [];
      for (let pageNumber = 1; ; pageNumber += 1) {
        const page = await billingApi.listServices({ pageNumber, pageSize: 100, activeOnly: true });
        out.push(...(page.items ?? []));
        if (pageNumber >= page.totalPages) break;
      }
      return out;
    },
    staleTime: 60_000,
  });

  const makeDefault = useApiMutation({
    mutationFn: () => billingApi.makeDefault(id),
    // The previous default of the same scope loses its flag too, so every cached list detail may be stale.
    invalidate: [['billing', 'price-list'], ['billing', 'price-lists'], ['billing', 'quote']],
    errorCodes: BILLING_ERRORS, success: 'billing.priceLists.madeDefault', onSuccess: () => setConfirmDefault(false),
  });
  const archive = useApiMutation({
    mutationFn: (reason: string) => billingApi.archivePriceList(id, reason),
    invalidate: [['billing', 'price-list', id], ['billing', 'price-lists'], ['billing', 'quote']],
    errorCodes: BILLING_ERRORS, success: 'billing.priceLists.archived', onSuccess: () => setArchiving(false),
  });

  const activeIds = useMemo(() => (servicesQ.data ? new Set(servicesQ.data.map((s) => s.id)) : null), [servicesQ.data]);
  const needle = search.trim().toLowerCase();
  const items = useMemo(
    () => (q.data?.items ?? []).filter((i) => matchesSearch(needle, i.code, i.name)),
    [q.data, needle],
  );
  const unpriced = useMemo(() => {
    if (!servicesQ.data || !q.data) return [];
    const priced = new Set(q.data.items.map((i) => i.billableServiceId));
    return servicesQ.data.filter((s) => !priced.has(s.id) && matchesSearch(needle, s.code, s.name));
  }, [servicesQ.data, q.data, needle]);

  if (q.isPending) return <LoadingState />;
  if (q.isError) {
    // PRICE_LIST_NOT_FOUND, or a malformed id that the `{priceListId:guid}` route constraint never matches.
    const notFound = q.error instanceof ApiError && (q.error.code === 'PRICE_LIST_NOT_FOUND' || q.error.status === 404);
    return (
      <Box>
        <PageHeader title={t('billing.priceLists.title')} back={{ to: LIST_PATH, label: t('billing.priceLists.backToLists') }} />
        {notFound
          ? <ErrorState title={t('billing.errors.PRICE_LIST_NOT_FOUND')} description={t('uiBilling.detail.notFoundHint')} />
          : <ErrorState onRetry={() => void q.refetch()} />}
      </Box>
    );
  }

  const list: PriceListResponse = q.data.priceList;
  const archived = list.status === 'Archived';
  const canWrite = isAdmin && !readOnly && !archived;
  // Prices are set from now: only on the current view, and not while another instant is still loading.
  const canPrice = canWrite && isNow && !q.isPlaceholderData;
  const currency = list.currency;
  const payerName = list.payerId ? payerQ.data?.find((p) => p.id === list.payerId)?.name ?? shortId(list.payerId) : null;
  const branchName = list.branchId ? branches.data?.find((b) => b.id === list.branchId)?.name ?? shortId(list.branchId) : t('billing.priceLists.allBranches');

  const itemTarget = (i: PriceListItemResponse): PriceTarget => ({
    serviceId: i.billableServiceId, code: i.code, name: i.name, serviceType: i.serviceType, unit: i.unit, currentPrice: i.unitPrice, currentItemId: i.id,
  });
  const serviceTarget = (s: BillableServiceResponse): PriceTarget => ({
    serviceId: s.id, code: s.code, name: s.name, serviceType: s.serviceType, unit: s.unit, currentPrice: null, currentItemId: null,
  });

  const itemCols: Column<PriceListItemResponse>[] = [
    { id: 'code', header: t('billing.common.code'), nowrap: true, render: (i) => <Code strong>{i.code}</Code> },
    {
      id: 'name', header: t('billing.common.name'),
      render: (i) => (
        <Box sx={{ minWidth: 0 }}>
          <Box dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{i.name}</Box>
          {activeIds && !activeIds.has(i.billableServiceId) && (
            <Box sx={{ mt: 0.5 }}><StatusBadge tone="warning" indicator="diamond" label={t('billing.priceLists.serviceInactive')} /></Box>
          )}
        </Box>
      ),
    },
    { id: 'type', header: t('billing.priceLists.serviceType'), render: (i) => t(`billing.serviceType.${i.serviceType}`, { defaultValue: i.serviceType }) },
    { id: 'unit', header: t('billing.priceLists.unit'), render: (i) => t(`billing.unit.${i.unit}`, { defaultValue: i.unit }) },
    {
      id: 'price', header: t('billing.priceLists.price'), numeric: true, nowrap: true,
      render: (i) => <Box component="span" dir="ltr" sx={{ ...money, fontWeight: 600 }}>{formatMoney(i.unitPrice, currency, language)}</Box>,
    },
    { id: 'from', header: t('billing.priceLists.validFrom'), nowrap: true, render: (i) => <Box component="span" sx={numericSx}>{formatDateTime(i.validFromUtc, language)}</Box> },
    {
      id: 'reason', header: t('billing.priceLists.changeReason'),
      render: (i) => (i.changeReason ? <Box component="span" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>{i.changeReason}</Box> : '—'),
    },
    ...(isAdmin ? [{
      id: 'act', header: t('uiBilling.actions'), align: 'end' as const,
      render: (i: PriceListItemResponse) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          {canPrice && (!activeIds || activeIds.has(i.billableServiceId)) && (
            <Button size="small" startIcon={<SellOutlined />} aria-label={t('uiBilling.detail.setPriceFor', { code: i.code })} onClick={() => setPricing(itemTarget(i))}>{t('billing.priceLists.setPrice')}</Button>
          )}
          <Button size="small" startIcon={<HistoryOutlined />} aria-label={t('uiBilling.detail.historyFor', { code: i.code })} onClick={() => setHistory(itemTarget(i))}>{t('billing.priceLists.history')}</Button>
        </Stack>
      ),
    }] : []),
  ];

  const unpricedCols: Column<BillableServiceResponse>[] = [
    { id: 'code', header: t('billing.common.code'), nowrap: true, render: (s) => <Code strong>{s.code}</Code> },
    { id: 'name', header: t('billing.common.name'), render: (s) => <Box component="span" dir="auto" sx={{ overflowWrap: 'anywhere' }}>{s.name}</Box> },
    { id: 'type', header: t('billing.priceLists.serviceType'), render: (s) => t(`billing.serviceType.${s.serviceType}`, { defaultValue: s.serviceType }) },
    { id: 'unit', header: t('billing.priceLists.unit'), render: (s) => t(`billing.unit.${s.unit}`, { defaultValue: s.unit }) },
    ...(isAdmin ? [{
      id: 'act', header: t('uiBilling.actions'), align: 'end' as const,
      render: (s: BillableServiceResponse) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          {canPrice && <Button size="small" startIcon={<SellOutlined />} aria-label={t('uiBilling.detail.setPriceFor', { code: s.code })} onClick={() => setPricing(serviceTarget(s))}>{t('billing.priceLists.setPrice')}</Button>}
          <Button size="small" startIcon={<HistoryOutlined />} aria-label={t('uiBilling.detail.historyFor', { code: s.code })} onClick={() => setHistory(serviceTarget(s))}>{t('billing.priceLists.history')}</Button>
        </Stack>
      ),
    }] : []),
  ];

  const meta: PageHeaderMetaItem[] = [
    { id: 'kind', label: t('billing.priceLists.kind'), value: t(`billing.kind.${list.kind}`), emphasis: true },
    ...(list.kind === 'Payer' ? [{ id: 'payer', label: t('billing.priceLists.payer'), value: <span dir="auto">{payerName}</span> }] : []),
    { id: 'branch', label: t('billing.priceLists.branch'), value: <span dir="auto">{branchName}</span> },
    { id: 'currency', label: t('billing.priceLists.currency'), value: <Code>{currency}</Code> },
    { id: 'items', label: t('billing.priceLists.items'), value: <Box component="span" sx={numericSx}>{q.data.items.length}</Box> },
    { id: 'created', label: t('billing.priceLists.createdAt'), value: <Box component="span" sx={numericSx}>{formatDateTime(list.createdAt, language)}</Box> },
    ...(list.archivedAtUtc ? [{ id: 'archived', label: t('billing.priceLists.archivedAt'), value: <Box component="span" sx={numericSx}>{formatDateTime(list.archivedAtUtc, language)}</Box> }] : []),
  ];
  const filtered = Boolean(needle);

  return (
    <Box>
      <PageHeader
        title={<span dir="auto">{list.name}</span>}
        subtitle={t('billing.priceLists.detailSubtitle')}
        back={{ to: LIST_PATH, label: t('billing.priceLists.backToLists') }}
        titleAdornment={(
          <Stack direction="row" spacing={1} sx={{ flexWrap: 'wrap', rowGap: 1 }}>
            <StatusBadge tone={archived ? 'neutral' : 'success'} indicator={archived ? 'ring' : 'dot'} label={t(`billing.listStatus.${list.status}`)} />
            {list.isDefault && <StatusBadge tone="info" indicator="diamond" label={t('billing.priceLists.default')} />}
          </Stack>
        )}
        meta={meta}
        actions={isAdmin && !archived ? (
          <>
            {!list.isDefault && (
              <Button variant="contained" startIcon={<StarOutlined />} disabled={!canWrite} onClick={() => setConfirmDefault(true)}>
                {t('billing.priceLists.makeDefault')}
              </Button>
            )}
            <Tooltip title={list.isDefault ? t('billing.priceLists.archiveBlocked') : ''}>
              <span>
                <Button variant="outlined" color="error" startIcon={<ArchiveOutlined />} disabled={!canWrite || list.isDefault} onClick={() => setArchiving(true)}>
                  {t('billing.priceLists.archive')}
                </Button>
              </span>
            </Tooltip>
          </>
        ) : undefined} />
      {isAdmin && readOnly && <Alert severity="warning" sx={{ mb: 2 }}>{t('billing.priceLists.readOnly')}</Alert>}
      {archived && <Alert severity="info" sx={{ mb: 2 }}>{t('billing.priceLists.archivedNotice')}</Alert>}
      {isAdmin && !archived && list.isDefault && <Alert severity="info" sx={{ mb: 2 }}>{t('billing.priceLists.archiveBlocked')}</Alert>}
      {!archived && !list.isDefault && <Alert severity="info" sx={{ mb: 2 }}>{t('billing.priceLists.notDefaultNotice')}</Alert>}

      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={f.clear} canClear={f.activeCount > 0}>
        <TextField size="small" type="datetime-local" name="at" label={t('billing.priceLists.asOf')} value={atInput} onChange={(e) => f.setFilter('at', e.target.value)}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} sx={{ minWidth: 240 }} />
        {!isNow && <Button size="small" variant="outlined" onClick={() => f.setFilter('at', '')}>{t('billing.priceLists.backToNow')}</Button>}
        <TextField size="small" type="search" name="q" autoComplete="off" label={t('billing.common.search')} placeholder={t('uiBilling.detail.searchHint')} value={search}
          onChange={(e) => f.setFilter('q', e.target.value.slice(0, 100))} sx={{ minWidth: 220 }} />
        <Typography sx={{ fontSize: 12.5, color: 'text.secondary', flex: 1, minWidth: 180 }}>
          {t('billing.priceLists.validAt', { at: formatDateTime(q.data.atUtc, language) })}
        </Typography>
      </FilterBar>
      {!isNow && isAdmin && !archived && <Alert severity="info" sx={{ mb: 2 }}>{t('billing.priceLists.pastViewHint')}</Alert>}

      <Section id="price-items" title={t('billing.priceLists.items')}
        note={<Box component="span" sx={numericSx}>{t('uiBilling.detail.itemCount', { count: items.length })}</Box>}>
        <DataTable columns={itemCols} rows={items} getRowId={(i) => i.id} fetching={q.isFetching} caption={t('billing.priceLists.items')}
          emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('billing.priceLists.itemsEmpty')}
          emptyDescription={filtered ? t('uiCommon.emptyFiltered') : canPrice ? t('uiBilling.detail.itemsEmptyHint') : undefined}
          emptyAction={filtered ? <Button variant="outlined" size="small" onClick={() => f.setFilter('q', '')}>{t('uiBilling.detail.clearSearch')}</Button> : undefined} />
      </Section>

      <Section id="price-unpriced" title={t('billing.priceLists.unpricedTitle')} note={t('billing.priceLists.unpricedHint')}>
        <DataTable columns={unpricedCols} rows={servicesQ.data ? unpriced : undefined} getRowId={(s) => s.id} loading={servicesQ.isPending}
          fetching={servicesQ.isFetching} error={servicesQ.isError} onRetry={() => void servicesQ.refetch()} caption={t('billing.priceLists.unpricedTitle')}
          emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('billing.priceLists.unpricedEmpty')}
          emptyDescription={filtered ? t('uiCommon.emptyFiltered') : undefined} />
      </Section>

      {pricing && <SetPriceDialog listId={id} target={pricing} currency={currency} onClose={() => setPricing(null)} />}
      {history && <HistoryDialog listId={id} target={history} currency={currency} currentUserId={profile?.userId ?? null} onClose={() => setHistory(null)} />}
      <ConfirmDialog open={confirmDefault} title={t('billing.priceLists.makeDefault')} message={t('billing.priceLists.makeDefaultConfirm')}
        confirmLabel={t('billing.priceLists.makeDefault')} loading={makeDefault.isPending} onConfirm={() => makeDefault.mutate()} onClose={() => setConfirmDefault(false)} />
      <ReasonDialog open={archiving} title={t('billing.priceLists.archiveTitle')} label={t('billing.common.reason')} hint={t('billing.priceLists.archiveHint')}
        confirmLabel={t('billing.priceLists.archive')} destructive loading={archive.isPending} maxLength={1000}
        onConfirm={(reason) => archive.mutate(reason)} onClose={() => setArchiving(false)} />
    </Box>
  );
}

function SetPriceDialog({ listId, target, currency, onClose }: { listId: string; target: PriceTarget; currency: string; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [price, setPrice] = useState(target.currentPrice === null ? '' : String(target.currentPrice));
  const [reason, setReason] = useState('');
  const trimmed = price.trim();
  const n = Number(trimmed);
  const valid = PRICE_PATTERN.test(trimmed) && Number.isFinite(n) && n >= 0 && n <= MAX_PRICE;
  const same = valid && target.currentPrice !== null && n === target.currentPrice;
  const save = useApiMutation({
    mutationFn: () => billingApi.setPrice(listId, target.serviceId, n, reason.trim() || null),
    invalidate: [['billing', 'price-list', listId], ['billing', 'price-history', listId], ['billing', 'quote']],
    errorCodes: BILLING_ERRORS,
    // The backend answers 200 with the unchanged current row when the price is the same.
    success: (r) => t(target.currentItemId && r.id === target.currentItemId ? 'billing.priceLists.priceUnchanged' : 'billing.priceLists.priceSaved'),
    onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('billing.priceLists.setPrice')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Box>
            <Typography dir="auto" sx={{ fontSize: 15, fontWeight: 600, overflowWrap: 'anywhere' }}>{target.name}</Typography>
            <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>
              <Code>{target.code}</Code> · {t(`billing.serviceType.${target.serviceType}`, { defaultValue: target.serviceType })} · {t(`billing.unit.${target.unit}`, { defaultValue: target.unit })}
            </Typography>
          </Box>
          <Box sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'baseline', gap: 2, py: 1, borderTop: 1, borderBottom: 1, borderColor: 'divider' }}>
            <Typography sx={{ fontSize: 13.5, color: 'text.secondary' }}>{t('billing.priceLists.currentPrice')}</Typography>
            <Box component="span" dir="ltr" sx={{ ...readoutSx, fontSize: 22, whiteSpace: 'nowrap' }}>
              {target.currentPrice === null ? t('billing.priceLists.noPrice') : formatMoney(target.currentPrice, currency, language)}
            </Box>
          </Box>
          <TextField required autoFocus name="unitPrice" autoComplete="off" label={t('billing.priceLists.newPrice')} value={price} onChange={(e) => setPrice(toAsciiNumber(e.target.value).slice(0, 12))}
            error={trimmed !== '' && !valid} helperText={trimmed !== '' && !valid ? t('billing.errors.INVALID_AMOUNT') : t('billing.priceLists.priceHint')}
            slotProps={{
              htmlInput: { dir: 'ltr', inputMode: 'decimal', style: { fontVariantNumeric: 'tabular-nums' } },
              input: { endAdornment: <InputAdornment position="end"><Code>{currency}</Code></InputAdornment> },
            }} />
          {same && <Alert severity="info">{t('billing.priceLists.samePrice')}</Alert>}
          <TextField multiline minRows={2} label={t('billing.priceLists.changeReason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))}
            helperText={t('billing.priceLists.reasonOptional')} slotProps={{ htmlInput: { dir: 'auto' } }} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>{t('billing.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || same || save.isPending} onClick={() => save.mutate()}>{t('billing.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function HistoryDialog({ listId, target, currency, currentUserId, onClose }: {
  listId: string; target: PriceTarget; currency: string; currentUserId: string | null; onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useQuery({ queryKey: billingKeys.priceHistory(listId, target.serviceId), queryFn: () => billingApi.priceHistory(listId, target.serviceId) });
  const cols: Column<PriceListItemResponse>[] = [
    {
      id: 'price', header: t('billing.priceLists.price'), numeric: true, nowrap: true,
      render: (i) => <Box component="span" dir="ltr" sx={{ ...money, fontWeight: 600 }}>{formatMoney(i.unitPrice, currency, language)}</Box>,
    },
    { id: 'from', header: t('billing.priceLists.validFrom'), nowrap: true, render: (i) => <Box component="span" sx={numericSx}>{formatDateTime(i.validFromUtc, language)}</Box> },
    {
      id: 'to', header: t('billing.priceLists.validTo'), nowrap: true,
      render: (i) => (i.validToUtc
        ? <Box component="span" sx={numericSx}>{formatDateTime(i.validToUtc, language)}</Box>
        : <StatusBadge tone="success" indicator="dot" label={t('billing.priceLists.current')} />),
    },
    {
      id: 'by', header: t('billing.priceLists.changedBy'), nowrap: true,
      render: (i) => (i.changedByUserId === currentUserId ? t('billing.priceLists.you') : <Code>{shortId(i.changedByUserId)}</Code>),
    },
    {
      id: 'reason', header: t('billing.priceLists.changeReason'),
      render: (i) => (i.changeReason ? <Box component="span" dir="auto" sx={{ fontSize: 12.5 }}>{i.changeReason}</Box> : '—'),
    },
  ];
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <DialogTitle>
        {t('billing.priceLists.historyTitle')}
        <Typography component="div" sx={{ fontSize: 13.5, color: 'text.secondary' }}>
          <Code>{target.code}</Code> · <span dir="auto">{target.name}</span>
        </Typography>
      </DialogTitle>
      <DialogContent>
        <DataTable columns={cols} rows={q.data} getRowId={(i) => i.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
          onRetry={() => void q.refetch()} emptyTitle={t('billing.priceLists.historyEmpty')} />
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose}>{t('billing.common.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
