import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { AdminSubscriptionStatus } from './adminConsultantApi';
import type { AdminUserResponse } from './adminUserApi';
import type { SubscriptionPaymentResponse, TenantSubscriptionResponse } from './tenantAdminApi';

export type { SubscriptionModuleResponse, SubscriptionPaymentLineResponse, TenantSubscriptionResponse } from './tenantAdminApi';

/**
 * TenantType (`Erp.Modules.Core/Enums/TenantType.cs`) — the three values the tenant endpoints accept.
 */
export type TenantType = 'Hospital' | 'Clinic' | 'Pharmacy';

export const TENANT_TYPES: readonly TenantType[] = ['Hospital', 'Clinic', 'Pharmacy'] as const;

/**
 * SubscriptionPlan (`Erp.SharedKernel/Enums/SubscriptionPlan.cs`) — the
 * names of the three seeded billing plans.
 */
export type SubscriptionPlan = 'Basic' | 'Pro' | 'Enterprise';

export const SUBSCRIPTION_PLANS: readonly SubscriptionPlan[] = ['Basic', 'Pro', 'Enterprise'] as const;

/**
 * TenantResponse (`AdminEndpoints.cs`). The enum fields arrive as
 * strings, newest first from the list. `subscriptionPlan` is the code
 * of the tenant's billing plan (`TenantPlan.Code`): the three seeded
 * plans use the SubscriptionPlan names, but a plan created through
 * /api/admin/billing/plans can carry any code, so callers must fall
 * back to the raw code when it is not one of SUBSCRIPTION_PLANS.
 */
export interface TenantResponse {
  id: string;
  name: string;
  tenantType: TenantType;
  subscriptionPlan: SubscriptionPlan;
  subscriptionStatus: AdminSubscriptionStatus;
  subscriptionExpiresAtUtc: string | null;
  isActive: boolean;
  createdAtUtc: string;
}

/** 201 body of POST /api/admin/tenants — the tenant + its initial TenantAdmin. */
export interface TenantProvisionedResponse {
  tenant: TenantResponse;
  adminUser: AdminUserResponse;
}

/**
 * CreateTenantRequest (`AdminEndpoints.cs`, a compatibility adapter
 * over the billing model): the plan name maps to the seeded plan with
 * that code (or the default plan), the status/expiry become the
 * initial module rows. `subscriptionStatus` defaults to Active
 * server-side and `subscriptionExpiresAtUtc` to null; the console
 * always sends both explicitly. `enabledModulesJson` null uses the
 * backend's default module set. `reason` is the optional audit reason.
 */
export interface CreateTenantRequest {
  name: string;
  tenantType: TenantType;
  subscriptionPlan: SubscriptionPlan;
  adminEmail: string;
  adminPhoneNumber: string;
  adminPassword: string;
  adminFullName: string;
  subscriptionStatus: AdminSubscriptionStatus;
  subscriptionExpiresAtUtc: string | null;
  enabledModulesJson: string | null;
  reason: string | null;
}

/**
 * UpdateTenantSubscriptionRequest (`AdminEndpoints.cs`) — the
 * DEPRECATED manual-subscription adapter: a status maps to resume /
 * pending / suspend / expire, a plan to a plan change, an expiry to a
 * manual paid-through date on every module. New screens use the billing
 * routes (TenantSubscriptionAdminPage). `reason` is REQUIRED (400
 * VALIDATION_ERROR when empty); `subscriptionPlan` null keeps the plan.
 */
export interface UpdateTenantSubscriptionRequest {
  subscriptionStatus: AdminSubscriptionStatus;
  subscriptionPlan?: SubscriptionPlan;
  subscriptionExpiresAtUtc?: string | null;
  reason: string;
}

/** PATCH /api/admin/tenants/{id}/status — `reason` is required (max 1000). */
export interface UpdateTenantStatusRequest {
  isActive: boolean;
  reason: string;
}

/** 200 body of POST /api/admin/tenants/{id}/provision. */
export interface TenantReprovisionResponse {
  tenantId: string;
  eventId: string;
}

/** BillingPeriod (`Erp.Modules.Core/Enums/BillingEnums.cs`). */
export type BillingPeriod = 'Monthly' | 'Yearly';
export const BILLING_PERIODS: readonly BillingPeriod[] = ['Monthly', 'Yearly'] as const;

