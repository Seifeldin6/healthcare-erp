import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import ContentCopyOutlined from '@mui/icons-material/ContentCopyOutlined';
import { useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useToast } from '@/shared/components/toastContext';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { ApiError } from '@/shared/api/errors';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, readoutSx, tokens } from '@/shared/theme/theme';
import type { StatusTone } from '@/shared/types/common';
import type { IndicatorShape } from '@/shared/components/StatusBadge';
import {
  PAYMENT_STATUSES,
  paymentStatusTone,
  type AdminPaymentResponse,
  type PaymentStatusFilter,
} from '@/features/admin/api/adminPaymentApi';
import {
  APPROVAL_CODE_MAX_LENGTH,
  GATEWAY_TRANSACTION_ERRORS,
  GATEWAY_TRANSACTION_ID_MAX_LENGTH,
  PAYMENT_REASON_MAX_LENGTH,
  TENANT_REFUND_ERRORS,
  tenantPaymentApi,
  tenantPaymentKeys,
  type TenantRefundApprovalCode,
} from '../api/tenantPaymentApi';
import { useTenantPayments } from '../hooks/useTenantPayments';

const PAGE_SIZE = 20;

/** Only these two statuses can be refunded (the backend 409s anything else). */
const REFUNDABLE_STATUSES: readonly string[] = ['RefundPending', 'RequiresManualReview'];

/** Backend policy `TenantRefundApprove` (list + approve-refund). */
const APPROVER_ROLES: readonly string[] = ['TenantAdmin', 'Reception'];

/** Shape-coded indicator per tone, so status never reads by colour alone. */
const INDICATOR: Record<StatusTone, IndicatorShape> = { success: 'dot', info: 'ring', warning: 'diamond', error: 'dot', neutral: 'square' };

const isRefundable = (p: AdminPaymentResponse) => REFUNDABLE_STATUSES.includes(p.status);
const hasTransactionId = (p: AdminPaymentResponse) => Boolean(p.gatewayTransactionId?.trim());

/**
 * The tenant's HospitalBookings payments — GET /api/tenant/payments,
 * newest first. Backend policy `TenantRefundApprove` (TenantAdmin,
 * Reception); scoped to the caller's tenant AND ReferenceModule ==
 * "HospitalBookings" — consultation payments are NOT here.
 *
 * The default filter sends NO status param, so the backend answers
 * ONLY RefundPending + RequiresManualReview — the queue that needs
 * action.
 *
 * Row actions (backend `RefundEndpoints.cs`, `RefundApprovalEndpoints.cs`):
 * - Approve refund (TenantAdmin, Reception) — RefundPending /
 *   RequiresManualReview with a gateway transaction id (the backend 409s
 *   PAYMENT_TRANSACTION_ID_MISSING otherwise, so the button is disabled).
 *   Reception gets an optional approval-code field: Reception cannot read
 *   the refund settings, and only the ReceptionWithApprovalCode mode
 *   needs a code. TenantAdmin never needs one.
 * - Issue approval code (TenantAdmin) — RefundPending /
 *   RequiresManualReview with a gateway transaction id; shows the 6-digit
 *   code once, with its expiry (5 minutes).
 * - Record gateway transaction (TenantAdmin) — RequiresManualReview
 *   with no transaction id yet.
 */
