import { Alert, Box, Button, Typography } from '@mui/material';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { BILLING_ERRORS } from '@/shared/i18n/locales/modules/billing';
import {
  billingApi, billingKeys, type ChargeLineResponse, type EncounterType, type RunningBillGroup, type RunningBillResponse,
} from '../api/billingApi';

/** Desk roles of the backend `BillingDeskRead` policy (+ AccountingAccessGuard.IsDesk). */
const DESK_ROLES = ['TenantAdmin', 'Reception'];

/** Quantities are C# decimals: show up to 3 decimals, never a currency. */
function formatQuantity(n: number): string {
  return new Intl.NumberFormat('en-US', { maximumFractionDigits: 3 }).format(n);
}

/** i18n key describing a failed bill request (403 FORBIDDEN, MODULE_NOT_ENABLED, ...), or undefined for the generic text. */
function billErrorKey(e: unknown): string | undefined {
  if (!(e instanceof ApiError) || !e.code) return undefined;
  if (e.code === 'MODULE_NOT_ENABLED' || e.code === 'module_not_enabled') return 'ui.errors.moduleNotEnabled';
  return BILLING_ERRORS[e.code];
}

/**
 * Running bill of one encounter (`GET /billing/running-bills/{type}/{id}`,
 * desk only). Outpatient = booking id, Inpatient = admission id. A 404
 * `ENCOUNTER_NOT_FOUND` means nothing was charged or deposited yet, so it
 * is shown as an empty state, not as an error.
 * Balance (backend formula) = on account − deposits + deposit refunds:
 * positive = the patient owes it, negative = the patient has a credit.
 */
export function RunningBillPanel({ encounterType, encounterId }: { encounterType: EncounterType; encounterId: string }) {
  const { t } = useTranslation();
  const { role, hasModule } = useAccess();
  const isDesk = role !== null && DESK_ROLES.includes(role);
  // Every Accounting endpoint sits behind the HospitalBookings module gate (403 MODULE_NOT_ENABLED otherwise),
  // so an inpatient-only tenant must not even send the request.
  const moduleOn = hasModule('hospitalBookings');
  const q = useQuery({
    queryKey: billingKeys.runningBill(encounterType, encounterId),
    queryFn: async () => {
      try {
        return await billingApi.runningBill(encounterType, encounterId);
      } catch (e) {
        if (e instanceof ApiError && e.code === 'ENCOUNTER_NOT_FOUND') return null;
        throw e;
      }
    },
    enabled: isDesk && moduleOn && Boolean(encounterId),
  });

  if (!isDesk) return <Alert severity="info">{t('billing.bill.deskOnly')}</Alert>;
  if (!moduleOn) return <Alert severity="info">{t('ui.errors.moduleNotEnabled')}</Alert>;
  if (q.isPending) return <LoadingState />;
  if (q.isError) {
    const key = billErrorKey(q.error);
    return <ErrorState description={key ? t(key) : undefined} onRetry={() => void q.refetch()} minHeight={160} />;
  }
  if (q.data === null) {
    return (
      <EmptyState
        icon={<ReceiptLongOutlined />}
        title={t('billing.bill.emptyTitle')}
        description={t('billing.bill.emptyHint')}
        minHeight={180}
        action={<Button size="small" variant="outlined" startIcon={<RefreshOutlined />} onClick={() => void q.refetch()} disabled={q.isFetching}>{t('billing.bill.refresh')}</Button>}
      />
    );
  }
  return <BillView bill={q.data} fetching={q.isFetching} onRefresh={() => void q.refetch()} />;
}

