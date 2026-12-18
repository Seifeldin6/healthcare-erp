import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Platform billing catalog and reports — SuperAdmin only
 * (`BillingEndpoints.cs`, group `/api/admin` with the SuperAdmin policy:
 * authenticated user in role SuperAdmin). Responses carry tenant business
 * data only, never patient data. Enums travel as strings
 * (JsonStringEnumConverter in Program.cs).
 */

/** `BillingPeriod` enum (Erp.Modules.Core.Enums). */
export type BillingPeriod = 'Monthly' | 'Yearly';
export const BILLING_PERIODS: readonly BillingPeriod[] = ['Monthly', 'Yearly'];

/** `SubscriptionModuleState` enum (Erp.Modules.Core.Enums). */
export type SubscriptionModuleState = 'Pending' | 'Active' | 'PastDue' | 'Expired' | 'Suspended' | 'Removed';

/** `TenantType` enum (Erp.SharedKernel.Enums). */
export type TenantType = 'Hospital' | 'Clinic' | 'Pharmacy';

/**
 * Sellable modules (`ModuleCatalog.Modules`). Core is always included and
 * never priced, so it is not in this list.
 */
export const SELLABLE_MODULES = [
  'HospitalBookings', 'Consultations', 'Inpatient', 'Surgery', 'Pharmacy', 'Accounting', 'HR', 'Laboratory',
] as const;

/** Validator limits (`BillingRules` / `CommonRules` in the backend). */
export const BILLING_LIMITS = {
  maxAmount: 100_000_000,
  maxReasonLength: 1000,
  maxPlanNameLength: 100,
  planCodePattern: /^[A-Za-z0-9_-]{2,40}$/,
  minUploadsPerMinute: 1,
  maxUploadsPerMinute: 100_000,
  /** `BillingEndpoints.MaxReportDays`: revenue range and renewal horizon. */
  maxReportDays: 366,
} as const;

// ---------- Module prices ----------

/** `ModulePriceResponse`. `effectiveToUtc` is null for the price in force. */
export interface ModulePriceResponse {
  id: string;
  module: string;
  billingPeriod: BillingPeriod;
  amount: number;
  effectiveFromUtc: string;
  effectiveToUtc: string | null;
}

/** `ModuleCatalogEntryResponse`: one sellable module and its current prices. */
export interface ModuleCatalogEntryResponse {
  name: string;
  requires: string[];
  allowedTenantTypes: TenantType[];
  /** False for modules sold ahead of being built (prices may still be set). */
  isBuilt: boolean;
  currentMonthly: ModulePriceResponse | null;
  currentYearly: ModulePriceResponse | null;
}

/** `ModulePriceOverviewResponse`: the platform currency and every sellable module. */
export interface ModulePriceOverviewResponse {
  currency: string;
  modules: ModuleCatalogEntryResponse[];
}

export interface ModulePriceHistoryQuery {
  module?: string;
  billingPeriod?: BillingPeriod;
  pageNumber?: number;
  pageSize?: number;
}

/**
 * `SetModulePriceRequest`. Amount > 0, at most 100,000,000 and two
 * decimals; reason is required (max 1000). A yearly price must stay below
 * 12 monthly prices (400 `INVALID_AMOUNT`). The new price takes effect at
 * once and closes the previous one of the same period.
 */
export interface SetModulePriceRequest {
  module: string;
  billingPeriod: BillingPeriod;
  amount: number;
  reason: string;
}

// ---------- Plans ----------

/**
 * `TenantPlanResponse`. Null limits use the platform defaults (Media:*
 * settings); the `effective*` fields show the values in force. Null
 * `maxBranches` / `maxActiveStaff` / `maxBeds` mean no limit.
 */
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

/** Plan limits shared by create and update (all optional). */
export interface TenantPlanLimits {
  storageQuotaBytes: number | null;
  uploadsPerMinutePerTenant: number | null;
  uploadsPerMinutePerUser: number | null;
  maxBranches: number | null;
  maxActiveStaff: number | null;
  maxBeds: number | null;
}

