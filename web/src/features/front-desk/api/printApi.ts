import { apiFetch } from '@/shared/api/client';

/*
 * Printable documents as structured JSON (backend Erp.SharedKernel.Printing.PrintableDocument):
 *   GET /api/hospital-bookings/bookings/{id}/queue-ticket?columns=  (HospitalTicketRead: Patient, TenantAdmin, Reception, Doctor, Nurse)
 *   GET /api/hospital-bookings/bookings/{id}/receipt?columns=       (HospitalReceiptRead: Patient, TenantAdmin, Reception; 409 RECEIPT_NOT_AVAILABLE while unpaid)
 *   GET /api/inpatient/deposits/{depositId}/receipt?columns=        (HospitalFrontDeskWrite: TenantAdmin, Reception)
 * `columns` is clamped server-side to 24..64 (default 48). The same documents exist as server PDFs (`.pdf` suffix).
 */

export interface PrintField { label: string; value: string }
export interface PrintSection { heading: string | null; fields: PrintField[] }
export type ThermalAlign = 'left' | 'center' | 'right';
/** One pre-wrapped line of the thermal layout (at most `thermalColumns` characters). */
export interface ThermalLine { text: string; align: ThermalAlign; bold: boolean }

/** Tenant letterhead details; `logoUrl` is a short-lived signed link (JSON only, never in the PDF). */
export interface PrintLetterhead {
  legalName: string | null;
  email: string | null;
  taxRegistrationNumber: string | null;
  commercialRegistrationNumber: string | null;
  logoFileId: string | null;
  logoUrl: string | null;
  logoUrlExpiresAtUtc: string | null;
}

export interface PrintableDocument {
  documentType: string;
  documentNumber: string;
  title: string;
  issuedAtUtc: string;
  organizationName: string;
  organizationAddress: string | null;
  organizationPhone: string | null;
  sections: PrintSection[];
  footerText: string | null;
  thermalColumns: number;
  thermalLines: ThermalLine[];
  letterhead?: PrintLetterhead | null;
}

/** Thermal paper widths and the characters per line the backend wraps for. */
export type ThermalPaper = 58 | 80;
export const THERMAL_COLUMNS: Record<ThermalPaper, number> = { 58: 32, 80: 48 };

const HB = '/hospital-bookings/bookings';

export const printApi = {
  queueTicket: (bookingId: string, columns: number) =>
    apiFetch<PrintableDocument>(`${HB}/${bookingId}/queue-ticket`, { query: { columns } }),
  bookingReceipt: (bookingId: string, columns: number) =>
    apiFetch<PrintableDocument>(`${HB}/${bookingId}/receipt`, { query: { columns } }),
  depositReceipt: (depositId: string, columns: number) =>
    apiFetch<PrintableDocument>(`/inpatient/deposits/${depositId}/receipt`, { query: { columns } }),
};

export const printKeys = {
  all: ['printable-document'] as const,
  queueTicket: (bookingId: string) => ['printable-document', 'queue-ticket', bookingId] as const,
  bookingReceipt: (bookingId: string) => ['printable-document', 'booking-receipt', bookingId] as const,
  depositReceipt: (depositId: string) => ['printable-document', 'deposit-receipt', depositId] as const,
};
