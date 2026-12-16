import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Consultant commission, payout holds, ledger adjustments, the payouts
 * queue and the money reports — SuperAdmin only. Every route below is in
 * `Erp.Modules.Core/Endpoints/ConsultantPayoutEndpoints.cs`, mapped on
 * `/api/admin` with `RequireAuthorization(Policies.SuperAdmin)` (Program.cs:
 * role SuperAdmin). They are Core routes with no module gate, so a tenant's
 * read-only module never blocks them. Consultant routes identify the
 * consultant by the PROFILE id (ConsultantResponse.id); payouts and the
 * reports carry the consultant's USER id (ConsultantResponse.userId).
 */

/** PayoutStatus (`Entities/ConsultantMoney.cs`). */
export type PayoutStatus = 'Pending' | 'Processing' | 'Paid' | 'Failed' | 'RequiresManualReview';
export const PAYOUT_STATUSES: readonly PayoutStatus[] = ['Pending', 'Processing', 'Paid', 'Failed', 'RequiresManualReview'];

/** PayoutMethod (`Entities/ConsultantMoney.cs`). */
export type PayoutMethod = 'BankAccount' | 'MobileWallet';

/** LedgerEntryType (`Entities/ConsultantMoney.cs`). */
export type LedgerEntryType =
  | 'Earning'
  | 'Commission'
  | 'RefundReversal'
  | 'CommissionReversal'
  | 'Payout'
  | 'PayoutReturned'
  | 'Adjustment';

/** PayoutResolution (ConsultantPayoutEndpoints.PayoutResolution): the only two outcomes of a manual review. */
export type PayoutResolution = 'Paid' | 'Failed';

/** Commission report grouping: `groupBy` is `month` (default) or `consultant`. */
export type CommissionGroupBy = 'month' | 'consultant';

/** The backend rejects a report range longer than this (`MaxReportDays`). */
export const MAX_REPORT_DAYS = 366;
/** CommonRules.MaxReasonLength — every reason below is required and at most this long. */
export const MAX_REASON_LENGTH = 1000;
/** ResolvePayoutRequestValidator: GatewayReference OptionalText(256). */
export const MAX_GATEWAY_REFERENCE_LENGTH = 256;
/** LedgerAdjustmentRequestValidator: non-zero, -1,000,000..1,000,000, at most 2 decimals. */
export const MAX_ADJUSTMENT_AMOUNT = 1_000_000;

export interface CommissionRateResponse {
  id: string;
  percent: number;
  effectiveFromUtc: string;
  setByUserId: string | null;
  reason: string;
  createdAtUtc: string;
}

/** `currentPercent` is null until a rate is in effect — such a consultant cannot be paid through the app. */
export interface CommissionRateHistoryResponse {
  consultantProfileId: string;
  consultantUserId: string;
  currentPercent: number | null;
  /** Newest effective date first; may include a future (scheduled) rate. */
  rates: CommissionRateResponse[];
}

/**
 * SetCommissionRateRequest: percent 0–100 with at most 2 decimals;
 * `effectiveFromUtc` null = from now, otherwise a future instant (a past
 * one is 400 VALIDATION_ERROR — never retroactive); reason required.
 */
export interface SetCommissionRateRequest {
  percent: number;
  effectiveFromUtc: string | null;
  reason: string;
}

export interface PayoutHoldResponse {
  consultantProfileId: string;
  consultantUserId: string;
  onHold: boolean;
  reason: string | null;
  placedAtUtc: string | null;
  placedByUserId: string | null;
}

/** Signed amount added to the AVAILABLE balance (positive credits, negative debits). */
export interface LedgerAdjustmentRequest {
  amount: number;
  reason: string;
}

export interface LedgerEntryResponse {
  id: string;
  entryType: LedgerEntryType;
  amount: number;
  commissionPercent: number | null;
  consultationId: string | null;
  paymentId: string | null;
  payoutId: string | null;
  state: 'Pending' | 'Available';
  availableAtUtc: string | null;
  createdAtUtc: string;
  reason: string | null;
}

/** PayoutListQuery — every filter optional; `to` must be after `from`. */
export interface PayoutListQuery {
  status?: PayoutStatus;
  consultantUserId?: string;
  from?: string;
  to?: string;
  pageNumber?: number;
  pageSize?: number;
}

