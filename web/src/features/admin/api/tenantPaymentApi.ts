import { apiFetch } from '@/shared/api/client';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import {
  resolvePaymentListQuery,
  type AdminPaymentResponse,
  type PaymentListQuery,
} from '@/features/admin/api/adminPaymentApi';

/**
 * Payments — tenant list + refund approval (backend `RefundEndpoints.cs`,
 * group `/api/tenant/payments`, module gate HospitalBookings; writes stay
 * allowed while the module is read-only). The list is scoped strictly to
 * the caller's TenantId AND `ReferenceModule == "HospitalBookings"` —
 * consultation payments are NOT here (those live under
 * `/api/consultations/payments`, see consultantPaymentApi.ts). The
 * response shape is the same `AdminPaymentResponse` as the admin /
 * consultant lists (see adminPaymentApi.ts).
 *
 * Policies (backend `Program.cs`):
 * - list + approve-refund: `TenantRefundApprove` = TenantAdmin, Reception.
 *   For Reception the tenant's `RefundApprovalMode` decides in the handler:
 *   AdminOnly → 403 REFUND_APPROVAL_NOT_PERMITTED; ReceptionWithApprovalCode
 *   → a one-time approval code is required. TenantAdmin never needs a code.
 * - approval-codes: `RefundCodeIssuer` = TenantAdmin, or Doctor/Nurse with
 *   the per-user grant (`RefundApprovalEndpoints.cs`).
 * - gateway-transaction: `TenantAdmin` only.
 *
 * The status filter behaves exactly like the other lists: no status
 * param = the backend default queue (RefundPending +
 * RequiresManualReview only, `ParseStatusFilter`).
 */
const base = '/tenant/payments';

/** Backend validator `ApproveRefundRequestValidator`: approval code ≤ 16 chars. */
export const APPROVAL_CODE_MAX_LENGTH = 16;
/** Backend validator `RecordGatewayTransactionRequestValidator`: id ≤ 128 chars. */
export const GATEWAY_TRANSACTION_ID_MAX_LENGTH = 128;
/** Backend `RequiredReason` / `OptionalReason`: ≤ 1000 chars. */
export const PAYMENT_REASON_MAX_LENGTH = 1000;

/** Body of POST /api/tenant/payments/{id}/approve-refund (`RefundEndpoints.ApproveRefundRequest`). */
export interface TenantApproveRefundRequest {
  /** Optional — the backend falls back to the payment's refund / manual-review reason. */
  reason: string | null;
  /** Only sent when given; required only for Reception in ReceptionWithApprovalCode mode. */
  approvalCode?: string;
}

/** 201 body of POST /api/tenant/payments/{id}/approval-codes (`RefundApprovalCodeResponse`). */
export interface TenantRefundApprovalCode {
  codeId: string;
  paymentId: string;
  /** 6 digits — returned once, never stored in plain text by the backend. */
  code: string;
  /** Issued + 5 minutes. */
  expiresAtUtc: string;
}

/** Body of POST /api/tenant/payments/{id}/gateway-transaction (`RecordGatewayTransactionRequest`). */
export interface RecordGatewayTransactionRequest {
  gatewayTransactionId: string;
  reason: string;
}

/** Query keys for the tenant payments list. */
export const tenantPaymentKeys = {
  all: ['tenant', 'payments'] as const,
  list: (query: { status?: string; pageNumber: number; pageSize: number }) =>
    ['tenant', 'payments', 'list', query] as const,
} as const;