/** Money without the currency (the currency is the readout unit). */
function amountText(n: number): string {
  return new Intl.NumberFormat('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 }).format(n);
}

function BillView({ bill, fetching, onRefresh }: { bill: RunningBillResponse; fetching: boolean; onRefresh: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const unit = language === 'ar' && bill.currency === 'EGP' ? 'ج.م.' : bill.currency;
  const owes = bill.balance > 0;
  const credit = bill.balance < 0;
  const balanceLabel = owes ? t('billing.bill.balanceDue') : credit ? t('billing.bill.balanceCredit') : t('billing.bill.balanceSettled');
  const stats: [string, number][] = [
    [t('billing.bill.chargesTotal'), bill.chargesTotal],
    [t('billing.bill.paidAtService'), bill.paidAtPointOfServiceTotal],
    [t('billing.bill.onAccount'), bill.onAccountTotal],
    [t('billing.bill.deposits'), bill.depositsTotal],
    [t('billing.bill.depositRefunds'), bill.depositRefundsTotal],
  ];

  return (
    <Box sx={{ opacity: fetching ? 0.7 : 1, transition: 'opacity 120ms', '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }} aria-busy={fetching}>
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', columnGap: 1.25, rowGap: 0.5, minHeight: 36, mb: 1.5 }}>
        <Typography component="h3" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4 }}>
          {t('billing.bill.title')} · {t(`billing.encounter.${bill.encounterType}`)}
        </Typography>
        <Button size="small" variant="outlined" startIcon={<RefreshOutlined />} onClick={onRefresh} disabled={fetching} sx={{ marginInlineStart: 'auto' }}>
          {t('billing.bill.refresh')}
        </Button>
      </Box>

      <ReadoutStrip aria-label={t('billing.bill.title')} columns={{ xs: 2, sm: 3, md: 3, lg: 6 }} testId="running-bill-balance">
        <Readout
          size="lg"
          label={balanceLabel}
          unit={unit}
          value={amountText(Math.abs(bill.balance))}
          caption={t('billing.bill.balanceFormula')}
          adornment={owes ? <StatusIndicator tone="warning" shape="diamond" /> : credit ? <StatusIndicator tone="success" shape="dot" /> : undefined}
        />
        {stats.map(([label, value]) => (
          <Readout key={label} size="sm" label={label} unit={unit} value={amountText(value)} />
        ))}
      </ReadoutStrip>

      {bill.unpricedCount > 0 && <Alert severity="warning" sx={{ mt: 2 }}>{t('billing.bill.unpricedWarning', { count: bill.unpricedCount })}</Alert>}
      {bill.voidedCount > 0 && <Alert severity="info" sx={{ mt: 2 }}>{t('billing.bill.voidedNote', { count: bill.voidedCount })}</Alert>}

      {bill.groups.length === 0 ? (
        <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mt: 2 }}>{t('billing.bill.noCharges')}</Typography>
      ) : (
        bill.groups.map((g) => <GroupView key={g.serviceType} group={g} currency={bill.currency} />)
      )}
    </Box>
  );
}

function GroupView({ group: g, currency }: { group: RunningBillGroup; currency: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  return (
    <Box component="section" sx={{ mt: 2.5 }}>
      <Box sx={{ display: 'flex', flexWrap: 'wrap', alignItems: 'baseline', columnGap: 2, rowGap: 0.5, pb: 0.75, borderBottom: 1, borderColor: 'divider' }}>
        <Typography component="h4" sx={{ fontSize: 14, fontWeight: 600, flex: 1, minWidth: 160 }}>
          {t(`billing.serviceType.${g.serviceType}`, { defaultValue: g.serviceType })}
        </Typography>
        <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('billing.bill.count')}: <Box component="span" dir="ltr" sx={numericSx}>{g.count}</Box>
        </Typography>
        <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('billing.bill.quantity')}: <Box component="span" dir="ltr" sx={numericSx}>{formatQuantity(g.quantity)}</Box>
        </Typography>
        <Typography component="span" sx={{ fontSize: 13.5, fontWeight: 600 }}>
          {t('billing.bill.groupTotal')}: <Box component="span" dir="ltr" sx={numericSx}>{formatMoney(g.total, currency, language)}</Box>
        </Typography>
      </Box>
      {!g.itemized || !g.lines ? (
        <Typography sx={{ fontSize: 13.5, color: 'text.secondary', py: 1.25, borderBottom: 1, borderColor: 'surface.line2' }}>{t('billing.bill.subtotalOnly')}</Typography>
      ) : (
        <ChargeLinesTable lines={g.lines} caption={t(`billing.serviceType.${g.serviceType}`, { defaultValue: g.serviceType })} />
      )}
    </Box>
  );
}

