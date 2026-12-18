import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControl,
  InputLabel,
  ListItemText,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useAuthStore } from '@/app/store/authStore';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge, StatusIndicator } from '@/shared/components/StatusBadge';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney, shortId } from '@/shared/utils/format';
import {
  PAYMENT_STATUSES,
  adminPaymentApi,
  adminPaymentKeys,
  canRecordPlatformTransaction,
  paymentStatusTone,
  type AdminPaymentResponse,
  type PaymentStatus,
} from '../api/adminPaymentApi';
import { toneIndicator } from '../components/toneIndicator';
import {
  GATEWAY_TRANSACTION_ERRORS,
  GATEWAY_TRANSACTION_ID_MAX_LENGTH,
  PAYMENT_REASON_MAX_LENGTH,
} from '../api/tenantPaymentApi';
import { useAdminPayments } from '../hooks/useAdminPayments';

const PAGE_SIZE = 20;
/** Sentinel menu values of the multi-status select (never sent). */
const DEFAULT_QUEUE = '__default';
const ALL_STATUSES = '__all';

/**
 * SuperAdmin payments list — the queue that needs attention (GET
 * /api/admin/payments, newest first). SuperAdmin-only (registry:
 * SUPERADMIN_ROLES; backend policy "SuperAdmin").
 *
 * There is NO approve-refund endpoint for SuperAdmin (the backend would
 * 404) — the note under the header says who approves (the owning
 * consultant, or the organization admin for booking payments). The one
 * row action is "Record gateway transaction" (POST /api/admin/payments/
 * {id}/gateway-transaction) on a Consultations payment in
 * RequiresManualReview with no transaction id: consultation payments
 * settle in the platform's gateway account (booking payments are the
 * organization admin's, on the tenant payments page). The status filter is
 * a multi-select kept in the URL (?status=Paid&status=Failed): nothing
 * chosen sends NO status param, so the backend answers ONLY RefundPending +
 * RequiresManualReview; any choice sends the names comma-separated (the
 * backend splits the list); "All statuses" sends every status name.
 *
 * Reasons surface under the status badge: the manual-review reason
 * on RequiresManualReview rows, the refund reason on Refunded rows.
 */