export interface PayoutResponse {
  id: string;
  consultantUserId: string;
  consultantName: string;
  periodStartUtc: string;
  periodEndUtc: string;
  amount: number;
  currency: string;
  status: PayoutStatus;
  method: PayoutMethod;
  /** Last 4 characters of the account number / wallet id only. */
  accountMaskedSuffix: string;
  gatewayProvider: string | null;
  gatewayPayoutId: string | null;
  failureCode: string | null;
  createdAtUtc: string;
  paidAtUtc: string | null;
  failedAtUtc: string | null;
  resolvedByUserId: string | null;
  resolutionReason: string | null;
}

/**
 * ResolvePayoutRequest — only a payout in RequiresManualReview can be
 * resolved (409 PAYOUT_NOT_RESOLVABLE otherwise). Paid keeps the balance
 * claimed and stores `gatewayReference` (optional, ≤256) as the gateway
 * payout id; Failed returns the amount to the consultant's balance.
 */
export interface ResolvePayoutRequest {
  outcome: PayoutResolution;
  gatewayReference: string | null;
  reason: string;
}

export interface ReportRange {
  /** ISO instant, inclusive. */
  from: string;
  /** ISO instant, exclusive. */
  to: string;
}

export interface CommissionReportQuery extends ReportRange {
  groupBy: CommissionGroupBy;
  pageNumber?: number;
  pageSize?: number;
}

/** One month (`key` = label = "YYYY-MM") or one consultant (`key` = consultant user id). */
export interface CommissionRow {
  key: string;
  label: string;
  consultationsPaid: number;
  gross: number;
  refunded: number;
  commission: number;
}

export interface CommissionReportResponse {
  fromUtc: string;
  toUtc: string;
  groupBy: CommissionGroupBy;
  currency: string;
  /** Platform commission net of reversals for the whole range. */
  totalCommission: number;
  rows: PagedResult<CommissionRow>;
}

export interface PayoutStatusRow {
  status: PayoutStatus;
  count: number;
  amount: number;
}

/** One row per PayoutStatus (zero rows included). */
export interface PayoutsReportResponse {
  fromUtc: string;
  toUtc: string;
  currency: string;
  byStatus: PayoutStatusRow[];
}

/** Consultants with a non-zero pending or available balance, largest available first. */
export interface ConsultantBalanceRow {
  consultantUserId: string;
  consultantName: string;
  currency: string;
  pendingAmount: number;
  availableAmount: number;
  onPayoutHold: boolean;
  hasPayoutAccount: boolean;
  payoutAccountUsableFromUtc: string | null;
  commissionPercent: number | null;
}

export interface PageQuery {
  pageNumber?: number;
  pageSize?: number;
}

/** PagedRequest.MaxPageSize. */
const MAX_PAGE_SIZE = 100;

function paging(q: PageQuery): { pageNumber: number; pageSize: number } {
  return {
    pageNumber: Math.max(1, Math.floor(q.pageNumber ?? 1)),
    pageSize: Math.min(MAX_PAGE_SIZE, Math.max(1, Math.floor(q.pageSize ?? 20))),
  };
}

const consultants = '/admin/consultants';

export const adminPayoutKeys = {
  all: ['admin', 'payouts'] as const,
  commission: (consultantId: string) => ['admin', 'payouts', 'commission', consultantId] as const,
  list: (q: PayoutListQuery) => ['admin', 'payouts', 'list', q] as const,
  commissionReport: (q: CommissionReportQuery) => ['admin', 'payouts', 'report', 'commission', q] as const,
  payoutsReport: (q: ReportRange) => ['admin', 'payouts', 'report', 'payouts', q] as const,
  balances: (q: PageQuery) => ['admin', 'payouts', 'report', 'balances', q] as const,
};

