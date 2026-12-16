import type { TFunction } from 'i18next';
import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { StatusTone } from '@/shared/types/common';
import type { SubscriptionPaymentResponse, TenantSubscriptionResponse } from './tenantAdminApi';

/**
 * Platform owner console (`OwnerConsoleEndpoints.cs`, group
 * `/api/admin/console`, policy "SuperAdmin" only). Responses carry
 * tenant and consultant business data and aggregates only: no patient
 * rows, names or clinical fields (owner decision V-09).
 */

/** `SubscriberType` (`Entities/OwnerConsole.cs`). Pharmacy lists are always empty for now. */
export type SubscriberType = 'Tenant' | 'Consultant' | 'Pharmacy';
export const SUBSCRIBER_TYPES: readonly SubscriberType[] = ['Tenant', 'Consultant', 'Pharmacy'];

/** Tenant subscription summary status (`SubscriptionStatus`), the `status` filter for tenants. */
export const TENANT_SUBSCRIBER_STATUSES = ['Active', 'Pending', 'Suspended', 'Expired'] as const;
/** Consultant account status (`ConsultantAccountStatus`), the `status` filter for consultants. */
export const CONSULTANT_SUBSCRIBER_STATUSES = ['Active', 'Suspended'] as const;

/** `HealthFlags` (`OwnerConsoleQueries.cs`). */
export type HealthFlag = 'Overdue' | 'RenewalDue' | 'Inactive' | 'UsageDropping';

/** Sort keys accepted by `ConsoleSubscriberQueryValidator`; a leading '-' sorts descending. */
export const TENANT_SORTS = ['name', 'createdAt', 'expiry', 'lastActivity', 'lastPayment'] as const;
export const CONSULTANT_SORTS = ['createdAt'] as const;

/** Validator limits (`ConsoleSubscriberQueryValidator`, `TenantContactRequestValidator`, `CommonRules`, `OwnerConsole.cs`). */
export const CONSOLE_LIMITS = {
  expiringWithinDays: { min: 1, max: 366 },
  inactiveDays: { min: 1, max: 3650 },
  searchMax: 100,
  planMax: 40,
  pageSizeMax: 100,
  contactNameMax: 200,
  contactTitleMax: 100,
  emailMax: 320,
  reasonMax: 1000,
  noteMax: 4000,
  /** `OwnerConsoleEndpoints.MaxChurnDays`. */
  churnMaxDays: 366,
} as const;

/** `^\s*\+?[0-9]{7,15}\s*$` — `CommonRules.ValidPhone`. */
export const CONSOLE_PHONE_PATTERN = /^\s*\+?[0-9]{7,15}\s*$/;

/**
 * `CommonRules.ValidEmail` — FluentValidation `EmailAddress()` (ASP.NET
 * Core compatible mode: exactly one '@', neither first nor last) and at
 * most 320 characters. Deliberately no stricter than the backend.
 */
export function isConsoleEmail(value: string): boolean {
  const v = value.trim();
  const at = v.indexOf('@');
  return at > 0 && at < v.length - 1 && at === v.lastIndexOf('@') && v.length <= CONSOLE_LIMITS.emailMax;
}

export type ExportFormat = 'csv' | 'xlsx';

export interface TenantHealth {
  atRisk: boolean;
  flags: string[];
  overdueModules: number;
  renewalDue: boolean;
  daysSinceLastActivity: number | null;
  /** Percent change of the last 30 days' usage against the 30 days before; null when there was no earlier usage. */
  usageTrendPercent: number | null;
  usageLast30Days: number;
  usagePrevious30Days: number;
}

export interface SubscriberModuleState {
  module: string;
  state: string;
  paidThroughUtc: string | null;
}

/**
 * `SubscriberRow` — one shape for every subscriber type: tenant fields
 * are null for consultants and the other way round. For consultants
 * `id` is the consultant's user id; the contact fields are the
 * consultant's own account (tenants: the primary business contact).
 */
