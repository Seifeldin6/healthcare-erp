import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import type { PrintableDocument } from '@/features/front-desk/api/printApi';
import type { PagedResult } from './consultationApi';

/**
 * Consultant self-service money (`ConsultantPayoutEndpoints.cs`, group `/api/consultants/me`, policy ClinicalStaff =
 * Consultant | Pharmacist | Doctor, module Consultations). Every route reads or writes only the caller's own data.
 * - `GET /consultants/me/earnings` → balances + ledger entries (newest first).
 * - `GET /consultants/me/statements` → weekly statements (newest first).
 * - `GET /consultants/me/statements/{id}/print?columns=` → PrintableDocument (on-screen / thermal / A4).
 * - `GET /consultants/me/statements/{id}/print.pdf` → server-rendered PDF.
 * - `GET /consultants/me/payout-account` → masked account (404 PAYOUT_ACCOUNT_NOT_FOUND when none is set).
 * - `PUT /consultants/me/payout-account` → set/replace the account (allowed while the module is read-only).
 * Amounts are computed on the server; the UI never derives totals.
 */
export type LedgerEntryType =
  | 'Earning'
  | 'Commission'
  | 'RefundReversal'
  | 'CommissionReversal'
  | 'Payout'
  | 'PayoutReturned'
  | 'Adjustment';

export interface LedgerEntryResponse {
  id: string;
  entryType: LedgerEntryType | string;
  amount: number;
  commissionPercent: number | null;
  consultationId: string | null;
  paymentId: string | null;
  payoutId: string | null;
  /** Pending | Available */
  state: string;
  availableAtUtc: string | null;
  createdAtUtc: string;
  reason: string | null;
}

export interface EarningsResponse {
  currency: string;
  pendingAmount: number;
  availableAmount: number;
  onPayoutHold: boolean;
  commissionPercent: number | null;
  minimumPayoutAmount: number;
  nextPayoutRunAtUtc: string;
  entries: PagedResult<LedgerEntryResponse>;
}

export interface StatementResponse {
  id: string;
  weekStartUtc: string;
  weekEndUtc: string;
  consultationsPaid: number;
  gross: number;
  commission: number;
  refunds: number;
  adjustments: number;
  net: number;
  currency: string;
  payoutId: string | null;
  payoutAmount: number | null;
  /** Pending | Processing | Paid | Failed | RequiresManualReview */
  payoutStatus: string | null;
}

/** `PayoutMethod` enum (serialized by name). */
export type PayoutMethod = 'BankAccount' | 'MobileWallet';
export const PAYOUT_METHODS: readonly PayoutMethod[] = ['BankAccount', 'MobileWallet'];

/** `PayoutAccountResponse`: only the last 4 characters of the account number / wallet id are ever returned. */
export interface PayoutAccountResponse {
  method: PayoutMethod | string;
  holderName: string;
  bankName: string | null;
  maskedSuffix: string;
  changedAtUtc: string;
  /** Payouts use the account only from this moment (Payouts:AccountChangeHoldHours after any change). */
  usableFromUtc: string;
}

/** `SetPayoutAccountRequest`. */
export interface SetPayoutAccountRequest {
  method: PayoutMethod;
  holderName: string;
  accountNumber: string;
  bankName?: string | null;
}

/** Limits from `ConsultantPayoutAccount` (MaxHolderNameLength, MaxBankNameLength, MaxDetailsLength). */
export const PAYOUT_ACCOUNT_LIMITS = { holderName: 200, bankName: 200, accountMin: 6, accountMax: 64 } as const;

export type PayoutAccountField = 'holderName' | 'bankName' | 'accountNumber';
/** Client-side problem per field (the i18n suffix under `payoutSelf.account.errors`). */
export type PayoutAccountProblem = 'required' | 'tooLong' | 'length' | 'characters' | 'wallet';

/**
 * Whitespace removed (as the server's `Compact` does) and Arabic-Indic / Persian digits turned into ASCII digits:
 * the validator accepts ASCII letters and digits only, so a number typed on an Arabic keyboard is the same number.
 */