/** SubscriptionPaymentMethod (`BillingEnums.cs`). */
export type SubscriptionPaymentMethod = 'Cash' | 'BankTransfer' | 'Cheque' | 'Other';
export const SUBSCRIPTION_PAYMENT_METHODS: readonly SubscriptionPaymentMethod[] = ['Cash', 'BankTransfer', 'Cheque', 'Other'] as const;

/**
 * Limits of RecordSubscriptionPaymentRequestValidator (`BillingRules`):
 * 1–10 lines, 1–36 periods per line, amounts up to 100,000,000 with at
 * most two decimals, reference ≤ 200, notes ≤ 1000, reason ≤ 1000.
 */
export const PAYMENT_LIMITS = {
  maxLines: 10,
  maxPeriods: 36,
  maxAmount: 100_000_000,
  referenceMax: 200,
  notesMax: 1000,
  reasonMax: 1000,
} as const;

/** The admin payment view also carries the platform's internal notes. */
export interface AdminSubscriptionPaymentResponse extends SubscriptionPaymentResponse {
  notes: string | null;
}

/**
 * SubscriptionPaymentLineRequest (`BillingEndpoints.cs`). The module
 * must be sellable to the tenant's type and unique within the payment;
 * the server prices it from the current ModulePrice of the period ×
 * `periodsCount`. `discountAmount` / `agreedAmount` are optional; when
 * both are sent they must agree (agreed = list − discount).
 */
export interface SubscriptionPaymentLineRequest {
  module: string;
  billingPeriod: BillingPeriod;
  periodsCount: number;
  discountAmount?: number | null;
  agreedAmount?: number | null;
}

/**
 * RecordSubscriptionPaymentRequest. `amountReceived` must equal the sum
 * of the lines' agreed amounts (INVALID_AMOUNT otherwise);
 * `receivedAtUtc` may not be in the future. `id` is optional and left
 * out here (the Idempotency-Key header already protects retries).
 */
export interface RecordSubscriptionPaymentRequest {
  amountReceived: number;
  method: SubscriptionPaymentMethod;
  receivedAtUtc: string;
  lines: SubscriptionPaymentLineRequest[];
  reference?: string | null;
  notes?: string | null;
  reason?: string | null;
}

/** 201 body of POST .../subscription/payments. */
export interface RecordSubscriptionPaymentResponse {
  payment: AdminSubscriptionPaymentResponse;
  subscription: TenantSubscriptionResponse;
}

/** TenantPlanResponse (`BillingEndpoints.cs`); null limits = platform default / unlimited. */
export interface TenantPlanResponse {
  id: string;
  code: string;
  name: string;
  storageQuotaBytes: number | null;
  uploadsPerMinutePerTenant: number | null;
  uploadsPerMinutePerUser: number | null;
  maxBranches: number | null;
  maxActiveStaff: number | null;
  maxBeds: number | null;
  isDefault: boolean;
  effectiveStorageQuotaBytes: number;
  effectiveUploadsPerMinutePerTenant: number;
  effectiveUploadsPerMinutePerUser: number;
}

/** ModulePriceResponse — the current price of a module for one billing period. */
export interface ModulePriceResponse {
  id: string;
  module: string;
  billingPeriod: BillingPeriod;
  amount: number;
  effectiveFromUtc: string;
  effectiveToUtc: string | null;
}

/** One entry of the sellable-module catalog (`ModuleCatalog`) with its current prices. */
export interface ModuleCatalogEntryResponse {
  name: string;
  requires: string[];
  allowedTenantTypes: TenantType[];
  isBuilt: boolean;
  currentMonthly: ModulePriceResponse | null;
  currentYearly: ModulePriceResponse | null;
}

/** GET /api/admin/billing/module-prices. */
export interface ModulePriceOverviewResponse {
  currency: string;
  modules: ModuleCatalogEntryResponse[];
}

const base = '/admin/tenants';