export function TenantPaymentsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const role = useAuthStore((s) => s.user?.role ?? null);
  const isAdmin = role === 'TenantAdmin';
  const canApprove = role !== null && APPROVER_ROLES.includes(role);
  const [pageNumber, setPageNumber] = useState(1);
  const f = useUrlFilters({ status: 'default' });
  const statusFilter = f.filters.status as PaymentStatusFilter;
  const [approving, setApproving] = useState<AdminPaymentResponse | null>(null);
  const [issuing, setIssuing] = useState<AdminPaymentResponse | null>(null);
  const [recording, setRecording] = useState<AdminPaymentResponse | null>(null);

  const query = useTenantPayments({ statusFilter, pageNumber, pageSize: PAGE_SIZE });

  const changeStatus = (next: PaymentStatusFilter) => {
    f.setFilter('status', next);
    setPageNumber(1);
  };
  const clearFilters = () => {
    f.clear();
    setPageNumber(1);
  };

  const items = query.data?.items ?? [];

  const reasons = (p: AdminPaymentResponse) => (
    <>
      {p.status === 'RequiresManualReview' && p.manualReviewReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('consultation.payments.manualReviewReason')}: {p.manualReviewReason}
        </Typography>
      )}
      {p.status === 'Refunded' && p.refundReason && (
        <Typography variant="body2" dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {t('consultation.payments.refundReason')}: {p.refundReason}
        </Typography>
      )}
      {isRefundable(p) && !hasTransactionId(p) && (
        <Typography variant="body2" sx={{ fontSize: 12.5, color: 'status.warn' }}>
          {t('tenant.payments.noTransactionId')}
        </Typography>
      )}
    </>
  );

  const statusCell = (p: AdminPaymentResponse) => (
    <Stack spacing={0.25}>
      <Box>
        <StatusBadge
          tone={paymentStatusTone[p.status]}
          indicator={INDICATOR[paymentStatusTone[p.status]]}
          label={t(`consultation.payments.statuses.${p.status}`)}
        />
      </Box>
      {reasons(p)}
    </Stack>
  );

  const rowActions = (p: AdminPaymentResponse) => {
    const refundable = isRefundable(p);
    const showApprove = canApprove && refundable;
    // A code lives 5 minutes and approve-refund 409s PAYMENT_TRANSACTION_ID_MISSING before the code
    // is even checked, so issuing one before the transaction id is recorded would only waste it.
    const showIssue = isAdmin && refundable && hasTransactionId(p);
    const showRecord = isAdmin && p.status === 'RequiresManualReview' && !hasTransactionId(p);
    if (!showApprove && !showIssue && !showRecord) return null;
    return (
      <Stack
        direction="row"
        spacing={0.75}
        useFlexGap
        sx={{ flexWrap: 'wrap', justifyContent: { xs: 'flex-start', md: 'flex-end' } }}
      >
        {showRecord && (
          <Button size="small" onClick={() => setRecording(p)}>
            {t('tenant.payments.recordTransaction')}
          </Button>
        )}
        {showIssue && (
          <Button size="small" onClick={() => setIssuing(p)}>
            {t('tenant.payments.issueCode')}
          </Button>
        )}
        {showApprove && (
          <Button
            variant="outlined"
            size="small"
            disabled={!hasTransactionId(p)}
            onClick={() => setApproving(p)}
          >
            {t('consultation.payments.approveRefund')}
          </Button>
        )}
      </Stack>
    );
  };

  const columns: Column<AdminPaymentResponse>[] = [
    {
      id: 'patient',
      header: t('consultation.payments.columns.patient'),
      render: (p) => (
        <Typography dir="auto" sx={{ fontWeight: 600 }}>
          {p.patientName ?? '—'}
        </Typography>
      ),
    },
    {
      id: 'amount',
      header: t('consultation.payments.columns.amount'),
      render: (p) => <span dir="ltr">{formatFee(p.amount, language)}</span>,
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
      id: 'transaction',
      header: t('tenant.payments.transactionId'),
      render: (p) =>
        p.gatewayTransactionId ? (
          <Typography variant="body2" dir="ltr" sx={{ ...numericSx, fontSize: 12.5, wordBreak: 'break-all', textAlign: 'start' }}>
            {p.gatewayTransactionId}
          </Typography>
        ) : (
          '—'
        ),
    },
    {
      id: 'created',
      header: t('consultation.payments.columns.created'),
      render: (p) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(p.createdAtUtc, language)}</Box>,
      nowrap: true,
    },
    {
      id: 'paid',
      header: t('consultation.payments.columns.paid'),
      render: (p) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(p.paidAtUtc, language)}</Box>,
      nowrap: true,
    },
    {
      id: 'actions',
      header: '',
      align: 'end',
      render: rowActions,
    },
  ];

  const filtered = !f.isDefault;

  return (
    <Box>
      <PageHeader title={t('tenant.payments.title')} subtitle={t('tenant.payments.subtitle')} />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clearFilters} canClear={filtered}>
        <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 300 } }}>
          <InputLabel id="tenant-payments-status-filter">
            {t('consultation.payments.filters.status')}
          </InputLabel>
          <Select
            labelId="tenant-payments-status-filter"
            label={t('consultation.payments.filters.status')}
            value={statusFilter}
            onChange={(e) => changeStatus(e.target.value as PaymentStatusFilter)}
          >
            <MenuItem value="default">{t('tenantAdmin.ui.paymentsNeedsAction')}</MenuItem>
            <MenuItem value="all">{t('consultation.payments.filters.all')}</MenuItem>
            {PAYMENT_STATUSES.map((s) => (
              <MenuItem key={s} value={s}>
                {t(`consultation.payments.statuses.${s}`)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
      </FilterBar>
      <DataTable
        columns={columns}
        rows={query.data ? items : undefined}
        getRowId={(p) => p.id}
        loading={query.isPending}
        fetching={query.isFetching}
        error={query.isError}
        onRetry={() => void query.refetch()}
        caption={t('tenant.payments.title')}
        emptyTitle={t('consultation.payments.emptyTitle')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('consultation.payments.emptyBody')}
        emptyAction={filtered ? <Button variant="outlined" onClick={clearFilters}>{t('uiCommon.clearFilters')}</Button> : undefined}
        renderCard={(p) => (
          <Stack spacing={1}>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 1 }}>
              <Typography dir="auto" sx={{ fontWeight: 600, fontSize: 14, minWidth: 0 }}>
                {p.patientName ?? '—'}
              </Typography>
              <Box component="span" dir="ltr" sx={{ ...numericSx, fontWeight: 600, whiteSpace: 'nowrap' }}>
                {formatFee(p.amount, language)}
              </Box>
            </Stack>
            {statusCell(p)}
            <Box dir="ltr" sx={{ ...numericSx, fontSize: 13, color: 'text.secondary', textAlign: 'start' }}>
              {formatDateTime(p.createdAtUtc, language)}
            </Box>
            {p.gatewayTransactionId && (
              <Typography variant="body2" sx={{ color: 'text.secondary', wordBreak: 'break-all' }}>
                {t('tenant.payments.transactionId')}:{' '}
                <Box component="span" dir="ltr" sx={numericSx}>
                  {p.gatewayTransactionId}
                </Box>
              </Typography>
            )}
            {rowActions(p) && <Box sx={{ pt: 0.5 }}>{rowActions(p)}</Box>}
          </Stack>
        )}
        footer={
          query.data && items.length > 0 ? (
            <Pager
              pageNumber={query.data.pageNumber}
              totalPages={query.data.totalPages}
              totalCount={query.data.totalCount}
              disabled={query.isFetching}
              onChange={setPageNumber}
            />
          ) : undefined
        }
      />
      {approving && (
        <ApproveTenantRefundDialog
          payment={approving}
          showApprovalCode={!isAdmin}
          onClose={() => setApproving(null)}
        />
      )}
      {issuing && <IssueApprovalCodeDialog payment={issuing} onClose={() => setIssuing(null)} />}
      {recording && <RecordTransactionDialog payment={recording} onClose={() => setRecording(null)} />}
    </Box>
  );
}

