import { apiFetch } from '@/shared/api/client';
import type { ConsultantResponse, ConsultantSpecialization } from '@/features/consultation/api/consultantApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * SubscriptionStatus (`Erp.SharedKernel/Enums/SubscriptionStatus.cs`) —
 * DEPRECATED for consultants: the provision endpoint still accepts it and
 * maps Active/Pending to account status Active, Suspended/Expired to
 * Suspended (`AdminConsultantEndpoints.MapLegacyStatus`). The consultant
 * profile displays the same values through `consultantSubscriptionLabel`
 * (PharmacistProfileForm.tsx).
 */
export type AdminSubscriptionStatus = 'Pending' | 'Active' | 'Suspended' | 'Expired';

export const ADMIN_SUBSCRIPTION_STATUSES: readonly AdminSubscriptionStatus[] = [
  'Pending',
  'Active',
  'Suspended',
  'Expired',
] as const;

/**
 * ProvisionConsultantRequest (repo backend 679a664,
 * `AdminConsultantEndpoints.cs`). Field names are camelCase, like every
 * other request in this console. `tenantId` is ALWAYS null here:
 * SuperAdmin is platform-wide (`tenantId: null`), so there is no tenant
 * picker on the form — the value is sent explicitly, never omitted.
 * `subscriptionExpiresAtUtc` is an ISO string when set, null otherwise.
 */
export interface ProvisionConsultantRequest {
  email: string;
  phoneNumber: string;
  password: string;
  fullName: string;
  syndicateLicenseNumber: string;
  specialization: ConsultantSpecialization;
  consultationFee: number;
  subscriptionStatus: AdminSubscriptionStatus;
  subscriptionExpiresAtUtc: string | null;
  bio: string | null;
  licenseDocumentUrl: string | null;
  tenantId: null;
  autoApprove: boolean;
  reason: string | null;
  /** Required by the backend validator: 0–100, at most 2 decimals. */
  commissionPercent: number;
}

const base = '/admin/consultants';

/** Query keys for the admin consultant list (same shape as consultationKeys). */
export const adminKeys = {
  list: ['admin', 'consultants', 'list'] as const,
} as const;

/**
 * ConsultantAccountStatus (`Erp.SharedKernel/Enums/ConsultantAccountStatus.cs`)
 * — consultants have no subscription any more: payment no longer gates
 * them, the platform admin only suspends or reactivates the account.
 */
export type ConsultantAccountStatus = 'Active' | 'Suspended';

export const CONSULTANT_ACCOUNT_STATUSES: readonly ConsultantAccountStatus[] = ['Active', 'Suspended'] as const;

/**
 * The admin consultant row: ConsultantResponse plus the account-status
 * fields `ConsultantEndpoints.MapProfile` returns (`accountStatus`,
 * `statusReason`, `statusChangedAtUtc`). The legacy `subscriptionStatus`
 * now carries the same account status string and the expiry is always null.
 */
export interface AdminConsultantResponse extends ConsultantResponse {
  accountStatus?: ConsultantAccountStatus;
  statusReason?: string | null;
  statusChangedAtUtc?: string | null;
}

/** The account status of a row; falls back to the legacy field, which the backend fills with the same value. */
export function consultantAccountStatusOf(c: AdminConsultantResponse): ConsultantAccountStatus {
  const value = c.accountStatus ?? c.subscriptionStatus;
  return value === 'Suspended' || value === 'Expired' ? 'Suspended' : 'Active';
}

/**
 * List query for GET /api/admin/consultants. The backend takes
 * `PagedRequest` ([AsParameters], `Erp.SharedKernel/Pagination/
 * PagedRequest.cs`): pageNumber (default 1, min 1) and pageSize
 * (default 10, max 100). The console mirrors resolveListQuery's
 * clamping and uses a 20-row page. `specialization` / `accountStatus`
 * are server-side filters (`AdminConsultantEndpoints.cs` GetConsultants)
 * — sent only when set. The deprecated `subscriptionStatus` alias is
 * never sent.
 */
export interface AdminConsultantListQuery {
  pageNumber?: number;
  pageSize?: number;
  specialization?: ConsultantSpecialization;
  accountStatus?: ConsultantAccountStatus;
}

export function resolveAdminConsultantListQuery(query: AdminConsultantListQuery = {}): {
  pageNumber: number;
  pageSize: number;
  specialization?: ConsultantSpecialization;
  accountStatus?: ConsultantAccountStatus;
} {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
    ...(query.specialization ? { specialization: query.specialization } : {}),
    ...(query.accountStatus ? { accountStatus: query.accountStatus } : {}),
  };
}

