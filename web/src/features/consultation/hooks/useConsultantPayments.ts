import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import {
  approveRefundErrorKey,
  consultantPaymentApi,
  consultantPaymentKeys,
} from '../api/consultantPaymentApi';
import {
  resolvePaymentListQuery,
  type PaymentListQuery,
} from '@/features/admin/api/adminPaymentApi';

/**
 * The consultant's own payments — GET /api/consultations/payments,
 * newest first. The status filter lives in the query key (resolved,
 * so the key always matches what was actually sent): changing it
 * refetches the list. Thin wrapper, same pattern as
 * useAdminPayments.
 */
export function useConsultantPayments(query: PaymentListQuery = {}) {
  const resolved = resolvePaymentListQuery(query);
  return useQuery({
    queryKey: consultantPaymentKeys.list(resolved),
    // The API resolves the same query again, so the request always
    // matches the key (same input, same normalization).
    queryFn: () => consultantPaymentApi.listPayments(query),
  });
}

/**
 * Approve the refund of one of the consultant's own payments. On
 * success the list is invalidated (the row's status is now Refunded)
 * and a success toast shows. On a 409 the list is invalidated too —
 * the payment's status really did change underneath (already
 * refunded, or the gateway claim failed and reverted it), so the
 * stale row must not stay. On error the mapped friendly message is
 * toasted, or the raw error when nothing maps.
 */
export function useApproveRefund() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  const invalidate = () =>
    void queryClient.invalidateQueries({ queryKey: consultantPaymentKeys.all });
  return useMutation({
    mutationFn: ({ paymentId, reason }: { paymentId: string; reason: string | null }) =>
      consultantPaymentApi.approveRefund(paymentId, reason ?? undefined),
    onSuccess: () => {
      invalidate();
      notify(t('consultation.payments.approved'));
    },
    onError: (e) => {
      if (e instanceof ApiError && e.status === 409) invalidate();
      const key = approveRefundErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