export const adminPayoutApi = {
  /** GET /api/admin/consultants/{id}/commission — 404 CONSULTANT_NOT_FOUND. */
  getCommission(consultantId: string): Promise<CommissionRateHistoryResponse> {
    return apiFetch<CommissionRateHistoryResponse>(`${consultants}/${consultantId}/commission`);
  },

  /** PUT /api/admin/consultants/{id}/commission — 200 with the refreshed history; audited. */
  setCommission(consultantId: string, request: SetCommissionRateRequest): Promise<CommissionRateHistoryResponse> {
    return apiFetch<CommissionRateHistoryResponse>(`${consultants}/${consultantId}/commission`, { method: 'PUT', body: request });
  },

  /** POST /api/admin/consultants/{id}/payout-hold — placing it again returns the open hold unchanged. */
  placePayoutHold(consultantId: string, reason: string): Promise<PayoutHoldResponse> {
    return apiFetch<PayoutHoldResponse>(`${consultants}/${consultantId}/payout-hold`, { method: 'POST', body: { reason } });
  },

  /** DELETE /api/admin/consultants/{id}/payout-hold?reason= — the reason is a REQUIRED query parameter (≤1000). */
  releasePayoutHold(consultantId: string, reason: string): Promise<PayoutHoldResponse> {
    return apiFetch<PayoutHoldResponse>(`${consultants}/${consultantId}/payout-hold`, { method: 'DELETE', query: { reason } });
  },

  /** POST /api/admin/consultants/{id}/ledger-adjustments — 201 with the ledger entry; 400 INVALID_AMOUNT. */
  addLedgerAdjustment(consultantId: string, request: LedgerAdjustmentRequest): Promise<LedgerEntryResponse> {
    return apiFetch<LedgerEntryResponse>(`${consultants}/${consultantId}/ledger-adjustments`, { method: 'POST', body: request });
  },

  /** GET /api/admin/payouts — newest first. */
  listPayouts(q: PayoutListQuery = {}): Promise<PagedResult<PayoutResponse>> {
    return apiFetch<PagedResult<PayoutResponse>>('/admin/payouts', {
      query: {
        ...paging(q),
        ...(q.status ? { status: q.status } : {}),
        ...(q.consultantUserId ? { consultantUserId: q.consultantUserId } : {}),
        ...(q.from ? { from: q.from } : {}),
        ...(q.to ? { to: q.to } : {}),
      },
    });
  },

  /** POST /api/admin/payouts/{id}/resolve — 404 PAYOUT_NOT_FOUND, 409 PAYOUT_NOT_RESOLVABLE / CONCURRENCY_CONFLICT. */
  resolvePayout(payoutId: string, request: ResolvePayoutRequest): Promise<PayoutResponse> {
    return apiFetch<PayoutResponse>(`/admin/payouts/${payoutId}/resolve`, { method: 'POST', body: request });
  },

  /** GET /api/admin/reports/commission — 400 INVALID_DATE_RANGE (range required, ≤366 days). */
  commissionReport(q: CommissionReportQuery): Promise<CommissionReportResponse> {
    return apiFetch<CommissionReportResponse>('/admin/reports/commission', {
      query: { from: q.from, to: q.to, groupBy: q.groupBy, ...paging(q) },
    });
  },

  /** GET /api/admin/reports/payouts — 400 INVALID_DATE_RANGE. */
  payoutsReport(q: ReportRange): Promise<PayoutsReportResponse> {
    return apiFetch<PayoutsReportResponse>('/admin/reports/payouts', { query: { from: q.from, to: q.to } });
  },

  /** GET /api/admin/reports/consultant-balances. */
  balancesReport(q: PageQuery = {}): Promise<PagedResult<ConsultantBalanceRow>> {
    return apiFetch<PagedResult<ConsultantBalanceRow>>('/admin/reports/consultant-balances', { query: paging(q) });
  },
};

/**
 * Local calendar dates (YYYY-MM-DD, both inclusive) -> the backend's
 * [from, to) instants: `from` at local midnight, `to` at the next local
 * midnight. Returns null when a date is missing, `to` is before `from`, or
 * the range exceeds MAX_REPORT_DAYS — the backend would 400 those.
 */
export function dateRangeToInstants(fromDate: string, toDate: string): ReportRange | null {
  const parse = (v: string) => {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(v);
    return m ? new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3])) : null;
  };
  const from = parse(fromDate);
  const toDay = parse(toDate);
  if (!from || !toDay) return null;
  const to = new Date(toDay.getFullYear(), toDay.getMonth(), toDay.getDate() + 1);
  if (to <= from) return null;
  if ((to.getTime() - from.getTime()) / 86_400_000 > MAX_REPORT_DAYS) return null;
  return { from: from.toISOString(), to: to.toISOString() };
}

/** Today and the first day of this month as local YYYY-MM-DD values (the reports' default range). */
export function currentMonthRange(now: Date = new Date()): { from: string; to: string } {
  const pad = (n: number) => String(n).padStart(2, '0');
  const ymd = (d: Date) => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
  return { from: ymd(new Date(now.getFullYear(), now.getMonth(), 1)), to: ymd(now) };
}
