import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/*
 * Accounting module (backend Erp.Modules.Accounting): billable services
 * catalog, payers, price lists with price history, price quotes, running
 * bills and patient charges. All endpoints sit behind the HospitalBookings
 * module gate and are tenant-wide (no branch scoping).
 * Writes (catalog, payers, price lists) are TenantAdmin only; reads are
 * TenantStaff; running bills / patient charges are desk only (TenantAdmin,
 * Reception).
 */

export type ChargeableServiceType =
  | 'OutpatientExamination' | 'InpatientAdmissionFee' | 'InpatientStay'
  | 'InpatientProcedure' | 'InpatientMedication' | 'Consumable';
export const SERVICE_TYPES: readonly ChargeableServiceType[] = [
  'OutpatientExamination', 'InpatientAdmissionFee', 'InpatientStay', 'InpatientProcedure', 'InpatientMedication', 'Consumable',
];
export type BillingUnit = 'PerVisit' | 'PerDay' | 'PerProcedure' | 'PerUnit' | 'PerDose';
export const BILLING_UNITS: readonly BillingUnit[] = ['PerVisit', 'PerDay', 'PerProcedure', 'PerUnit', 'PerDose'];
export type PriceListKind = 'SelfPay' | 'Payer';
export type PriceListStatus = 'Active' | 'Archived';
export type PayerType = 'Insurance' | 'Corporate' | 'Government';
export const PAYER_TYPES: readonly PayerType[] = ['Insurance', 'Corporate', 'Government'];
export type ChargeItemStatus = 'Active' | 'Voided';
export type EncounterType = 'Outpatient' | 'Inpatient';
export type ChargePriceSource = 'PriceList' | 'SlotFee' | 'Override' | 'Free' | 'Unpriced';
export type ChargeSettlementStatus = 'PaidAtPointOfService' | 'OnAccount';

/** Backend code rule: `^[A-Za-z0-9][A-Za-z0-9_.-]{0,49}$`, stored UPPERCASE. */
export const SERVICE_CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9_.-]{0,49}$/;

export interface BillableServiceResponse {
  id: string; serviceType: ChargeableServiceType; code: string; name: string; nameAr: string | null; unit: BillingUnit;
  doctorUserId: string | null; departmentId: string | null; taxCategory: string | null; isActive: boolean; createdAt: string; updatedAt: string;
}
export interface CreateBillableServiceRequest {
  serviceType: ChargeableServiceType; code: string; name: string; unit: BillingUnit; nameAr?: string | null;
  doctorUserId?: string | null; departmentId?: string | null; taxCategory?: string | null; id?: string | null;
}
export interface UpdateBillableServiceRequest { name: string; unit: BillingUnit; isActive: boolean; nameAr?: string | null; taxCategory?: string | null }

export interface PayerResponse { id: string; name: string; payerType: PayerType; isActive: boolean; createdAt: string; updatedAt: string }

export interface PriceListResponse {
  id: string; name: string; kind: PriceListKind; payerId: string | null; branchId: string | null; currency: string;
  isDefault: boolean; status: PriceListStatus; archivedAtUtc: string | null; createdAt: string; updatedAt: string;
}
export interface PriceListItemResponse {
  id: string; priceListId: string; billableServiceId: string; serviceType: ChargeableServiceType; code: string; name: string; unit: BillingUnit;
  unitPrice: number; validFromUtc: string; validToUtc: string | null; changedByUserId: string; changeReason: string | null;
}
export interface PriceListDetailResponse { priceList: PriceListResponse; atUtc: string; items: PriceListItemResponse[] }
export interface CreatePriceListRequest { name: string; kind: PriceListKind; payerId?: string | null; branchId?: string | null; isDefault?: boolean; id?: string | null }

export interface PriceQuote {
  priceListItemId: string; priceListId: string; billableServiceId: string; serviceType: ChargeableServiceType; code: string; name: string;
  unit: BillingUnit; unitPrice: number; currency: string; isPayerPrice: boolean; payerId: string | null;
}
export interface PriceQuoteQuery {
  serviceType: ChargeableServiceType; code?: string; branchId?: string; doctorUserId?: string; departmentId?: string; payerId?: string;
}