function ChargeLinesTable({ lines, caption }: { lines: ChargeLineResponse[]; caption: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const struck = (l: ChargeLineResponse) => (l.status === 'Voided' ? { textDecoration: 'line-through', color: 'text.disabled' } : {});
  const cols: Column<ChargeLineResponse>[] = [
    {
      id: 'item', header: t('billing.bill.item'),
      render: (l) => (
        <Box sx={{ minWidth: 160 }} data-testid={`charge-line-${l.chargeItemId}`}>
          <Box dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere', ...struck(l) }}>
            {l.description ?? t(`billing.serviceType.${l.serviceType}`, { defaultValue: l.serviceType })}
          </Box>
          <Box sx={{ fontSize: 12.5, color: 'text.secondary' }}>
            {l.serviceCode && <Box component="span" dir="ltr" sx={{ ...numericSx, unicodeBidi: 'isolate', marginInlineEnd: 1 }}>{l.serviceCode}</Box>}
            <Box component="span" sx={numericSx}>{formatDateTime(l.renderedAtUtc, language)}</Box>
          </Box>
        </Box>
      ),
    },
    { id: 'qty', header: t('billing.bill.quantity'), numeric: true, nowrap: true, render: (l) => <Box component="span" dir="ltr" sx={struck(l)}>{formatQuantity(l.quantity)}</Box> },
    {
      id: 'unit', header: t('billing.bill.unitPrice'), numeric: true, nowrap: true,
      render: (l) => (
        <>
          <Box component="span" dir="ltr" sx={struck(l)}>{formatMoney(l.unitPrice, l.currency, language)}</Box>
          {l.listUnitPrice !== null && l.listUnitPrice !== l.unitPrice && (
            <Box sx={{ fontSize: 12, color: 'text.secondary' }}>
              {t('billing.bill.listPrice')}: <span dir="ltr">{formatMoney(l.listUnitPrice, l.currency, language)}</span>
            </Box>
          )}
        </>
      ),
    },
    { id: 'amount', header: t('billing.bill.amount'), numeric: true, nowrap: true, render: (l) => <Box component="span" dir="ltr" sx={{ fontWeight: 600, ...struck(l) }}>{formatMoney(l.amount, l.currency, language)}</Box> },
    {
      id: 'source', header: t('billing.bill.priceSource'), nowrap: true,
      render: (l) => (!l.priceSource ? '—' : l.priceSource === 'Unpriced' && l.status !== 'Voided'
        ? <StatusBadge tone="warning" indicator="diamond" label={t('billing.priceSource.Unpriced')} />
        : t(`billing.priceSource.${l.priceSource}`, { defaultValue: l.priceSource })),
    },
    { id: 'method', header: t('billing.bill.paymentMethod'), nowrap: true, render: (l) => t(`billing.bill.method.${l.paymentMethod}`, { defaultValue: l.paymentMethod }) },
    { id: 'settlement', header: t('billing.bill.settlement'), nowrap: true, render: (l) => t(`billing.settlement.${l.settlementStatus}`, { defaultValue: l.settlementStatus }) },
    { id: 'status', header: t('billing.common.status'), nowrap: true, render: (l) => <ChargeStatusCell line={l} /> },
  ];
  return <DataTable columns={cols} rows={lines} getRowId={(l) => l.chargeItemId} caption={caption} />;
}

/** Status badge + (for voided lines) the void reason and time. Shared with the patient charges page. */
export function ChargeStatusCell({ line: l }: { line: ChargeLineResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  if (l.status !== 'Voided') return <StatusBadge tone="success" indicator="dot" label={t('billing.chargeStatus.Active')} />;
  return (
    <Box>
      <StatusBadge tone="neutral" indicator="ring" label={t('billing.chargeStatus.Voided')} />
      {(l.voidReasonCode || l.voidedAtUtc) && (
        <Typography component="div" sx={{ mt: 0.25, fontSize: 12, color: 'text.secondary' }}>
          {[l.voidReasonCode ? t(`billing.voidReason.${l.voidReasonCode}`, { defaultValue: l.voidReasonCode }) : null, l.voidedAtUtc ? formatDateTime(l.voidedAtUtc, language) : null]
            .filter(Boolean)
            .join(' · ')}
        </Typography>
      )}
    </Box>
  );
}