/** Query keys for the admin tenant screens (same shape as consultationKeys). */
export const adminTenantKeys = {
  all: ['admin', 'tenants'] as const,
  list: ['admin', 'tenants', 'list'] as const,
  subscription: (tenantId: string) => ['admin', 'tenants', 'subscription', tenantId] as const,
  payments: (tenantId: string, pageNumber: number) => ['admin', 'tenants', 'subscription', tenantId, 'payments', pageNumber] as const,
  plans: ['admin', 'billing', 'plans', 'all'] as const,
  modulePrices: ['admin', 'billing', 'module-prices'] as const,
} as const;

/**
 * List query for GET /api/admin/tenants. The backend takes
 * `PagedRequest` ([AsParameters]) plus optional `subscriptionStatus`
 * and `tenantType` query filters (server-side). Page clamping mirrors
 * `resolveAdminConsultantListQuery` (page 1, 20 rows, max 50).
 */
export interface AdminTenantListQuery {
  pageNumber?: number;
  pageSize?: number;
  subscriptionStatus?: AdminSubscriptionStatus;
  tenantType?: TenantType;
}

export function resolveAdminTenantListQuery(query: AdminTenantListQuery = {}): {
  pageNumber: number;
  pageSize: number;
  subscriptionStatus?: AdminSubscriptionStatus;
  tenantType?: TenantType;
} {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
    subscriptionStatus: query.subscriptionStatus,
    tenantType: query.tenantType,
  };
}