export function AdminPaymentsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [pageNumber, setPageNumber] = useState(1);
  const urlFilters = useUrlFilters({ status: [] as string[] });
  const statuses = PAYMENT_STATUSES.filter((s) => urlFilters.filters.status.includes(s));
  const [recording, setRecording] = useState<AdminPaymentResponse | null>(null);
  const isSuperAdmin = useAuthStore((s) => s.user?.role === 'SuperAdmin');
  const showRecord = (p: AdminPaymentResponse) => isSuperAdmin && canRecordPlatformTransaction(p);

  const query = useAdminPayments({ statuses, pageNumber, pageSize: PAGE_SIZE });

  const changeStatuses = (next: PaymentStatus[]) => {
    urlFilters.setFilter('status', next);
    setPageNumber(1);
  };
  const onStatusSelect = (picked: string[]) => {
    if (picked.includes(ALL_STATUSES)) {
      changeStatuses(statuses.length === PAYMENT_STATUSES.length ? [] : [...PAYMENT_STATUSES]);
    } else if (picked.includes(DEFAULT_QUEUE)) {
      changeStatuses([]);
    } else {
      changeStatuses(PAYMENT_STATUSES.filter((s) => picked.includes(s)));
    }
  };
  const statusSummary = (chosen: readonly string[]) => {
    if (chosen.length === 0) return t('uiPlatform.payments.defaultQueue');
    if (chosen.length === PAYMENT_STATUSES.length) return t('admin.payments.filters.all');
    if (chosen.length <= 2) return chosen.map((s) => t(`admin.payments.statuses.${s}`)).join(language === 'ar' ? '، ' : ', ');
    return t('uiPlatform.payments.selectedCount', { count: chosen.length });
  };

  const items = query.data?.items ?? [];
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;

  const statusCell = (p: AdminPaymentResponse) => (
    <Stack spacing={0.25}>
      <StatusBadge
        tone={paymentStatusTone[p.status]}
        indicator={toneIndicator[paymentStatusTone[p.status]]}
        label={t(`admin.payments.statuses.${p.status}`)}
      />
      {p.status === 'RequiresManualReview' && p.manualReviewReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('admin.payments.manualReviewReason')}: {p.manualReviewReason}
        </Typography>
      )}
      {p.status === 'Refunded' && p.refundReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('admin.payments.refundReason')}: {p.refundReason}
        </Typography>
      )}
      {canRecordPlatformTransaction(p) && (
        <Typography variant="body2" sx={{ fontSize: 12.5, color: 'status.warn' }}>
          {t('platformOps.payments.noTransactionId')}
        </Typography>
      )}
    </Stack>
  );

  const rowAction = (p: AdminPaymentResponse) =>
    showRecord(p) ? (
      <Button size="small" onClick={() => setRecording(p)}>
        {t('tenant.payments.recordTransaction')}
      </Button>
    ) : null;

  const columns: Column<AdminPaymentResponse>[] = [
    {
      id: 'patient',
      header: t('admin.payments.columns.patient'),
      render: (p) => (
        <Typography dir="auto" sx={{ fontWeight: 600 }}>
          {p.patientName ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'amount',
      header: t('admin.payments.columns.amount'),
      render: (p) => formatMoney(p.amount, p.currency, language),
      sortValue: (p) => p.amount,
      numeric: true,
      nowrap: true,
    },
    {
      id: 'status',
      header: t('admin.payments.columns.status'),
      render: statusCell,
    },
    {
      id: 'module',
      header: t('admin.payments.columns.module'),
      render: (p) => p.referenceModule,
    },
    {
      id: 'reference',
      header: t('admin.payments.columns.reference'),
      render: (p) => (
        <Box component="span" dir="ltr" sx={{ fontVariantNumeric: 'tabular-nums' }}>
          {shortId(p.referenceEntityId)}
        </Box>
      ),
      nowrap: true,
    },
    {
      id: 'created',
      header: t('admin.payments.columns.created'),
      render: (p) => formatDateTime(p.createdAtUtc, language),
      nowrap: true,
      numeric: true,
    },
    {
      id: 'transaction',
      header: t('tenant.payments.transactionId'),
      render: (p) =>
        p.gatewayTransactionId ? (
          <Typography variant="body2" dir="ltr" sx={{ fontSize: 12.5, fontVariantNumeric: 'tabular-nums', wordBreak: 'break-all', textAlign: 'start' }}>
            {p.gatewayTransactionId}
          </Typography>
        ) : (
          '—'
        ),
    },
    {
      id: 'paid',
      header: t('admin.payments.columns.paid'),
      render: (p) => formatDateTime(p.paidAtUtc, language),
      nowrap: true,
      numeric: true,
    },
    {
      id: 'actions',
      header: '',
      align: 'end',
      render: rowAction,
    },
  ];

  const pagination = query.isSuccess && totalPages > 0 && (
    <Pager pageNumber={pageNumber} totalPages={totalPages} totalCount={totalCount} disabled={query.isFetching} onChange={setPageNumber} />
  );

  return (
    <Box>
      <PageHeader title={t('admin.payments.title')} subtitle={t('admin.payments.subtitle')} />
      <Typography variant="body2" sx={{ mb: 2, color: 'text.secondary', maxWidth: '80ch' }}>
        {t('platformOps.payments.note')}
      </Typography>
      <FilterBar
        direction="row"
        sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }}
        onClear={() => changeStatuses([])}
        canClear={statuses.length > 0}
      >
        <FormControl size="small" sx={{ minWidth: 280, maxWidth: '100%' }}>
          <InputLabel id="admin-payments-status-filter" shrink>
            {t('admin.payments.filters.status')}
          </InputLabel>
          <Select<string[]>
            multiple
            displayEmpty
            notched
            labelId="admin-payments-status-filter"
            label={t('admin.payments.filters.status')}
            value={statuses}
            renderValue={statusSummary}
            onChange={(e) => onStatusSelect(typeof e.target.value === 'string' ? e.target.value.split(',') : e.target.value)}
          >
            <MenuItem value={DEFAULT_QUEUE} selected={statuses.length === 0}>
              <ListItemText primary={t('uiPlatform.payments.defaultQueue')} />
            </MenuItem>
            <MenuItem value={ALL_STATUSES} selected={statuses.length === PAYMENT_STATUSES.length}>
              <ListItemText primary={t('admin.payments.filters.all')} />
            </MenuItem>
            {PAYMENT_STATUSES.map((s) => (
              <MenuItem key={s} value={s} sx={{ gap: 1 }}>
                <StatusIndicator tone={paymentStatusTone[s]} shape={toneIndicator[paymentStatusTone[s]]} />
                <ListItemText primary={t(`admin.payments.statuses.${s}`)} />
              </MenuItem>
            ))}
          </Select>
        </FormControl>
      </FilterBar>
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && <ErrorState onRetry={() => void query.refetch()} />}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(p) => p.id}
            fetching={query.isFetching}
            caption={t('admin.payments.title')}
            emptyTitle={t('admin.payments.emptyTitle')}
            emptyDescription={t(statuses.length > 0 ? 'uiCommon.emptyFiltered' : 'admin.payments.emptyBody')}
            renderCard={(p) => (
              <Stack spacing={0.5}>
                <Typography dir="auto" sx={{ fontWeight: 600 }}>
                  {p.patientName ?? '—'}
                </Typography>
                <Typography variant="body2" sx={{ color: 'text.primary', fontVariantNumeric: 'tabular-nums' }}>
                  {formatMoney(p.amount, p.currency, language)}
                </Typography>
                <Box>
                  <StatusBadge
                    tone={paymentStatusTone[p.status]}
                    indicator={toneIndicator[paymentStatusTone[p.status]]}
                    label={t(`admin.payments.statuses.${p.status}`)}
                  />
                </Box>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {p.referenceModule} · <Box component="span" dir="ltr">{shortId(p.referenceEntityId)}</Box>
                </Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {formatDateTime(p.createdAtUtc, language)}
                </Typography>
                {p.gatewayTransactionId && (
                  <Typography variant="body2" sx={{ color: 'text.secondary', wordBreak: 'break-all' }}>
                    {t('tenant.payments.transactionId')}:{' '}
                    <Box component="span" dir="ltr" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                      {p.gatewayTransactionId}
                    </Box>
                  </Typography>
                )}
                {p.status === 'RequiresManualReview' && p.manualReviewReason && (
                  <Typography variant="body2" dir="auto" sx={{ color: 'text.secondary' }}>
                    {t('admin.payments.manualReviewReason')}: {p.manualReviewReason}
                  </Typography>
                )}
                {p.status === 'Refunded' && p.refundReason && (
                  <Typography variant="body2" dir="auto" sx={{ color: 'text.secondary' }}>
                    {t('admin.payments.refundReason')}: {p.refundReason}
                  </Typography>
                )}
                {canRecordPlatformTransaction(p) && (
                  <Typography variant="body2" sx={{ color: 'status.warn' }}>
                    {t('platformOps.payments.noTransactionId')}
                  </Typography>
                )}
                {showRecord(p) && <Box sx={{ pt: 0.5 }}>{rowAction(p)}</Box>}
              </Stack>
            )}
          />
          {items.length > 0 && pagination}
        </>
      )}
      {recording && <RecordTransactionDialog payment={recording} onClose={() => setRecording(null)} />}
    </Box>
  );
}