const compact = (v: string) =>
  v
    .replace(/\s/g, '')
    .replace(/[\u0660-\u0669]/g, (d) => String(d.charCodeAt(0) - 0x0660))
    .replace(/[\u06F0-\u06F9]/g, (d) => String(d.charCodeAt(0) - 0x06f0));

/**
 * Mirrors `SetPayoutAccountRequestValidator` so the form can stop obvious mistakes before the round trip:
 * holder name required (≤ 200); bank name ≤ 200 and required for a bank account; account number required,
 * 6–64 characters once whitespace is removed, ASCII letters/digits/'-'/'+' only (Arabic-Indic digits are converted first); a mobile wallet number is
 * 7–15 digits with an optional leading '+'. The server stays the authority.
 */
export function validatePayoutAccount(req: SetPayoutAccountRequest): Partial<Record<PayoutAccountField, PayoutAccountProblem>> {
  const out: Partial<Record<PayoutAccountField, PayoutAccountProblem>> = {};
  // Lengths are checked on the trimmed text because that is what setPayoutAccount sends.
  const holder = req.holderName.trim();
  if (!holder) out.holderName = 'required';
  else if (holder.length > PAYOUT_ACCOUNT_LIMITS.holderName) out.holderName = 'tooLong';

  const bank = (req.bankName ?? '').trim();
  if (bank.length > PAYOUT_ACCOUNT_LIMITS.bankName) out.bankName = 'tooLong';
  else if (req.method === 'BankAccount' && !bank) out.bankName = 'required';

  const details = compact(req.accountNumber);
  if (!details) out.accountNumber = 'required';
  else if (details.length < PAYOUT_ACCOUNT_LIMITS.accountMin || details.length > PAYOUT_ACCOUNT_LIMITS.accountMax) out.accountNumber = 'length';
  else if (!/^[A-Za-z0-9+-]+$/.test(details)) out.accountNumber = 'characters';
  else if (req.method === 'MobileWallet' && !/^\+?[0-9]{7,15}$/.test(details)) out.accountNumber = 'wallet';
  return out;
}

export const earningsKeys = {
  all: ['consultation', 'earnings'] as const,
  page: (pageNumber: number) => ['consultation', 'earnings', 'ledger', pageNumber] as const,
  statements: (pageNumber: number) => ['consultation', 'earnings', 'statements', pageNumber] as const,
  statementDocument: (statementId: string) => ['consultation', 'earnings', 'statement-document', statementId] as const,
  payoutAccount: ['consultation', 'earnings', 'payout-account'] as const,
};

export const earningsApi = {
  getEarnings: (pageNumber = 1, pageSize = 20) =>
    apiFetch<EarningsResponse>('/consultants/me/earnings', { query: { pageNumber, pageSize } }),
  getStatements: (pageNumber = 1, pageSize = 10) =>
    apiFetch<PagedResult<StatementResponse>>('/consultants/me/statements', { query: { pageNumber, pageSize } }),
  /** Statement as structured JSON; `columns` (24–64, clamped by the server) sizes the thermal layout. */
  statementDocument: (statementId: string, columns: number) =>
    apiFetch<PrintableDocument>(`/consultants/me/statements/${statementId}/print`, { query: { columns } }),
  statementPdf: (statementId: string) =>
    apiFetch<Blob>(`/consultants/me/statements/${statementId}/print.pdf`, { responseType: 'blob' }),
  /** The caller's payout account, or `null` when none is set yet (404 PAYOUT_ACCOUNT_NOT_FOUND). */
  getPayoutAccount: async (): Promise<PayoutAccountResponse | null> => {
    try {
      return await apiFetch<PayoutAccountResponse>('/consultants/me/payout-account');
    } catch (e) {
      if (e instanceof ApiError && e.status === 404 && e.code === 'PAYOUT_ACCOUNT_NOT_FOUND') return null;
      throw e;
    }
  },
  /** Whitespace is stripped by the server too; the raw account number is never returned. */
  setPayoutAccount: (body: SetPayoutAccountRequest) =>
    apiFetch<PayoutAccountResponse>('/consultants/me/payout-account', {
      method: 'PUT',
      body: {
        method: body.method,
        holderName: body.holderName.trim(),
        accountNumber: compact(body.accountNumber),
        bankName: body.bankName?.trim() ? body.bankName.trim() : null,
      },
    }),
};