export interface SubscriberRow {
  type: SubscriberType;
  id: string;
  name: string;
  status: string;
  isActive: boolean;
  createdAtUtc: string;
  expiresAtUtc: string | null;
  lastActivityAtUtc: string | null;
  daysSinceLastActivity: number | null;
  contactName: string | null;
  contactEmail: string | null;
  contactPhone: string | null;
  tenantType: string | null;
  plan: string | null;
  modules: SubscriberModuleState[] | null;
  lastPaymentAtUtc: string | null;
  lastPaymentAmount: number | null;
  currency: string | null;
  health: TenantHealth | null;
  specialization: string | null;
  verificationStatus: string | null;
  isAvailableForRequests: boolean | null;
  affiliatedTenantId: string | null;
  affiliatedTenantName: string | null;
  consultationsCompletedLast30Days: number | null;
  commissionPercent: number | null;
  statusReason: string | null;
}

/** Query of GET /subscribers and its export. module, plan, expiringWithinDays, overdue and atRisk filter tenants only. */
export interface ConsoleSubscriberQuery {
  type?: SubscriberType;
  status?: string;
  module?: string;
  plan?: string;
  expiringWithinDays?: number;
  overdue?: boolean;
  inactiveDays?: number;
  atRisk?: boolean;
  search?: string;
  sort?: string;
  pageNumber?: number;
  pageSize?: number;
}

export interface ChurnMonthRow {
  /** yyyy-MM (UTC). */
  month: string;
  monthStartUtc: string;
  subscribedAtStart: number;
  churned: number;
  logoChurnRatePercent: number | null;
  monthlyIncomeAtStart: number;
  churnedMonthlyIncome: number;
  revenueChurnRatePercent: number | null;
  /** False while the month's churn window (month end + churnAfterDays) is still open. */
  isFinal: boolean;
}

export interface ChurnReportResponse {
  fromUtc: string;
  toUtc: string;
  churnAfterDays: number;
  currency: string;
  totalChurned: number;
  totalChurnedMonthlyIncome: number;
  months: ChurnMonthRow[];
}

export interface ConsoleSummaryResponse {
  generatedAtUtc: string;
  tenants: {
    total: number;
    active: number;
    pending: number;
    suspended: number;
    expired: number;
    atRisk: number;
    withOverdueModules: number;
    renewalDue: number;
    inactive: number;
  };
  /**
   * `ConsultantSubscriptionMetrics` (`IConsultantMetricsReader.cs`).
   * Consultants have an account status, not a subscription: `pending`,
   * `expired` and `expiringWithin30Days` are always 0 (kept by the
   * backend for older clients), so the console does not show them.
   */
  consultants: {
    total: number;
    active: number;
    pending: number;
    suspended: number;
    expired: number;
    expiringWithin30Days: number;
  };
  pharmacies: { total: number };
  revenue: { currency: string; thisMonth: number; previousMonth: number; expectedMonthlyIncome: number };
  previousMonthChurn: ChurnMonthRow;
  consultantPayouts: {
    currency: string;
    withoutCommissionRate: number;
    commissionThisMonth: number;
    pendingBalances: number;
    availableBalances: number;
    failedPayoutsLast30Days: number;
    payoutsInManualReview: number;
  };
}

export interface TenantConsoleProfile {
  id: string;
  name: string;
  tenantType: string;
  isActive: boolean;
  createdAtUtc: string;
  status: string;
  plan: string;
  expiresAtUtc: string | null;
  lastPaymentAtUtc: string | null;
  lastPaymentAmount: number | null;
  currency: string;
  lastActivityAtUtc: string | null;
}