/**
 * `CreateTenantPlanRequest`. Code 2–40 of letters, digits, `_` or `-`
 * (unique, case-insensitive: 409 `DUPLICATE_RESOURCE`); name required
 * (max 100); reason optional. Setting `isDefault` clears the previous
 * default plan.
 */
export interface CreateTenantPlanRequest extends TenantPlanLimits {
  code: string;
  name: string;
  isDefault: boolean;
  reason: string | null;
}

/**
 * `UpdateTenantPlanRequest`. Every limit is replaced (null = platform
 * default / no limit); the code cannot change. 404 `PLAN_NOT_FOUND`.
 */
export interface UpdateTenantPlanRequest extends TenantPlanLimits {
  name: string;
  isDefault: boolean;
  reason: string | null;
}

export interface PagingQuery {
  pageNumber?: number;
  pageSize?: number;
}

// ---------- Reports ----------

export type RevenueGroupBy = 'month' | 'tenant' | 'module';
export const REVENUE_GROUPINGS: readonly RevenueGroupBy[] = ['month', 'tenant', 'module'];

/**
 * GET /billing/reports/revenue filters. `from` and `to` are required,
 * `to` must be after `from` (exclusive end: payments received at
 * `from <= receivedAt < to`), the range is at most 366 days (400
 * `INVALID_DATE_RANGE`). `groupBy` defaults to month.
 */
export interface RevenueReportQuery extends PagingQuery {
  from: string;
  to: string;
  groupBy: RevenueGroupBy;
}

/** `RevenueRow`: key is YYYY-MM, the tenant id or the module name. */
export interface RevenueRow {
  key: string;
  label: string;
  amount: number;
  count: number;
}

/**
 * `RevenueReportResponse`. `total` is every recorded (not voided) payment
 * in the range. By module, the rows sum the agreed line amounts and the
 * count is the number of payment lines.
 */
export interface RevenueReportResponse {
  fromUtc: string;
  toUtc: string;
  groupBy: RevenueGroupBy;
  currency: string;
  total: number;
  rows: PagedResult<RevenueRow>;
}

export interface ExpectedIncomeByModule {
  module: string;
  tenants: number;
  monthlyAmount: number;
}

export interface UnpricedModuleRow {
  tenantId: string;
  tenantName: string;
  module: string;
}

/**
 * `ExpectedIncomeResponse`: monthly income of the modules usable now
 * (active, or past due inside the grace period, of subscriptions that are
 * not suspended). Yearly agreed prices count as one twelfth. Modules
 * without an agreed price (migrated) are listed apart, paged.
 */
export interface ExpectedIncomeResponse {
  currency: string;
  monthlyTotal: number;
  byModule: ExpectedIncomeByModule[];
  withoutAgreedPrice: PagedResult<UnpricedModuleRow>;
}

/** `RenewalRow`. `daysLeft` is negative for overdue modules. */
export interface RenewalRow {
  tenantId: string;
  tenantName: string;
  module: string;
  state: SubscriptionModuleState;
  paidThroughUtc: string | null;
  daysLeft: number | null;
  agreedPrice: number | null;
  billingPeriod: BillingPeriod | null;
}

/** GET /billing/reports/renewals: active modules whose paid period ends within 1–366 days (default 30). */
export interface RenewalsQuery extends PagingQuery {
  withinDays?: number;
}

// ---------- Keys ----------

export const adminBillingKeys = {
  all: ['admin', 'billing'] as const,
  modulePrices: () => ['admin', 'billing', 'module-prices'] as const,
  priceHistory: (q: ModulePriceHistoryQuery) => ['admin', 'billing', 'module-prices', 'history', q] as const,
  plansAll: ['admin', 'billing', 'plans'] as const,
  plans: (q: PagingQuery) => ['admin', 'billing', 'plans', q] as const,
  revenue: (q: RevenueReportQuery) => ['admin', 'billing', 'reports', 'revenue', q] as const,
  expectedIncome: (q: PagingQuery) => ['admin', 'billing', 'reports', 'expected-income', q] as const,
  renewals: (q: RenewalsQuery) => ['admin', 'billing', 'reports', 'renewals', q] as const,
  overdue: (q: PagingQuery) => ['admin', 'billing', 'reports', 'overdue', q] as const,
} as const;