export const tenantPaymentApi = {
  /**
   * GET /api/tenant/payments — TenantAdmin / Reception, scoped to the
   * caller's tenant and HospitalBookings payments, newest first.
   * Same default-queue rule as the other lists (no status param =
   * RefundPending + RequiresManualReview only).
   */
  listPayments(query: PaymentListQuery = {}): Promise<PagedResult<AdminPaymentResponse>> {
    const { status, pageNumber, pageSize } = resolvePaymentListQuery(query);
    return apiFetch<PagedResult<AdminPaymentResponse>>(base, {
      query: { pageNumber, pageSize, status },
    });
  },

  /**
   * POST /api/tenant/payments/{paymentId}/approve-refund — approves
   * the refund of one of the tenant's HospitalBookings payments
   * (RefundPending or RequiresManualReview, with a gateway transaction
   * id). 200 with the updated AdminPaymentResponse (status Refunded).
   * The reason is optional: a blank reason sends null and the backend
   * falls back to the payment's refund / manual-review reason. The
   * approval code is sent only when one was typed (trimmed) — the
   * backend checks it only for Reception in ReceptionWithApprovalCode
   * mode (max 5 failed attempts per code).
   */
  approveRefund(
    paymentId: string,
    reason?: string,
    approvalCode?: string,
  ): Promise<AdminPaymentResponse> {
    const trimmed = reason?.trim();
    const code = approvalCode?.trim();
    const body: TenantApproveRefundRequest = { reason: trimmed ? trimmed : null };
    if (code) body.approvalCode = code;
    return apiFetch<AdminPaymentResponse>(`${base}/${paymentId}/approve-refund`, {
      method: 'POST',
      body,
    });
  },

  /**
   * POST /api/tenant/payments/{paymentId}/approval-codes — issues a
   * one-time 6-digit refund approval code for Reception (no body;
   * 201). Only when the tenant mode is ReceptionWithApprovalCode (else
   * 409 APPROVAL_CODE_NOT_ENABLED) and the payment is RefundPending /
   * RequiresManualReview (else 409 INVALID_PAYMENT_STATE). Issuing
   * revokes any previous live code for that payment.
   */
  issueApprovalCode(paymentId: string): Promise<TenantRefundApprovalCode> {
    return apiFetch<TenantRefundApprovalCode>(`${base}/${paymentId}/approval-codes`, {
      method: 'POST',
    });
  },

  /**
   * POST /api/tenant/payments/{paymentId}/gateway-transaction —
   * TenantAdmin records the transaction id reconciled with the gateway
   * on a RequiresManualReview payment that has none. Both fields are
   * required (trimmed). 200 with the updated AdminPaymentResponse.
   * Errors: 404 PAYMENT_NOT_FOUND; 409 PAYMENT_TRANSACTION_ID_ALREADY_SET
   * / INVALID_PAYMENT_STATE / DUPLICATE_RESOURCE (id on another payment).
   */
  recordGatewayTransaction(
    paymentId: string,
    gatewayTransactionId: string,
    reason: string,
  ): Promise<AdminPaymentResponse> {
    const body: RecordGatewayTransactionRequest = {
      gatewayTransactionId: gatewayTransactionId.trim(),
      reason: reason.trim(),
    };
    return apiFetch<AdminPaymentResponse>(`${base}/${paymentId}/gateway-transaction`, {
      method: 'POST',
      body,
    });
  },
};

/*
 * approval-codes errors (PAYMENT_NOT_FOUND, INVALID_PAYMENT_STATE,
 * APPROVAL_CODE_NOT_ENABLED) are already in TENANT_ADMIN_ERRORS.
 */

/**
 * approve-refund error codes → i18n keys (backend
 * `RefundEndpoints.ApproveTenantRefund` / `ExecuteAtomicRefundAsync`).
 * Branches on `code`, never on the status alone: four different 403s
 * mean four different things here.
 */
export const TENANT_REFUND_ERRORS: Record<string, string> = {
  PAYMENT_NOT_FOUND: 'consultation.payments.errors.notFound',
  FORBIDDEN: 'consultation.payments.errors.forbidden',
  PAYMENT_ALREADY_REFUNDED: 'consultation.payments.errors.alreadyRefunded',
  INVALID_PAYMENT_STATE: 'consultation.payments.errors.invalidState',
  REFUND_GATEWAY_FAILED: 'consultation.payments.errors.gatewayFailed',
  REFUND_APPROVAL_NOT_PERMITTED: 'tenant.payments.errors.approvalNotPermitted',
  APPROVAL_CODE_REQUIRED: 'tenant.payments.errors.approvalCodeRequired',
  INVALID_APPROVAL_CODE: 'tenant.payments.errors.invalidApprovalCode',
  APPROVAL_CODE_LOCKED: 'tenant.payments.errors.approvalCodeLocked',
  PAYMENT_TRANSACTION_ID_MISSING: 'tenant.payments.errors.transactionIdMissing',
  PAYMENTS_UNAVAILABLE: 'tenant.payments.errors.paymentsUnavailable',
};

/** gateway-transaction error codes → i18n keys (`RefundEndpoints.RecordGatewayTransactionAsync`). */
export const GATEWAY_TRANSACTION_ERRORS: Record<string, string> = {
  ...TENANT_ADMIN_ERRORS,
  PAYMENT_TRANSACTION_ID_ALREADY_SET: 'tenant.payments.errors.transactionIdAlreadySet',
  INVALID_PAYMENT_STATE: 'tenant.payments.errors.notInManualReview',
  DUPLICATE_RESOURCE: 'tenant.payments.errors.transactionIdInUse',
};