export const adminTenantApi = {
  /**
   * GET /api/admin/tenants — SuperAdmin only (the backend enforces
   * the "SuperAdmin" policy). Returns PagedResult<TenantResponse>,
   * ordered by CreatedAt descending (newest first). Errors use the
   * standard envelope.
   */
  listTenants(query: AdminTenantListQuery = {}): Promise<PagedResult<TenantResponse>> {
    const resolved = resolveAdminTenantListQuery(query);
    return apiFetch<PagedResult<TenantResponse>>(base, {
      query: {
        pageNumber: resolved.pageNumber,
        pageSize: resolved.pageSize,
        ...(resolved.subscriptionStatus ? { subscriptionStatus: resolved.subscriptionStatus } : {}),
        ...(resolved.tenantType ? { tenantType: resolved.tenantType } : {}),
      },
    });
  },

  /**
   * POST /api/admin/tenants — SuperAdmin only. Creates the tenant AND
   * its initial TenantAdmin in one transaction. 201
   * TenantProvisionedResponse. Errors: 400 VALIDATION_ERROR (name or
   * any admin field empty), 404 PLAN_NOT_FOUND, 409
   * EMAIL_ALREADY_EXISTS / PHONE_ALREADY_EXISTS (the initial
   * TenantAdmin's email/phone).
   */
  createTenant(request: CreateTenantRequest): Promise<TenantProvisionedResponse> {
    return apiFetch<TenantProvisionedResponse>(base, { method: 'POST', body: request });
  },

  /**
   * PATCH /api/admin/tenants/{tenantId}/subscription — SuperAdmin
   * only (deprecated adapter, see UpdateTenantSubscriptionRequest). 200
   * TenantResponse. Errors: 400 VALIDATION_ERROR when `reason` is
   * empty, 404 TENANT_NOT_FOUND / PLAN_NOT_FOUND.
   */
  updateTenantSubscription(
    tenantId: string,
    request: UpdateTenantSubscriptionRequest,
  ): Promise<TenantResponse> {
    return apiFetch<TenantResponse>(`${base}/${tenantId}/subscription`, {
      method: 'PATCH',
      body: request,
    });
  },

  /**
   * PATCH /api/admin/tenants/{tenantId}/status — SuperAdmin only.
   * Activates or deactivates the organization; deactivation revokes
   * every session of its users. `reason` is required. 200
   * TenantResponse. Errors: 400 VALIDATION_ERROR, 404 TENANT_NOT_FOUND.
   */
  updateTenantStatus(tenantId: string, request: UpdateTenantStatusRequest): Promise<TenantResponse> {
    return apiFetch<TenantResponse>(`${base}/${tenantId}/status`, { method: 'PATCH', body: request });
  },

  /**
   * POST /api/admin/tenants/{tenantId}/provision — SuperAdmin only.
   * Re-sends the provisioning event (creates the center when it is
   * missing; safe to repeat). `reason` is required. Errors: 404
   * TENANT_NOT_FOUND, 409 TENANT_NOT_PROVISIONABLE (pharmacies are
   * never provisioned with a center).
   */
  reprovisionTenant(tenantId: string, reason: string): Promise<TenantReprovisionResponse> {
    return apiFetch<TenantReprovisionResponse>(`${base}/${tenantId}/provision`, { method: 'POST', body: { reason } });
  },

  /** GET /api/admin/tenants/{tenantId}/subscription. 404 TENANT_NOT_FOUND. */
  getSubscription(tenantId: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(`${base}/${tenantId}/subscription`);
  },

  /** GET /api/admin/tenants/{tenantId}/subscription/payments — newest received first, notes included. */
  listPayments(tenantId: string, pageNumber = 1, pageSize = 20): Promise<PagedResult<AdminSubscriptionPaymentResponse>> {
    return apiFetch<PagedResult<AdminSubscriptionPaymentResponse>>(`${base}/${tenantId}/subscription/payments`, {
      query: { pageNumber, pageSize },
    });
  },

  /**
   * POST /api/admin/tenants/{tenantId}/subscription/payments — 201.
   * Errors: 400 INVALID_AMOUNT / VALIDATION_ERROR, 404 TENANT_NOT_FOUND,
   * 409 MODULE_PRICE_NOT_SET / MODULE_NOT_AVAILABLE /
   * MODULE_DEPENDENCY_MISSING / DUPLICATE_RESOURCE.
   */
  recordPayment(tenantId: string, request: RecordSubscriptionPaymentRequest): Promise<RecordSubscriptionPaymentResponse> {
    return apiFetch<RecordSubscriptionPaymentResponse>(`${base}/${tenantId}/subscription/payments`, { method: 'POST', body: request });
  },

  /**
   * POST .../subscription/payments/{paymentId}/void — `reason` required.
   * Errors: 404 SUBSCRIPTION_PAYMENT_NOT_FOUND, 409 PAYMENT_ALREADY_VOIDED.
   */
  voidPayment(tenantId: string, paymentId: string, reason: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(`${base}/${tenantId}/subscription/payments/${paymentId}/void`, {
      method: 'POST',
      body: { reason },
    });
  },

  /** POST .../subscription/suspend — every module becomes read-only. `reason` required. */
  suspendSubscription(tenantId: string, reason: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(`${base}/${tenantId}/subscription/suspend`, { method: 'POST', body: { reason } });
  },

  /** POST .../subscription/resume — `reason` required. */
  resumeSubscription(tenantId: string, reason: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(`${base}/${tenantId}/subscription/resume`, { method: 'POST', body: { reason } });
  },

  /**
   * POST .../subscription/modules/{module}/remove — `reason` required.
   * 404 MODULE_NOT_SUBSCRIBED when the module is absent or already removed.
   */
  removeModule(tenantId: string, module: string, reason: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(
      `${base}/${tenantId}/subscription/modules/${encodeURIComponent(module)}/remove`,
      { method: 'POST', body: { reason } },
    );
  },

  /**
   * PUT /api/admin/tenants/{tenantId}/plan — `planId` and `reason`
   * required. 200 TenantSubscriptionResponse. Errors: 404
   * TENANT_NOT_FOUND / PLAN_NOT_FOUND.
   */
  changePlan(tenantId: string, planId: string, reason: string): Promise<TenantSubscriptionResponse> {
    return apiFetch<TenantSubscriptionResponse>(`${base}/${tenantId}/plan`, { method: 'PUT', body: { planId, reason } });
  },

  /** GET /api/admin/billing/plans (read-only here; the page size is capped at 100 by the backend). */
  listPlans(pageNumber = 1, pageSize = 100): Promise<PagedResult<TenantPlanResponse>> {
    return apiFetch<PagedResult<TenantPlanResponse>>('/admin/billing/plans', { query: { pageNumber, pageSize } });
  },

  /** GET /api/admin/billing/module-prices — the sellable modules and their current prices. */
  getModulePrices(): Promise<ModulePriceOverviewResponse> {
    return apiFetch<ModulePriceOverviewResponse>('/admin/billing/module-prices');
  },
};