const base = '/admin/billing';

export const adminBillingApi = {
  /** GET /api/admin/billing/module-prices — every sellable module with its current monthly and yearly price. */
  getModulePrices(): Promise<ModulePriceOverviewResponse> {
    return apiFetch<ModulePriceOverviewResponse>(`${base}/module-prices`);
  },

  /** GET /api/admin/billing/module-prices/history — newest first; optional module and period filters. */
  getModulePriceHistory(q: ModulePriceHistoryQuery = {}): Promise<PagedResult<ModulePriceResponse>> {
    return apiFetch<PagedResult<ModulePriceResponse>>(`${base}/module-prices/history`, {
      query: { module: q.module || undefined, billingPeriod: q.billingPeriod, pageNumber: q.pageNumber, pageSize: q.pageSize },
    });
  },

  /** POST /api/admin/billing/module-prices — 201 with the new price. 400 INVALID_AMOUNT, 409 DUPLICATE_RESOURCE. */
  setModulePrice(body: SetModulePriceRequest): Promise<ModulePriceResponse> {
    return apiFetch<ModulePriceResponse>(`${base}/module-prices`, { method: 'POST', body });
  },

  /** GET /api/admin/billing/plans — ordered by code. */
  getPlans(q: PagingQuery = {}): Promise<PagedResult<TenantPlanResponse>> {
    return apiFetch<PagedResult<TenantPlanResponse>>(`${base}/plans`, { query: { pageNumber: q.pageNumber, pageSize: q.pageSize } });
  },

  /** POST /api/admin/billing/plans — 201 with the plan. 409 DUPLICATE_RESOURCE (code taken). */
  createPlan(body: CreateTenantPlanRequest): Promise<TenantPlanResponse> {
    return apiFetch<TenantPlanResponse>(`${base}/plans`, { method: 'POST', body });
  },

  /** PUT /api/admin/billing/plans/{planId} — 200 with the plan. 404 PLAN_NOT_FOUND. */
  updatePlan(planId: string, body: UpdateTenantPlanRequest): Promise<TenantPlanResponse> {
    return apiFetch<TenantPlanResponse>(`${base}/plans/${planId}`, { method: 'PUT', body });
  },

  /** GET /api/admin/billing/reports/revenue — 400 INVALID_DATE_RANGE. */
  getRevenueReport(q: RevenueReportQuery): Promise<RevenueReportResponse> {
    return apiFetch<RevenueReportResponse>(`${base}/reports/revenue`, {
      query: { from: q.from, to: q.to, groupBy: q.groupBy, pageNumber: q.pageNumber, pageSize: q.pageSize },
    });
  },

  /** GET /api/admin/billing/reports/expected-income — paging applies to the modules without an agreed price. */
  getExpectedIncome(q: PagingQuery = {}): Promise<ExpectedIncomeResponse> {
    return apiFetch<ExpectedIncomeResponse>(`${base}/reports/expected-income`, { query: { pageNumber: q.pageNumber, pageSize: q.pageSize } });
  },

  /** GET /api/admin/billing/reports/renewals — 400 INVALID_DATE_RANGE when withinDays is outside 1–366. */
  getRenewals(q: RenewalsQuery = {}): Promise<PagedResult<RenewalRow>> {
    return apiFetch<PagedResult<RenewalRow>>(`${base}/reports/renewals`, {
      query: { withinDays: q.withinDays, pageNumber: q.pageNumber, pageSize: q.pageSize },
    });
  },

  /** GET /api/admin/billing/reports/overdue — modules whose paid period has ended, oldest first. */
  getOverdue(q: PagingQuery = {}): Promise<PagedResult<RenewalRow>> {
    return apiFetch<PagedResult<RenewalRow>>(`${base}/reports/overdue`, { query: { pageNumber: q.pageNumber, pageSize: q.pageSize } });
  },
};