/**
 * UpdateConsultantStatusRequest (`AdminConsultantEndpoints.cs`):
 * `status` Active | Suspended, `reason` REQUIRED (≤1000 —
 * UpdateConsultantStatusRequestValidator). Audited; the consultant is
 * notified (CONSULTANT_STATUS_UPDATED). Setting the current status again
 * changes nothing.
 */
export interface UpdateConsultantStatusRequest {
  status: ConsultantAccountStatus;
  reason: string;
}

/**
 * @deprecated UpdateConsultantSubscriptionRequest — the backend keeps
 * PATCH /subscription only as an alias: Active/Pending map to account
 * status Active, Suspended/Expired to Suspended, and the expiry is
 * ignored. Use UpdateConsultantStatusRequest.
 */
export interface UpdateConsultantSubscriptionRequest {
  subscriptionStatus: AdminSubscriptionStatus;
  subscriptionExpiresAtUtc: string | null;
  reason: string;
}

/**
 * VerifyConsultantRequest (`AdminConsultantEndpoints.cs`,
 * `VerifyConsultantRequest(bool Approve, string Reason)`). The reason is
 * REQUIRED for approve AND reject (`VerifyConsultantRequestValidator` →
 * RequiredReason, ≤1000) and is written to the audit log.
 */
export interface VerifyConsultantRequest {
  approve: boolean;
  reason: string;
}

export const adminConsultantApi = {
  /**
   * POST /api/admin/consultants — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). 201 Created with the new ConsultantResponse
   * (same shape as the consultant profile GET). Errors use the standard
   * envelope: 400 VALIDATION_ERROR (missing required field), 400
   * INVALID_AMOUNT (negative fee), 409 LICENSE_ALREADY_EXISTS /
   * EMAIL_ALREADY_EXISTS / PHONE_ALREADY_EXISTS, 404 TENANT_NOT_FOUND.
   * AutoApprove=true approves the profile and sets availability true
   * immediately (the backend does both in the same request).
   */
  provisionConsultant(request: ProvisionConsultantRequest): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(base, { method: 'POST', body: request });
  },

  /**
   * GET /api/admin/consultants — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). Returns PagedResult<ConsultantResponse>,
   * ordered by CreatedAt descending (newest first) — this IS the record
   * of what the SuperAdmin added. The response carries NO email, phone
   * or created-date: the history page shows only the fields the backend
   * returns (name, license, specialization, fee, account status with its
   * reason and change date, verification status, availability). Errors use the standard envelope.
   */
  listConsultants(query: AdminConsultantListQuery = {}): Promise<PagedResult<AdminConsultantResponse>> {
    const { pageNumber, pageSize, specialization, accountStatus } =
      resolveAdminConsultantListQuery(query);
    return apiFetch<PagedResult<AdminConsultantResponse>>(base, {
      query: {
        pageNumber,
        pageSize,
        ...(specialization ? { specialization } : {}),
        ...(accountStatus ? { accountStatus } : {}),
      },
    });
  },

  /**
   * PATCH /api/admin/consultants/{consultantId}/status — SuperAdmin only.
   * 200 with the updated ConsultantResponse; 400 VALIDATION_ERROR (empty
   * reason), 404 CONSULTANT_NOT_FOUND.
   */
  updateConsultantStatus(
    consultantId: string,
    request: UpdateConsultantStatusRequest,
  ): Promise<AdminConsultantResponse> {
    return apiFetch<AdminConsultantResponse>(`${base}/${consultantId}/status`, {
      method: 'PATCH',
      body: request,
    });
  },

  /**
   * @deprecated PATCH /api/admin/consultants/{consultantId}/subscription
   * — a backend alias of PATCH /status (see UpdateConsultantSubscriptionRequest).
   * The console calls updateConsultantStatus; this stays only for
   * `hooks/useAdminConsultants.ts` (useUpdateConsultantSubscription),
   * which has no remaining caller.
   */
  updateConsultantSubscription(
    consultantId: string,
    request: UpdateConsultantSubscriptionRequest,
  ): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(`${base}/${consultantId}/subscription`, {
      method: 'PATCH',
      body: request,
    });
  },

  /**
   * POST /api/admin/consultants/{consultantId}/verify — license
   * verification (approve / reject), `AdminConsultantEndpoints.cs`,
   * SuperAdmin policy. 200 with the updated ConsultantResponse; 400
   * VALIDATION_ERROR (empty reason), 404 CONSULTANT_NOT_FOUND. Approve
   * sets VerificationStatus Approved + availability true; reject sets
   * Rejected + availability false. There is no state guard, so a rejected
   * or suspended profile can be verified again.
   */
  verifyConsultant(
    consultantId: string,
    request: VerifyConsultantRequest,
  ): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(`${base}/${consultantId}/verify`, {
      method: 'POST',
      body: request,
    });
  },
};