export interface ChargeLineResponse {
  chargeItemId: string; encounterType: EncounterType; encounterId: string; branchId: string; serviceType: ChargeableServiceType | string;
  serviceCode: string | null; description: string | null; quantity: number; unitPrice: number; listUnitPrice: number | null; amount: number;
  currency: string; priceSource: ChargePriceSource | null; paymentMethod: string; settlementStatus: ChargeSettlementStatus;
  status: ChargeItemStatus; renderedAtUtc: string; voidReasonCode: string | null; voidedAtUtc: string | null;
}
export interface RunningBillGroup { serviceType: string; itemized: boolean; count: number; quantity: number; total: number; lines: ChargeLineResponse[] | null }
export interface RunningBillResponse {
  encounterType: EncounterType; encounterId: string; patientId: string; currency: string; groups: RunningBillGroup[];
  chargesTotal: number; paidAtPointOfServiceTotal: number; onAccountTotal: number; depositsTotal: number; depositRefundsTotal: number;
  balance: number; unpricedCount: number; voidedCount: number;
}

export const billingKeys = {
  all: ['billing'] as const,
  services: (q: object) => ['billing', 'services', q] as const,
  payers: (q: object) => ['billing', 'payers', q] as const,
  priceLists: (q: object) => ['billing', 'price-lists', q] as const,
  priceList: (id: string, at?: string) => ['billing', 'price-list', id, at ?? 'now'] as const,
  priceHistory: (listId: string, serviceId: string) => ['billing', 'price-history', listId, serviceId] as const,
  quote: (q: object) => ['billing', 'quote', q] as const,
  runningBill: (type: EncounterType, id: string) => ['billing', 'running-bill', type, id] as const,
  patientCharges: (patientId: string, q: object) => ['billing', 'patient-charges', patientId, q] as const,
};

const B = '/billing';

export const billingApi = {
  listServices: (q: { pageNumber?: number; pageSize?: number; serviceType?: ChargeableServiceType; q?: string; activeOnly?: boolean }) =>
    apiFetch<PagedResult<BillableServiceResponse>>(`${B}/services`, { query: { ...q } }),
  createService: (body: CreateBillableServiceRequest) =>
    apiFetch<BillableServiceResponse>(`${B}/services`, { method: 'POST', body: { ...body, id: body.id ?? crypto.randomUUID() } }),
  updateService: (id: string, body: UpdateBillableServiceRequest) => apiFetch<BillableServiceResponse>(`${B}/services/${id}`, { method: 'PUT', body }),

  listPayers: (q: { pageNumber?: number; pageSize?: number; activeOnly?: boolean }) =>
    apiFetch<PagedResult<PayerResponse>>(`${B}/payers`, { query: { ...q } }),
  createPayer: (body: { name: string; payerType: PayerType }) =>
    apiFetch<PayerResponse>(`${B}/payers`, { method: 'POST', body: { ...body, id: crypto.randomUUID() } }),
  updatePayer: (id: string, body: { name: string; payerType: PayerType; isActive: boolean }) =>
    apiFetch<PayerResponse>(`${B}/payers/${id}`, { method: 'PUT', body }),

  listPriceLists: (q: { pageNumber?: number; pageSize?: number; kind?: PriceListKind; payerId?: string; branchId?: string; status?: PriceListStatus }) =>
    apiFetch<PagedResult<PriceListResponse>>(`${B}/price-lists`, { query: { ...q } }),
  getPriceList: (id: string, at?: string) => apiFetch<PriceListDetailResponse>(`${B}/price-lists/${id}`, { query: { at } }),
  createPriceList: (body: CreatePriceListRequest) =>
    apiFetch<PriceListResponse>(`${B}/price-lists`, { method: 'POST', body: { ...body, id: body.id ?? crypto.randomUUID() } }),
  makeDefault: (id: string) => apiFetch<PriceListResponse>(`${B}/price-lists/${id}/make-default`, { method: 'POST' }),
  setPrice: (listId: string, serviceId: string, unitPrice: number, reason: string | null) =>
    apiFetch<PriceListItemResponse>(`${B}/price-lists/${listId}/items/${serviceId}`, { method: 'PUT', body: { unitPrice, reason } }),
  archivePriceList: (id: string, reason: string) =>
    apiFetch<PriceListResponse>(`${B}/price-lists/${id}/archive`, { method: 'POST', body: { reason } }),
  priceHistory: (listId: string, serviceId: string) =>
    apiFetch<PriceListItemResponse[]>(`${B}/price-lists/${listId}/history`, { query: { serviceId } }),
  quote: (q: PriceQuoteQuery) => apiFetch<PriceQuote>(`${B}/price-quote`, { query: { ...q } }),

  runningBill: (type: EncounterType, encounterId: string) => apiFetch<RunningBillResponse>(`${B}/running-bills/${type}/${encounterId}`),
  patientCharges: (patientId: string, q: { pageNumber?: number; pageSize?: number; from?: string; to?: string; encounterType?: EncounterType; status?: ChargeItemStatus }) =>
    apiFetch<PagedResult<ChargeLineResponse>>(`${B}/patients/${patientId}/charges`, { query: { ...q } }),
};
