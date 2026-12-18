import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { StatusTone } from '@/shared/types/common';

/**
 * Payments — admin list (repo backend 679a664,
 * `AdminPaymentEndpoints.cs`, `GET /api/admin/payments`, policy
 * "SuperAdmin"). The consultant list + approve-refund live in
 * `features/consultation/api/consultantPaymentApi.ts` and reuse the
 * types here — the backend returns the SAME `AdminPaymentResponse`
 * shape on both lists.
 *
 * `AdminPaymentResponse` field names are the backend record's
 * (PascalCase in C#, camelCase over the wire): `id, patientId,
 * patientName, tenantId, providerUserId, referenceEntityId,
 * referenceModule, amount, currency, gatewayProvider,
 * gatewayTransactionId, status, refundReferenceId, refundReason,
 * refundedAtUtc, refundApprovedByUserId, manualReviewReason,
 * createdAtUtc, paidAtUtc`. `patientName` is enriched server-side
 * from the patient record — null when the patient is gone.
 *
 * There is NO approve-refund endpoint for SuperAdmin (the backend
 * would 404). Refund approval is the owning consultant's (`POST
 * /api/consultations/payments/{id}/approve-refund`, see
 * consultantPaymentApi.ts), or the organization admin's for booking
 * payments. The one SuperAdmin write is recording the gateway
 * transaction id of a CONSULTATION payment (they settle in the
 * platform's gateway account): `POST /api/admin/payments/{paymentId}/
 * gateway-transaction` (`RefundEndpoints.RecordPlatformGatewayTransaction`).
 */
export type PaymentStatus =
  | 'Pending'
  | 'Paid'
  | 'Completed'
  | 'Failed'
  | 'RefundPending'
  | 'Refunding'
  | 'Refunded'
  | 'RequiresManualReview';

export const PAYMENT_STATUSES: readonly PaymentStatus[] = [
  'Pending',
  'Paid',
  'Completed',
  'Failed',
  'RefundPending',
  'Refunding',
  'Refunded',
  'RequiresManualReview',
] as const;

export interface AdminPaymentResponse {
  id: string;
  patientId: string;
  patientName: string | null;
  tenantId: string | null;
  providerUserId: string | null;
  referenceEntityId: string;
  referenceModule: string;
  amount: number;
  currency: string;
  gatewayProvider: string;
  gatewayTransactionId: string | null;
  status: PaymentStatus;
  refundReferenceId: string | null;
  refundReason: string | null;
  refundedAtUtc: string | null;
  refundApprovedByUserId: string | null;
  manualReviewReason: string | null;
  createdAtUtc: string;
  paidAtUtc: string | null;
}

/**
 * StatusBadge tone per payment status — shared by both payments
 * pages (the label key prefix differs: `admin.payments.statuses.*`
 * vs `consultation.payments.statuses.*`).
 */
export const paymentStatusTone: Record<PaymentStatus, StatusTone> = {
  Pending: 'neutral',
  Paid: 'success',
  Completed: 'success',
  Failed: 'error',
  RefundPending: 'warning',
  Refunding: 'neutral',
  Refunded: 'success',
  RequiresManualReview: 'warning',
};

/**
 * The status filter. `'default'` is the backend's default queue —
 * NO status param is sent and the server answers RefundPending +
 * RequiresManualReview only (`ParseStatusFilter`, empty status).
 * `'all'` sends every status name, comma-separated, so the list
 * shows the whole ledger. A single status sends just its name.
 */
export type PaymentStatusFilter = 'default' | 'all' | PaymentStatus;

export interface PaymentListQuery {
  statusFilter?: PaymentStatusFilter;
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedPaymentListQuery {
  /** Undefined = send NO status param (the backend default queue). */
  status?: string;
  pageNumber: number;
  pageSize: number;
}

/**
 * One normalization for both the request and the query key, so the
 * key always matches what was actually sent. pageNumber >= 1,
 * pageSize clamped 1–50 (same rule as the other list queries).
 */
export function resolvePaymentListQuery(query: PaymentListQuery = {}): ResolvedPaymentListQuery {
  const filter = query.statusFilter ?? 'default';
  return {
    status:
      filter === 'default'
        ? undefined
        : filter === 'all'
          ? [...PAYMENT_STATUSES].join(',')
          : filter,
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
  };
}

/** Query keys for the admin payments list. */
export const adminPaymentKeys = {
  all: ['admin', 'payments'] as const,
  list: (query: ResolvedPaymentListQuery) => ['admin', 'payments', 'list', query] as const,
} as const;

const base = '/admin/payments';

export const adminPaymentApi = {
  /**
   * GET /api/admin/payments — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). Returns PagedResult<AdminPaymentResponse>,
   * ordered by CreatedAt descending (newest first). With no status
   * filter the server answers ONLY RefundPending + RequiresManualReview
   * — the queue that needs attention. Errors use the standard envelope.
   */
  listPayments(query: PaymentListQuery = {}): Promise<PagedResult<AdminPaymentResponse>> {
    const { status, pageNumber, pageSize } = resolvePaymentListQuery(query);
    return apiFetch<PagedResult<AdminPaymentResponse>>(base, {
      query: { pageNumber, pageSize, status },
    });
  },

  /**
   * POST /api/admin/payments/{paymentId}/gateway-transaction — SuperAdmin
   * records the transaction id reconciled with the platform's gateway on a
   * Consultations payment in RequiresManualReview that has none (backend
   * scope `ReferenceModule == "Consultations"`; any other payment reads as
   * 404 PAYMENT_NOT_FOUND). Both fields required (validator: id ≤ 128,
   * reason ≤ 1000), trimmed. 200 with the updated AdminPaymentResponse.
   * Errors: 404 PAYMENT_NOT_FOUND; 409 PAYMENT_TRANSACTION_ID_ALREADY_SET /
   * INVALID_PAYMENT_STATE / DUPLICATE_RESOURCE (id on another payment).
   */
  recordGatewayTransaction(
    paymentId: string,
    gatewayTransactionId: string,
    reason: string,
  ): Promise<AdminPaymentResponse> {
    return apiFetch<AdminPaymentResponse>(`${base}/${paymentId}/gateway-transaction`, {
      method: 'POST',
      body: { gatewayTransactionId: gatewayTransactionId.trim(), reason: reason.trim() },
    });
  },
};

/**
 * Whether the SuperAdmin may record a gateway transaction on this payment
 * (mirrors the backend checks): a Consultations payment, in
 * RequiresManualReview, with no transaction id yet.
 */
export function canRecordPlatformTransaction(p: AdminPaymentResponse): boolean {
  return (
    p.referenceModule === 'Consultations' &&
    p.status === 'RequiresManualReview' &&
    // The backend refuses any non-null id (409 PAYMENT_TRANSACTION_ID_ALREADY_SET), even a blank one.
    p.gatewayTransactionId == null
  );
}
