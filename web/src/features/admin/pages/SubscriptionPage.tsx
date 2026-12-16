import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Collapse, Grid, IconButton, Skeleton, Stack, Table, TableBody, TableCell,
  TableContainer, TableHead, TableRow, Tooltip, Typography,
} from '@mui/material';
import KeyboardArrowDown from '@mui/icons-material/KeyboardArrowDown';
import KeyboardArrowUp from '@mui/icons-material/KeyboardArrowUp';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { EmptyState } from '@/shared/components/EmptyState';
import { numericAlignSx, numericSx, tokens } from '@/shared/theme/theme';
import { SurfaceSection } from '../components/SurfaceSection';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import { ErrorState } from '@/shared/components/ErrorState';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import type { Language, StatusTone } from '@/shared/types/common';
import type { TFunction } from 'i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { isTenantAdminRole } from '@/features/access-control/policy';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import {
  tenantAdminApi, tenantAdminKeys, type SubscriptionModuleResponse, type SubscriptionPaymentResponse, type TenantSubscriptionResponse,
} from '../api/tenantAdminApi';

/** Module / summary state (SubscriptionModuleState and SubscriptionStatus share these names). */
const STATE_TONE: Record<string, StatusTone> = {
  Active: 'success', Pending: 'info', PastDue: 'warning', Expired: 'error', Suspended: 'error', Removed: 'neutral',
};
/** ModuleAccess. */
const ACCESS_TONE: Record<string, StatusTone> = { Enabled: 'success', ReadOnly: 'warning', NotEnabled: 'neutral' };
/** Shape per state, so a state never reads by colour alone. */
const STATE_SHAPE: Record<string, IndicatorShape> = {
  Active: 'dot', Pending: 'ring', PastDue: 'diamond', Expired: 'dot', Suspended: 'dot', Removed: 'square',
};
const ACCESS_SHAPE: Record<string, IndicatorShape> = { Enabled: 'dot', ReadOnly: 'diamond', NotEnabled: 'square' };

/**
 * The tenant's own subscription (TenantAdmin, read-only): plan and status,
 * per-module access and paid-through dates, and the payments the platform
 * recorded (GET /api/tenant/subscription and /api/tenant/subscription/payments).
 * The faceplate carries the plan's identity (plan, paid through, grace days,
 * module count); the work surface holds the modules and payments sections.
 */
export function SubscriptionPage() {
  const { t } = useTranslation();
  const { role } = useAccess();
  const allowed = isTenantAdminRole(role);
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);

  const sub = useQuery({ queryKey: tenantAdminKeys.subscription, queryFn: tenantAdminApi.getSubscription, enabled: allowed });
  const payments = useQuery({
    queryKey: tenantAdminKeys.subscriptionPayments(page), queryFn: () => tenantAdminApi.subscriptionPayments(page),
    placeholderData: keepPreviousData, enabled: allowed,
  });

  const data = allowed ? sub.data : undefined;
  const meta: PageHeaderMetaItem[] | undefined = data
    ? [
      {
        id: 'plan',
        label: t('tenantAdmin.subscription.plan'),
        emphasis: true,
        value: (
          <Box component="span" sx={{ display: 'inline-flex', alignItems: 'baseline', gap: 1, flexWrap: 'wrap' }}>
            <span dir="auto">{data.plan.name}</span>
            <Box component="span" dir="ltr" sx={{ ...numericSx, fontSize: 12.5, fontWeight: 400, color: 'text.secondary' }}>{data.plan.code}</Box>
          </Box>
        ),
      },
      { id: 'paid', label: t('tenantAdmin.subscription.paidThrough'), value: <Box component="span" dir="ltr" sx={numericSx}>{formatDate(data.earliestPaidThroughUtc, language)}</Box> },
      { id: 'grace', label: t('tenantAdmin.subscription.graceDays'), value: <Box component="span" sx={numericSx}>{data.graceDays}</Box> },
      { id: 'modules', label: t('tenantAdmin.subscription.modules'), value: <Box component="span" sx={numericSx}>{data.modules.filter((m) => m.state !== 'Removed').length}</Box> },
    ]
    : undefined;

  const header = (
    <PageHeader
      title={t('tenantAdmin.subscription.title')}
      subtitle={data ? <span dir="auto">{data.tenantName}</span> : t('tenantAdmin.subscription.subtitle')}
      titleAdornment={data ? <StatusBadge tone={STATE_TONE[data.status] ?? 'neutral'} indicator={STATE_SHAPE[data.status] ?? 'dot'} label={stateLabel(t, data.status)} /> : undefined}
      meta={meta}
    />
  );
  if (!allowed) {
    return <Box>{header}<Alert severity="warning">{t('ui.errors.forbidden')}</Alert></Box>;
  }

  return (
    <Box>
      {header}
      {sub.data?.isSuspended && <Alert severity="error" variant="outlined" sx={{ mb: tokens.sectionGap }}>{t('tenantAdmin.subscription.suspended')}</Alert>}
      <Box>
        {sub.isPending ? (
          <SurfaceSection title={t('tenantAdmin.subscription.modules')}>
            <Stack spacing={1}>{[0, 1, 2].map((i) => <Skeleton key={i} variant="rounded" height={44} />)}</Stack>
          </SurfaceSection>
        ) : sub.isError ? (
          <SurfaceSection title={t('tenantAdmin.subscription.modules')}>
            <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
              <ErrorState description={apiErrorMessage(sub.error, t, TENANT_ADMIN_ERRORS)} onRetry={() => void sub.refetch()} minHeight={200} />
            </Box>
          </SurfaceSection>
        ) : (
          <ModulesSection data={sub.data} language={language} fetching={sub.isFetching} />
        )}

        <SurfaceSection title={t('tenantAdmin.subscription.payments')}>
          <PaymentsList
            rows={payments.data?.items ?? undefined} loading={payments.isPending} fetching={payments.isFetching}
            error={payments.isError ? apiErrorMessage(payments.error, t, TENANT_ADMIN_ERRORS) : null}
            onRetry={() => void payments.refetch()} language={language}
          />
          {payments.data && payments.data.totalPages > 1 && (
            <Box sx={{ mt: 1.5 }}>
              <Pager pageNumber={payments.data.pageNumber} totalPages={payments.data.totalPages} totalCount={payments.data.totalCount}
                disabled={payments.isFetching} onChange={setPage} />
            </Box>
          )}
        </SurfaceSection>
      </Box>
    </Box>
  );
}