/**
 * A 409 means the payment's state really changed underneath, a 404 that it
 * is gone from this tenant's scope: refresh the stale list either way.
 */
function useInvalidateOnConflict() {
  const queryClient = useQueryClient();
  return (e: unknown) => {
    if (e instanceof ApiError && (e.status === 409 || e.status === 404)) {
      void queryClient.invalidateQueries({ queryKey: tenantPaymentKeys.all });
    }
  };
}

/**
 * Approve-refund — the reason is optional (the backend falls back to
 * the payment's refund / manual-review reason). The approval code is
 * offered to Reception only and is also optional here: it is needed
 * only in the ReceptionWithApprovalCode mode, which Reception cannot
 * read. The dialog stays open on a failed submit (wrong code, locked
 * code, …) so the user can correct and retry.
 */
function ApproveTenantRefundDialog({
  payment,
  showApprovalCode,
  onClose,
}: {
  payment: AdminPaymentResponse;
  showApprovalCode: boolean;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const invalidateOnConflict = useInvalidateOnConflict();
  const [reason, setReason] = useState('');
  const [code, setCode] = useState('');
  const approve = useApiMutation({
    mutationFn: () =>
      tenantPaymentApi.approveRefund(payment.id, reason, showApprovalCode ? code : undefined),
    invalidate: [tenantPaymentKeys.all],
    success: 'consultation.payments.approved',
    errorCodes: TENANT_REFUND_ERRORS,
    onSuccess: onClose,
  });
  const close = () => {
    if (!approve.isPending) onClose();
  };

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.payments.approveTitle')} onClose={close} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('consultation.payments.approveBody', { amount: formatFee(payment.amount, language) })}
          </Typography>
          <TextField
            autoFocus
            fullWidth
            multiline
            minRows={2}
            label={t('consultation.payments.reason')}
            helperText={t('consultation.payments.reasonOptional')}
            value={reason}
            onChange={(e) => setReason(e.target.value.slice(0, PAYMENT_REASON_MAX_LENGTH))}
            slotProps={{ htmlInput: { dir: 'auto', maxLength: PAYMENT_REASON_MAX_LENGTH } }}
          />
          {showApprovalCode && (
            <TextField
              fullWidth
              label={t('tenant.payments.approvalCode')}
              helperText={t('tenant.payments.approvalCodeHint')}
              value={code}
              onChange={(e) => setCode(e.target.value.replace(/\s/g, '').slice(0, APPROVAL_CODE_MAX_LENGTH))}
              autoComplete="one-time-code"
              slotProps={{
                htmlInput: {
                  dir: 'ltr',
                  inputMode: 'numeric',
                  maxLength: APPROVAL_CODE_MAX_LENGTH,
                  style: { fontVariantNumeric: 'tabular-nums' },
                },
              }}
            />
          )}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={close} disabled={approve.isPending} variant="outlined">
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          color="error"
          disabled={approve.isPending}
          onClick={() => approve.mutate(undefined, { onError: invalidateOnConflict })}
        >
          {approve.isPending ? t('common.loading') : t('consultation.payments.approveRefund')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Issue a one-time refund approval code (TenantAdmin). Two steps in
 * one dialog: confirm (issuing revokes any earlier live code for the
 * payment), then the code itself — shown once, never retrievable
 * again; closing the dialog discards it. When the tenant's mode is not
 * ReceptionWithApprovalCode the backend answers 409
 * APPROVAL_CODE_NOT_ENABLED and the dialog explains which mode is
 * needed.
 */
function IssueApprovalCodeDialog({
  payment,
  onClose,
}: {
  payment: AdminPaymentResponse;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const invalidateOnConflict = useInvalidateOnConflict();
  const [issued, setIssued] = useState<TenantRefundApprovalCode | null>(null);
  const issue = useApiMutation({
    mutationFn: () => tenantPaymentApi.issueApprovalCode(payment.id),
    errorCodes: TENANT_ADMIN_ERRORS,
    onSuccess: (r) => setIssued(r),
  });
  const notEnabled =
    issue.error instanceof ApiError && issue.error.code === 'APPROVAL_CODE_NOT_ENABLED';
  const close = () => {
    if (!issue.isPending) onClose();
  };
  const copy = async () => {
    if (!issued) return;
    try {
      await navigator.clipboard.writeText(issued.code);
      notify(t('tenantAdmin.common.copied'));
    } catch {
      /* clipboard blocked: the code stays visible for manual copy */
    }
  };

  if (issued) {
    return (
      <Dialog open fullWidth maxWidth="xs">
        <FormDialogHeader title={t('tenant.payments.codeTitle')} />
        <DialogContent>
          <Stack spacing={2}>
            <Alert severity="warning">{t('tenant.payments.codeHint')}</Alert>
            <Typography id="issued-approval-code-label" variant="body2" sx={{ color: 'text.secondary', mb: -1.5 }}>
              {t('tenant.payments.approvalCode')}
            </Typography>
            <Box
              dir="ltr"
              role="group"
              aria-labelledby="issued-approval-code-label"
              sx={{
                ...readoutSx,
                py: 2,
                borderRadius: tokens.radius,
                border: '1px solid',
                borderColor: 'surface.frame',
                bgcolor: 'surface.sunk',
                textAlign: 'center',
                fontSize: tokens.readoutSize.xl,
                userSelect: 'all',
              }}
            >
              {issued.code}
            </Box>
            <Stack spacing={0.25}>
              <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>
                {payment.patientName ?? '—'}
              </Typography>
              <Typography variant="body2" dir="ltr" sx={{ ...numericSx, textAlign: 'start' }}>
                {formatFee(payment.amount, language)}
              </Typography>
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                {t('tenant.payments.codeExpires', { time: formatDateTime(issued.expiresAtUtc, language) })}
              </Typography>
            </Stack>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          <Button startIcon={<ContentCopyOutlined />} onClick={() => void copy()}>
            {t('tenantAdmin.common.copy')}
          </Button>
          <Button variant="contained" onClick={onClose}>
            {t('tenantAdmin.common.close')}
          </Button>
        </DialogActions>
      </Dialog>
    );
  }

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('tenant.payments.issueCodeTitle')} onClose={close} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('tenant.payments.issueCodeBody', { amount: formatFee(payment.amount, language) })}
          </Typography>
          {notEnabled && (
            <Alert severity="info">
              {t('tenant.payments.codeNotEnabledHint', {
                mode: t('tenantAdmin.refunds.ReceptionWithApprovalCode'),
              })}
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={close} disabled={issue.isPending} variant="outlined">
          {t('tenantAdmin.common.cancel')}
        </Button>
        <Button
          variant="contained"
          disabled={issue.isPending || notEnabled}
          onClick={() => issue.mutate(undefined, { onError: invalidateOnConflict })}
        >
          {issue.isPending ? t('common.loading') : t('tenant.payments.issueCodeConfirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Record the gateway transaction id reconciled with the payment
 * gateway (TenantAdmin) on a RequiresManualReview payment that has
 * none. Both fields are required by the backend validator; the id is
 * set once and cannot be changed afterwards.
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
  const invalidateOnConflict = useInvalidateOnConflict();
  const [transactionId, setTransactionId] = useState('');
  const [reason, setReason] = useState('');
  const record = useApiMutation({
    mutationFn: () => tenantPaymentApi.recordGatewayTransaction(payment.id, transactionId, reason),
    invalidate: [tenantPaymentKeys.all],
    success: 'tenant.payments.transactionRecorded',
    errorCodes: GATEWAY_TRANSACTION_ERRORS,
    onSuccess: onClose,
  });
  const close = () => {
    if (!record.isPending) onClose();
  };
  const valid = transactionId.trim().length > 0 && reason.trim().length > 0;

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('tenant.payments.recordTransaction')} onClose={close} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('tenant.payments.recordTransactionBody', { amount: formatFee(payment.amount, language) })}
          </Typography>
          {payment.manualReviewReason && (
            <Typography variant="body2" dir="auto">
              {t('consultation.payments.manualReviewReason')}: {payment.manualReviewReason}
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
        <Button onClick={close} disabled={record.isPending} variant="outlined">
          {t('tenantAdmin.common.cancel')}
        </Button>
        <Button
          variant="contained"
          disabled={!valid || record.isPending}
          onClick={() => record.mutate(undefined, { onError: invalidateOnConflict })}
        >
          {record.isPending ? t('common.loading') : t('tenant.payments.recordTransactionConfirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
