import { useState } from 'react';
import {
  Box,
  Button,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import { Pager } from '@/shared/components/Pager';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import {
  PAYMENT_STATUSES,
  paymentStatusTone,
  type AdminPaymentResponse,
  type PaymentStatus,
  type PaymentStatusFilter,
} from '@/features/admin/api/adminPaymentApi';
import { useApproveRefund, useConsultantPayments } from '../hooks/useConsultantPayments';
import { ApproveRefundDialog } from '../components/ApproveRefundDialog';

const PAGE_SIZE = 20;

/** Only these two statuses can be refunded (the backend 409s anything else). */
const REFUNDABLE_STATUSES: readonly string[] = ['RefundPending', 'RequiresManualReview'];

const STATUS_FILTERS: readonly string[] = ['default', 'all', ...PAYMENT_STATUSES];

/** Shape-coded status mark: dot = settled, diamond = needs attention, ring = in progress, square = failed. */
const STATUS_INDICATOR: Record<PaymentStatus, IndicatorShape> = {
  Pending: 'ring',
  Paid: 'dot',
  Completed: 'dot',
  Failed: 'square',
  RefundPending: 'diamond',
  Refunding: 'ring',
  Refunded: 'dot',
  RequiresManualReview: 'diamond',
};

/**
 * The consultant's own payments — GET /api/consultations/payments,
 * newest first. Consultant-only (registry: CONSULTANT_ROLES).
 *
 * The default filter sends NO status param, so the backend answers
 * ONLY RefundPending + RequiresManualReview — the queue that needs
 * action. A payment shows the "Approve refund" button ONLY while its
 * status is RefundPending or RequiresManualReview; the dialog takes
 * an optional reason and, on success, the list refreshes with the
 * row now Refunded.
 *
 * Reasons surface under the status badge: the manual-review reason
 * on RequiresManualReview rows, the refund reason on Refunded rows.
 */
export function ConsultantPaymentsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  // Status filter and page live in the URL (`?status=&page=`).
  const f = useUrlFilters({ status: 'default', page: 1 });
  const statusFilter: PaymentStatusFilter = STATUS_FILTERS.includes(f.filters.status) ? (f.filters.status as PaymentStatusFilter) : 'default';
  const pageNumber = Math.max(1, Math.trunc(f.filters.page) || 1);
  const [selected, setSelected] = useState<AdminPaymentResponse | null>(null);

  const query = useConsultantPayments({ statusFilter, pageNumber, pageSize: PAGE_SIZE });
  const approveRefund = useApproveRefund();

  const items = query.data?.items ?? [];
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;
  const filtered = statusFilter !== 'default';

  const statusCell = (p: AdminPaymentResponse) => (
    <Stack spacing={0.5} sx={{ alignItems: 'flex-start', minWidth: 0 }}>
      <StatusBadge
        tone={paymentStatusTone[p.status]}
        indicator={STATUS_INDICATOR[p.status]}
        label={t(`consultation.payments.statuses.${p.status}`)}
      />
      {p.status === 'RequiresManualReview' && p.manualReviewReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary', overflowWrap: 'anywhere' }}>
          {t('consultation.payments.manualReviewReason')}: {p.manualReviewReason}
        </Typography>
      )}
      {p.status === 'Refunded' && p.refundReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary', overflowWrap: 'anywhere' }}>
          {t('consultation.payments.refundReason')}: {p.refundReason}
        </Typography>
      )}
    </Stack>
  );

  const refundButton = (p: AdminPaymentResponse) => (
    <Button
      variant="outlined"
      size="small"
      onClick={(e) => {
        e.stopPropagation();
        setSelected(p);
      }}
    >
      {t('consultation.payments.approveRefund')}
    </Button>
  );

  const columns: Column<AdminPaymentResponse>[] = [
    {
      id: 'patient',
      header: t('consultation.payments.columns.patient'),
      render: (p) => (
        <Typography dir="auto" sx={{ fontSize: 13.5, fontWeight: 600, overflowWrap: 'anywhere' }}>{p.patientName ?? '—'}</Typography>
      ),
    },
    {
      id: 'amount',
      header: t('consultation.payments.columns.amount'),
      render: (p) => formatFee(p.amount, language),
      sortValue: (p) => p.amount,
      numeric: true,
      nowrap: true,
    },
    {
      id: 'status',
      header: t('consultation.payments.columns.status'),
      render: statusCell,
    },
    {
      id: 'created',
      header: t('consultation.payments.columns.created'),
      render: (p) => formatDateTime(p.createdAtUtc, language),
      sortValue: (p) => p.createdAtUtc ?? '',
      numeric: true,
      nowrap: true,
    },
    {
      id: 'paid',
      header: t('consultation.payments.columns.paid'),
      render: (p) => formatDateTime(p.paidAtUtc, language),
      sortValue: (p) => p.paidAtUtc ?? '',
      numeric: true,
      nowrap: true,
    },
    {
      id: 'actions',
      header: t('uiConsult.actions'),
      align: 'end',
      render: (p) => (REFUNDABLE_STATUSES.includes(p.status) ? refundButton(p) : null),
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('consultation.payments.title')}
        subtitle={t('consultation.payments.subtitle')}
        instrument={(
          <ReadoutStrip variant="inline" aria-label={t('consultation.payments.title')}>
            <Readout
              size="lg"
              label={t(filtered ? 'uiConsult.payments.listed' : 'uiConsult.payments.needAction')}
              value={query.data ? totalCount : null}
            />
          </ReadoutStrip>
        )}
      />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={f.clear} canClear={filtered}>
        <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 300 } }}>
          <InputLabel id="consultant-payments-status-filter">
            {t('consultation.payments.filters.status')}
          </InputLabel>
          <Select
            labelId="consultant-payments-status-filter"
            name="status"
            label={t('consultation.payments.filters.status')}
            value={statusFilter}
            onChange={(e) => f.setFilters({ status: e.target.value, page: 1 })}
          >
            <MenuItem value="default">
              {t('consultation.payments.statuses.RefundPending')}
              {' · '}
              {t('consultation.payments.statuses.RequiresManualReview')}
            </MenuItem>
            <MenuItem value="all">{t('consultation.payments.filters.all')}</MenuItem>
            {PAYMENT_STATUSES.map((s) => (
              <MenuItem key={s} value={s}>
                {t(`consultation.payments.statuses.${s}`)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
      </FilterBar>
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && (
        <ErrorState title={t('uiConsult.payments.loadFailed')} onRetry={() => void query.refetch()} />
      )}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(p) => p.id}
            fetching={query.isFetching}
            caption={t('consultation.payments.title')}
            emptyTitle={t('consultation.payments.emptyTitle')}
            emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('consultation.payments.emptyBody')}
            emptyAction={
              filtered ? (
                <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button>
              ) : undefined
            }
            renderCard={(p) => (
              <Stack spacing={0.75} sx={{ minWidth: 0 }}>
                <Box sx={{ display: 'flex', alignItems: 'baseline', justifyContent: 'space-between', gap: 1 }}>
                  <Typography dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere', minWidth: 0 }}>{p.patientName ?? '—'}</Typography>
                  <Typography component="span" sx={{ ...numericSx, fontWeight: 600, flexShrink: 0 }}>{formatFee(p.amount, language)}</Typography>
                </Box>
                {statusCell(p)}
                <Typography variant="body2" sx={{ color: 'text.secondary', ...numericSx }}>
                  {formatDateTime(p.createdAtUtc, language)}
                </Typography>
                {REFUNDABLE_STATUSES.includes(p.status) && <Box sx={{ pt: 0.5 }}>{refundButton(p)}</Box>}
              </Stack>
            )}
          />
          {items.length > 0 && totalPages > 1 && (
            <Box sx={{ mt: 1.5 }}>
              <Pager
                pageNumber={pageNumber}
                totalPages={totalPages}
                totalCount={totalCount}
                disabled={query.isFetching}
                onChange={(n) => f.setFilter('page', n)}
              />
            </Box>
          )}
        </>
      )}
      <ApproveRefundDialog
        open={selected !== null}
        payment={selected}
        loading={approveRefund.isPending}
        onClose={() => setSelected(null)}
        onConfirm={(reason) => {
          if (!selected) return;
          approveRefund.mutate(
            { paymentId: selected.id, reason },
            { onSuccess: () => setSelected(null) },
          );
        }}
      />
    </Box>
  );
}
