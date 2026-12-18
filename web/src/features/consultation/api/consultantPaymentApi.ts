import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import {
  resolvePaymentListQuery,
  type AdminPaymentResponse,
  type PaymentListQuery,
} from '@/features/admin/api/adminPaymentApi';

/**
 * Payments — consultant list + refund approval (repo backend 679a664,
 * `RefundEndpoints.cs`, group `/api/consultations/payments`, policy
 * "ClinicalStaff"). The list returns ONLY the logged-in consultant's
 * own consultation payments (`ReferenceModule == "Consultations"` and
 * `ProviderUserId == current user`); approve-refund is likewise
 * restricted to the owning consultant — anyone else's payment 403s
 * with FORBIDDEN. The response shape is the same
 * `AdminPaymentResponse` as the admin list (see adminPaymentApi.ts).
 *
 * The status filter behaves exactly like the admin list: no status
 * param = the backend default queue (RefundPending +
 * RequiresManualReview only).
 */
export interface ApproveRefundRequest {
  /** Optional — the backend falls back to the payment's refund / manual-review reason. */
  reason: string | null;
}

const base = '/consultations/payments';

/** Query keys for the consultant payments list. */
export const consultantPaymentKeys = {
  all: ['consultation', 'payments'] as const,
  list: (query: { status?: string; pageNumber: number; pageSize: number }) =>
    ['consultation', 'payments', 'list', query] as const,
} as const;

export const consultantPaymentApi = {
  /**
   * GET /api/consultations/payments — the consultant's own payments,
   * newest first. Same default-queue rule as the admin list (no status
   * param = RefundPending + RequiresManualReview only).
   */
  listPayments(query: PaymentListQuery = {}): Promise<PagedResult<AdminPaymentResponse>> {
    const { status, pageNumber, pageSize } = resolvePaymentListQuery(query);
    return apiFetch<PagedResult<AdminPaymentResponse>>(base, {
      query: { pageNumber, pageSize, status },
    });
  },

  /**
   * POST /api/consultations/payments/{paymentId}/approve-refund —
   * approves the refund of one of the consultant's own payments.
   * 200 with the updated AdminPaymentResponse (status Refunded).
   * The reason is optional: a blank reason sends null and the backend
   * falls back to the payment's refund / manual-review reason
   * (`RefundEndpoints.ExecuteAtomicRefundAsync`).
   */
  approveRefund(
    paymentId: string,
    reason?: string,
  ): Promise<AdminPaymentResponse> {
    const trimmed = reason?.trim();
    const body: ApproveRefundRequest = { reason: trimmed ? trimmed : null };
    return apiFetch<AdminPaymentResponse>(`${base}/${paymentId}/approve-refund`, {
      method: 'POST',
      body,
    });
  },
};

/**
 * Friendly error keys for approve-refund (repo backend 679a664,
 * `RefundEndpoints.ExecuteAtomicRefundAsync`): 404 PAYMENT_NOT_FOUND,
 * 403 FORBIDDEN (not the owning consultant), 409
 * PAYMENT_ALREADY_REFUNDED / INVALID_PAYMENT_STATE /
 * REFUND_GATEWAY_FAILED. A 401 means the session expired (the client
 * already tried its one refresh) — no payments key exists for it, so
 * it falls through to the raw message. Anything unmapped returns null
 * and the hook toasts the raw error.
 */
export function approveRefundErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 404) return 'consultation.payments.errors.notFound';
    if (e.status === 403) return 'consultation.payments.errors.forbidden';
    if (e.status === 409 && e.code === 'PAYMENT_ALREADY_REFUNDED')
      return 'consultation.payments.errors.alreadyRefunded';
    if (e.status === 409 && e.code === 'INVALID_PAYMENT_STATE')
      return 'consultation.payments.errors.invalidState';
    if (e.status === 409 && e.code === 'REFUND_GATEWAY_FAILED')
      return 'consultation.payments.errors.gatewayFailed';
  }
  return null;
}