function stateLabel(t: TFunction, state: string): string {
  return t(`tenantAdmin.subscription.state_${state}`, { defaultValue: state });
}

function ModulesSection({ data, language, fetching }: { data: TenantSubscriptionResponse; language: Language; fetching: boolean }) {
  const { t } = useTranslation();
  const moduleName = (m: SubscriptionModuleResponse) => t(`tenantAdmin.subscription.mod_${m.module}`, { defaultValue: m.module });
  const accessBadge = (m: SubscriptionModuleResponse) => (
    <StatusBadge tone={ACCESS_TONE[m.access] ?? 'neutral'} indicator={ACCESS_SHAPE[m.access] ?? 'dot'} label={t(`tenantAdmin.subscription.access_${m.access}`, { defaultValue: m.access })} />
  );
  const paidThrough = (m: SubscriptionModuleResponse) => (m.isLegacyOpenEnded
    ? <StatusBadge tone="info" indicator="ring" label={t('tenantAdmin.subscription.openEnded')} />
    : <Box component="span" dir="ltr" sx={numericSx}>{formatDate(m.paidThroughUtc, language)}</Box>);
  const period = (m: SubscriptionModuleResponse) => (m.billingPeriod ? t(`tenantAdmin.subscription.period_${m.billingPeriod}`, { defaultValue: m.billingPeriod }) : '—');
  const price = (m: SubscriptionModuleResponse) => (
    <Box>
      <Box component="span" dir="ltr" sx={{ ...numericSx, fontWeight: 600 }}>{formatMoney(m.agreedPrice, data.currency, language)}</Box>
      {m.listPrice !== null && m.agreedPrice !== null && m.listPrice !== m.agreedPrice && (
        <Typography variant="caption" sx={{ display: 'block', color: 'text.secondary' }}>
          {t('tenantAdmin.subscription.listPrice')}: <Box component="span" dir="ltr" sx={numericSx}>{formatMoney(m.listPrice, data.currency, language)}</Box>
        </Typography>
      )}
    </Box>
  );

  const cols: Column<SubscriptionModuleResponse>[] = [
    { id: 'module', header: t('tenantAdmin.subscription.module'), render: (m) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{moduleName(m)}</Typography> },
    { id: 'state', header: t('tenantAdmin.subscription.state'), render: (m) => <StatusBadge tone={STATE_TONE[m.state] ?? 'neutral'} indicator={STATE_SHAPE[m.state] ?? 'dot'} label={stateLabel(t, m.state)} /> },
    { id: 'access', header: t('tenantAdmin.subscription.access'), render: accessBadge },
    { id: 'period', header: t('tenantAdmin.subscription.period'), render: period },
    { id: 'price', header: t('tenantAdmin.subscription.price'), nowrap: true, numeric: true, render: price },
    { id: 'paid', header: t('tenantAdmin.subscription.paidThrough'), nowrap: true, render: paidThrough },
    { id: 'grace', header: t('tenantAdmin.subscription.graceEnds'), nowrap: true, render: (m) => (m.isLegacyOpenEnded ? '—' : <Box component="span" dir="ltr" sx={numericSx}>{formatDate(m.graceEndsAtUtc, language)}</Box>) },
  ];

  return (
    <SurfaceSection title={t('tenantAdmin.subscription.modules')}>
      <DataTable columns={cols} rows={data.modules} getRowId={(m) => m.module} fetching={fetching} emptyTitle={t('tenantAdmin.subscription.noModules')}
        renderCard={(m) => (
          <Stack spacing={1}>
            <Stack direction="row" spacing={1} sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
              <Typography variant="body2" sx={{ fontWeight: 600 }}>{moduleName(m)}</Typography>
              {accessBadge(m)}
            </Stack>
            <Grid container spacing={1}>
              <CardField label={t('tenantAdmin.subscription.state')}>{stateLabel(t, m.state)}</CardField>
              <CardField label={t('tenantAdmin.subscription.period')}>{period(m)}</CardField>
              <CardField label={t('tenantAdmin.subscription.price')}>{price(m)}</CardField>
              <CardField label={t('tenantAdmin.subscription.paidThrough')}>{paidThrough(m)}</CardField>
              {!m.isLegacyOpenEnded && <CardField label={t('tenantAdmin.subscription.graceEnds')}><span dir="ltr">{formatDate(m.graceEndsAtUtc, language)}</span></CardField>}
            </Grid>
          </Stack>
        )} />
    </SurfaceSection>
  );
}