export interface TenantContactResponse {
  id: string;
  tenantId: string;
  name: string;
  title: string | null;
  phone: string | null;
  email: string | null;
  isPrimary: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

/** `TenantContactRequest` — also the PUT body (full replace). `reason` is the optional audit reason. */
export interface TenantContactRequest {
  name: string;
  title: string | null;
  phone: string | null;
  email: string | null;
  isPrimary: boolean;
  reason: string | null;
}

/** `BranchInfo` (`IBranchDirectory.cs`). */
export interface ConsoleBranchInfo {
  id: string;
  tenantId: string;
  name: string;
  centerType: string;
  isActive: boolean;
}

export interface StaffRoleCount {
  role: string;
  active: number;
  inactive: number;
}

export interface MonthlyUsage {
  /** yyyy-MM (UTC). */
  month: string;
  peakActiveStaffUsers: number;
  signIns: number;
  bookingsCreated: number;
  visitsCompleted: number;
  consultationsCompleted: number;
  storageBytes: number;
  daysRecorded: number;
}

export interface SubscriberNoteResponse {
  id: string;
  subscriberType: string;
  subscriberId: string;
  authorUserId: string;
  authorName: string | null;
  body: string;
  createdAtUtc: string;
}

/** The detail's payments include the platform's internal notes (`includeInternalNotes: true`). */
export interface ConsolePaymentResponse extends SubscriptionPaymentResponse {
  notes: string | null;
}

export interface TenantConsoleDetailResponse {
  profile: TenantConsoleProfile;
  contacts: TenantContactResponse[];
  branches: ConsoleBranchInfo[];
  staffCounts: StaffRoleCount[];
  subscription: TenantSubscriptionResponse;
  /** The latest 20 payments (`DetailPaymentsPageSize`). */
  payments: PagedResult<ConsolePaymentResponse>;
  /** The last 12 calendar months, the current one included. */
  usage: MonthlyUsage[];
  health: TenantHealth;
  /** The latest 50 notes (`DetailNotesCount`). */
  notes: SubscriberNoteResponse[];
  notesTotal: number;
}

const base = '/admin/console';

/** Drops empty strings so only the filters actually set reach the query string. */
function cleanQuery(q: object): Record<string, string | number | boolean | undefined> {
  const out: Record<string, string | number | boolean | undefined> = {};
  for (const [k, v] of Object.entries(q)) {
    if (v === undefined || v === null || v === '') continue;
    out[k] = typeof v === 'string' ? v.trim() : (v as number | boolean);
  }
  return out;
}

export const adminConsoleKeys = {
  all: ['admin', 'console'] as const,
  summary: ['admin', 'console', 'summary'] as const,
  subscribersRoot: ['admin', 'console', 'subscribers'] as const,
  subscribers: (q: ConsoleSubscriberQuery) => ['admin', 'console', 'subscribers', q] as const,
  tenant: (tenantId: string) => ['admin', 'console', 'tenant', tenantId] as const,
  notesRoot: (type: SubscriberType, id: string) => ['admin', 'console', 'notes', type, id] as const,
  notes: (type: SubscriberType, id: string, pageNumber: number) => ['admin', 'console', 'notes', type, id, pageNumber] as const,
  churn: (from: string, to: string) => ['admin', 'console', 'churn', from, to] as const,
} as const;

export const adminConsoleApi = {
  /** GET /api/admin/console/summary. */
  summary: () => apiFetch<ConsoleSummaryResponse>(`${base}/summary`),

  /** GET /api/admin/console/subscribers — 400 VALIDATION_ERROR on a filter outside the validator's rules. */
  subscribers: (q: ConsoleSubscriberQuery) =>
    apiFetch<PagedResult<SubscriberRow>>(`${base}/subscribers`, { query: cleanQuery(q) }),

  /** GET /api/admin/console/subscribers/export — CSV or XLSX, audited; 400 EXPORT_TOO_LARGE past the row limit. */
  exportSubscribers: (q: Omit<ConsoleSubscriberQuery, 'pageNumber' | 'pageSize'>, format: ExportFormat) =>
    apiFetch<Blob>(`${base}/subscribers/export`, { query: cleanQuery({ ...q, format }), responseType: 'blob' }),

  /** GET /api/admin/console/tenants/{tenantId} — 404 TENANT_NOT_FOUND. */
  tenantDetail: (tenantId: string) => apiFetch<TenantConsoleDetailResponse>(`${base}/tenants/${tenantId}`),

  /** POST /api/admin/console/tenants/{tenantId}/contacts — 201; a primary contact replaces the previous primary. */
  createContact: (tenantId: string, body: TenantContactRequest) =>
    apiFetch<TenantContactResponse>(`${base}/tenants/${tenantId}/contacts`, { method: 'POST', body }),

  /** PUT /api/admin/console/tenants/{tenantId}/contacts/{contactId} — 404 CONTACT_NOT_FOUND. */
  updateContact: (tenantId: string, contactId: string, body: TenantContactRequest) =>
    apiFetch<TenantContactResponse>(`${base}/tenants/${tenantId}/contacts/${contactId}`, { method: 'PUT', body }),

  /** DELETE /api/admin/console/tenants/{tenantId}/contacts/{contactId}?reason= — 204. */
  deleteContact: (tenantId: string, contactId: string, reason: string | null) =>
    apiFetch<void>(`${base}/tenants/${tenantId}/contacts/${contactId}`, {
      method: 'DELETE',
      query: reason ? { reason } : undefined,
    }),

  /** GET /api/admin/console/subscribers/{type}/{subscriberId}/notes — newest first; 404 SUBSCRIBER_NOT_FOUND. */
  notes: (type: SubscriberType, subscriberId: string, pageNumber: number, pageSize = 20) =>
    apiFetch<PagedResult<SubscriberNoteResponse>>(`${base}/subscribers/${type}/${subscriberId}/notes`, {
      query: { pageNumber, pageSize },
    }),

  /** POST /api/admin/console/subscribers/{type}/{subscriberId}/notes — append-only (no edit or delete). */
  addNote: (type: SubscriberType, subscriberId: string, body: string) =>
    apiFetch<SubscriberNoteResponse>(`${base}/subscribers/${type}/${subscriberId}/notes`, { method: 'POST', body: { body } }),

  /** GET /api/admin/console/reports/churn?from&to — 400 INVALID_DATE_RANGE (to after from, at most 366 days). */
  churn: (from: string, to: string) => apiFetch<ChurnReportResponse>(`${base}/reports/churn`, { query: { from, to } }),

  /** GET /api/admin/console/reports/churn/export?from&to&format — CSV or XLSX, audited. */
  exportChurn: (from: string, to: string, format: ExportFormat) =>
    apiFetch<Blob>(`${base}/reports/churn/export`, { query: { from, to, format }, responseType: 'blob' }),
};

// ---- Display helpers shared by the console pages ---------------------------

/** Subscription summary status / module state / consultant account status → tone. */
export const CONSOLE_STATE_TONE: Record<string, StatusTone> = {
  Active: 'success', Pending: 'info', PastDue: 'warning', Expired: 'error', Suspended: 'error', Removed: 'neutral',
};

export const stateLabel = (t: TFunction, s: string) => t(`tenantAdmin.subscription.state_${s}`, { defaultValue: s });
export const moduleLabel = (t: TFunction, m: string) => t(`tenantAdmin.subscription.mod_${m}`, { defaultValue: m });
export const healthFlagLabel = (t: TFunction, f: string) => t(`ownerConsole.health.${f}`, { defaultValue: f });

/** Detail route of a subscriber (registered by the coordinator as `admin/subscribers/:type/:subscriberId`). */
export const subscriberDetailPath = (type: SubscriberType, id: string) => `/app/admin/subscribers/${type}/${id}`;

/**
 * Router state passed from the subscriber list to the detail page. The
 * backend has no consultant detail endpoint, so the consultant page shows
 * the list row it was opened from (absent after a reload).
 */
export interface SubscriberRouteState {
  name?: string;
  row?: SubscriberRow;
}

/** "x days ago" from a whole day count (null: never). */
export function daysAgoLabel(t: TFunction, days: number | null): string {
  if (days === null) return t('ownerConsole.common.never');
  return days <= 0 ? t('ownerConsole.common.today') : t('ownerConsole.common.daysAgo', { count: days });
}

/** A percentage in Western digits (like every number in the app — see `format.ts`); null: not computable. */
export function percentLabel(t: TFunction, value: number | null): string {
  if (value === null) return '—';
  return t('ownerConsole.common.percent', { value: new Intl.NumberFormat('en-US', { maximumFractionDigits: 1 }).format(value) });
}
