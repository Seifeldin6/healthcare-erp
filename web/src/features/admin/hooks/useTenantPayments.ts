import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import { approveRefundErrorKey } from '@/features/consultation/api/consultantPaymentApi';
import {
  resolvePaymentListQuery,
  type PaymentListQuery,
} from '@/features/admin/api/adminPaymentApi';
import { tenantPaymentApi, tenantPaymentKeys } from '../api/tenantPaymentApi';

/**
 * The tenant's HospitalBookings payments — GET /api/tenant/payments,
 * newest first. The status filter lives in the query key (resolved,
 * so the key always matches what was actually sent): changing it
 * refetches the list. Thin wrapper, same pattern as
 * useConsultantPayments.
 */
export function useTenantPayments(query: PaymentListQuery = {}) {
  const resolved = resolvePaymentListQuery(query);
  return useQuery({
    queryKey: tenantPaymentKeys.list(resolved),
    // The API resolves the same query again, so the request always
    // matches the key (same input, same normalization).
    queryFn: () => tenantPaymentApi.listPayments(query),
  });
}

/**
 * Approve the refund of one of the tenant's HospitalBookings
 * payments. On success the list is invalidated (the row's status is
 * now Refunded) and a success toast shows. On a 409 the list is
 * invalidated too — the payment's status really did change
 * underneath (already refunded, or the gateway claim failed and
 * reverted it), so the stale row must not stay. On error the mapped
 * friendly message is toasted, or the raw error when nothing maps.
 */
export function useApproveTenantRefund() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  const invalidate = () =>
    void queryClient.invalidateQueries({ queryKey: tenantPaymentKeys.all });
  return useMutation({
    mutationFn: ({ paymentId, reason }: { paymentId: string; reason: string | null }) =>
      tenantPaymentApi.approveRefund(paymentId, reason ?? undefined),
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