function CardField({ label, children }: { label: string; children: ReactNode }) {
  return (
    <Grid size={{ xs: 6 }}>
      <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{label}</Typography>
      <Box sx={{ typography: 'body2' }}>{children}</Box>
    </Grid>
  );
}

function PaymentsList({ rows, loading, fetching, error, onRetry, language }: {
  rows: SubscriptionPaymentResponse[] | undefined; loading: boolean; fetching: boolean; error: string | null; onRetry: () => void; language: Language;
}) {
  const { t } = useTranslation();
  return (
    <Box
      sx={{
        borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider', opacity: fetching && !loading ? 0.7 : 1, transition: 'opacity .15s',
        '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
      }}
      aria-busy={loading || fetching}
    >
      {error !== null ? (
        <ErrorState description={error} onRetry={onRetry} minHeight={180} />
      ) : loading ? (
        <Stack spacing={1.5} sx={{ p: 2 }}>{[0, 1, 2].map((i) => <Skeleton key={i} variant="rounded" height={56} />)}</Stack>
      ) : !rows || rows.length === 0 ? (
        <EmptyState title={t('tenantAdmin.subscription.noPayments')} description={t('tenantAdmin.ui.subscriptionPaymentsEmptyHint')} minHeight={160} />
      ) : (
        rows.map((p) => <PaymentRow key={p.id} payment={p} language={language} />)
      )}
    </Box>
  );
}