/**
 * Record the gateway transaction id reconciled with the platform's
 * payment gateway on a Consultations payment in RequiresManualReview
 * that has none (mirrors the tenant dialog). Both fields are required by
 * the backend validator; the id is set once and cannot be changed. A 409
 * or 404 means the row is stale, so the list is refreshed.
 */
function RecordTransactionDialog({
  payment,
  onClose,
}: {
  payment: AdminPaymentResponse;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const queryClient = useQueryClient();
  const [transactionId, setTransactionId] = useState('');
  const [reason, setReason] = useState('');
  const record = useApiMutation({
    mutationFn: () => adminPaymentApi.recordGatewayTransaction(payment.id, transactionId, reason),
    invalidate: [adminPaymentKeys.all],
    success: 'tenant.payments.transactionRecorded',
    errorCodes: GATEWAY_TRANSACTION_ERRORS,
    onSuccess: onClose,
  });
  const close = () => {
    if (!record.isPending) onClose();
  };
  const refreshOnConflict = (e: unknown) => {
    if (e instanceof ApiError && (e.status === 409 || e.status === 404)) {
      void queryClient.invalidateQueries({ queryKey: adminPaymentKeys.all });
    }
  };
  const valid = transactionId.trim().length > 0 && reason.trim().length > 0;

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('tenant.payments.recordTransaction')} onClose={close} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('platformOps.payments.recordBody', { amount: formatMoney(payment.amount, payment.currency, language) })}
          </Typography>
          {payment.manualReviewReason && (
            <Typography variant="body2" dir="auto">
              {t('admin.payments.manualReviewReason')}: {payment.manualReviewReason}
            </Typography>
          )}
          <TextField
            autoFocus
            required
            fullWidth
            label={t('tenant.payments.transactionId')}
            value={transactionId}
            onChange={(e) => setTransactionId(e.target.value.slice(0, GATEWAY_TRANSACTION_ID_MAX_LENGTH))}
            slotProps={{
              htmlInput: {
                dir: 'ltr',
                maxLength: GATEWAY_TRANSACTION_ID_MAX_LENGTH,
                spellCheck: false,
                autoComplete: 'off',
              },
            }}
          />
          <TextField
            required
            fullWidth
            multiline
            minRows={2}
            label={t('tenant.payments.transactionReason')}
            helperText={t('tenant.payments.transactionReasonHint')}
            value={reason}
            onChange={(e) => setReason(e.target.value.slice(0, PAYMENT_REASON_MAX_LENGTH))}
            slotProps={{ htmlInput: { dir: 'auto', maxLength: PAYMENT_REASON_MAX_LENGTH } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={close} disabled={record.isPending} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          disabled={!valid || record.isPending}
          onClick={() => record.mutate(undefined, { onError: refreshOnConflict })}
        >
          {record.isPending ? t('common.loading') : t('tenant.payments.recordTransactionConfirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