function PaymentRow({ payment: p, language }: { payment: SubscriptionPaymentResponse; language: Language }) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const voided = p.status === 'Voided';
  const toggleLabel = open ? t('tenantAdmin.subscription.hideLines') : t('tenantAdmin.subscription.showLines');
  const linesId = `subscription-payment-lines-${p.id}`;
  return (
    // sx has no theme mapping for logical borders, so the voided marker is built from the palette directly.
    <Box sx={(theme) => ({
      borderBottom: `1px solid ${theme.palette.surface.line2}`, '&:last-of-type': { borderBottom: 0 },
      // Voided: a 3px inline-start bar drawn inside the row; the RTL style cache mirrors it.
      boxShadow: voided ? `inset 3px 0 0 ${theme.palette.status.alarm}` : 'none',
    })}>
      <Box
        sx={{
          display: 'grid', alignItems: 'center', columnGap: 2, rowGap: 1, px: 2, py: 1.5,
          gridTemplateColumns: { xs: '1fr auto', md: 'minmax(150px,1.2fr) minmax(120px,1fr) minmax(110px,0.8fr) minmax(120px,1fr) auto auto' },
        }}
      >
        <Box>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('tenantAdmin.subscription.received')}</Typography>
          <Typography variant="body2" sx={{ fontWeight: 600 }}><Box component="span" dir="ltr" sx={numericSx}>{formatDate(p.receivedAtUtc, language)}</Box></Typography>
        </Box>
        <Box sx={{ textAlign: { xs: 'end', md: 'start' } }}>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('tenantAdmin.subscription.amount')}</Typography>
          <Typography variant="body2" dir="ltr" component="span"
            sx={{ ...numericSx, fontWeight: 600, textDecoration: voided ? 'line-through' : 'none', color: voided ? 'text.disabled' : 'text.primary' }}>
            {formatMoney(p.amountReceived, p.currency, language)}
          </Typography>
        </Box>
        <Box>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('tenantAdmin.subscription.method')}</Typography>
          <Typography variant="body2">{t(`tenantAdmin.subscription.method_${p.method}`, { defaultValue: p.method })}</Typography>
        </Box>
        <Box sx={{ minWidth: 0, textAlign: { xs: 'end', md: 'start' } }}>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{t('tenantAdmin.subscription.reference')}</Typography>
          <Typography variant="body2" dir="ltr" component="span" sx={{ ...numericSx, wordBreak: 'break-all' }}>{p.reference || '—'}</Typography>
        </Box>
        <Box>
          <StatusBadge tone={voided ? 'error' : 'success'} indicator={voided ? 'square' : 'dot'}
            label={voided ? t('tenantAdmin.subscription.voided') : t(`tenantAdmin.subscription.payment_${p.status}`, { defaultValue: p.status })} />
        </Box>
        <Box sx={{ justifySelf: 'end' }}>
          <Tooltip title={toggleLabel}>
            <IconButton size="small" aria-expanded={open} aria-controls={linesId} aria-label={toggleLabel} onClick={() => setOpen((v) => !v)}>
              {open ? <KeyboardArrowUp /> : <KeyboardArrowDown />}
            </IconButton>
          </Tooltip>
        </Box>
      </Box>
      {voided && (
        <Box sx={{ px: 2, pb: 1.5, mt: -0.5 }}>
          <Typography variant="caption" component="div" sx={{ color: 'status.alarm' }}>
            {p.voidedAtUtc
              ? t('tenantAdmin.ui.subscriptionVoidedOn', { date: formatDateTime(p.voidedAtUtc, language) })
              : t('tenantAdmin.subscription.voided')}
          </Typography>
          {p.voidReason && (
            <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
              {t('tenantAdmin.common.reason')}: <span dir="auto">{p.voidReason}</span>
            </Typography>
          )}
        </Box>
      )}
      <Collapse in={open} unmountOnExit>
        <Box id={linesId} sx={{ px: 2, pb: 2 }}>
          <TableContainer sx={{ border: '1px solid', borderColor: 'surface.frame', borderRadius: tokens.radius }}>
            <Table size="small" sx={{ minWidth: 640 }}>
              <TableHead>
                <TableRow>
                  <TableCell>{t('tenantAdmin.subscription.module')}</TableCell>
                  <TableCell>{t('tenantAdmin.subscription.period')}</TableCell>
                  <TableCell>{t('tenantAdmin.subscription.covers')}</TableCell>
                  <TableCell sx={numericAlignSx}>{t('tenantAdmin.subscription.listPrice')}</TableCell>
                  <TableCell sx={numericAlignSx}>{t('tenantAdmin.subscription.discount')}</TableCell>
                  <TableCell sx={numericAlignSx}>{t('tenantAdmin.subscription.price')}</TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {p.lines.map((l, i) => (
                  <TableRow key={`${l.module}-${i}`} sx={{ '&:last-child td': { borderBottom: 0 } }}>
                    <TableCell sx={{ fontWeight: 600 }}>{t(`tenantAdmin.subscription.mod_${l.module}`, { defaultValue: l.module })}</TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                      {t(`tenantAdmin.subscription.period_${l.billingPeriod}`, { defaultValue: l.billingPeriod })}
                      {' '}<Box component="span" dir="ltr" sx={numericSx}>× {l.periodsCount}</Box>
                    </TableCell>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>
                      <Box component="span" dir="ltr" sx={numericSx}>{formatDate(l.coversFromUtc, language)} – {formatDate(l.coversToUtc, language)}</Box>
                    </TableCell>
                    <TableCell sx={{ ...numericAlignSx, ...numericSx, whiteSpace: 'nowrap' }}><span dir="ltr">{formatMoney(l.listAmount, p.currency, language)}</span></TableCell>
                    <TableCell sx={{ ...numericAlignSx, ...numericSx, whiteSpace: 'nowrap' }}><span dir="ltr">{formatMoney(l.discountAmount, p.currency, language)}</span></TableCell>
                    <TableCell sx={{ ...numericAlignSx, ...numericSx, whiteSpace: 'nowrap', fontWeight: 600 }}><span dir="ltr">{formatMoney(l.agreedAmount, p.currency, language)}</span></TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
          <Typography variant="caption" sx={{ color: 'text.secondary', display: 'block', mt: 1 }}>
            {t('tenantAdmin.subscription.recordedAt')}: <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(p.recordedAtUtc, language)}</Box>
          </Typography>
        </Box>
      </Collapse>
    </Box>
  );
}
