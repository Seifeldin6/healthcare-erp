import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { PrintableDocument } from '@/features/front-desk/api/printApi';
import type {
  ClinicalVisitResponse,
  CompleteVisitRequest,
  HospitalVisitSummaryResponse,
  PatientVisitsQuery,
  PrescriptionItemRequest,
  ResearchAnalyticsQuery,
  ResearchAnalyticsResponse,
  VisitPrescriptionDto,
  VisitPrintResponse,
  VisitReportItemResponse,
  VisitReportQuery,
} from './types';

/**
 * Visits, prescription items, print, reports & analytics — staff
 * endpoints of the HospitalBookings module
 * (`VisitAndAnalyticsEndpoints.cs`, policies in `Erp.Api/Program.cs`).
 *
 * - `POST /bookings/{bookingId}/visit` → 200 (NOT 201)
 *   `ClinicalVisitResponse` with the created prescription embedded.
 *   Policy `HospitalClinicalWrite` = Doctor ONLY (SuperAdmin /
 *   TenantAdmin / Reception / Nurse → 403). The handler admits only the
 *   booking's own doctor (`booking.doctorUserId`, 403 `FORBIDDEN`
 *   otherwise) and only a `CheckedIn` booking or a `Confirmed` +
 *   `WalkIn` + `Paid` booking (anything else → 409
 *   `INVALID_STATUS_TRANSITION`). A second visit for the same booking →
 *   409 `CONFLICT`. Always creates one prescription, even with no items
 *   (A19). Allowed while the module is read-only
 *   (`AllowWhenModuleReadOnly`).
 * - `POST /visits/{visitId}/prescription/items` → 200, the FULL
 *   refreshed `VisitPrescriptionDto` (not just the created item).
 *   Policy `HospitalClinicalWrite` (Doctor only), and only the visit's
 *   own doctor (403 `FORBIDDEN`). Blank name/dosage → 400
 *   `VALIDATION_ERROR`; 404 `VISIT_NOT_FOUND`; no prescription for the
 *   visit → 404 `RESOURCE_NOT_FOUND`. Allowed while read-only.
 * - `PUT /visits/{visitId}/prescription/items/{itemId}` → 200, full
 *   refreshed prescription. FULL replace — omitting
 *   `frequency`/`duration`/`instructions` clears them to `null`.
 *   Item missing/not in this prescription → 404 `RESOURCE_NOT_FOUND`.
 *   Same policy and ownership rule as add.
 * - `DELETE /visits/{visitId}/prescription/items/{itemId}` → 200, full
 *   refreshed prescription without the (soft-deleted) item. Same policy
 *   and ownership rule as add.
 * - Visit print, policy `HospitalVisitPrint` = Patient / Doctor only
 *   (Nurse, Reception, TenantAdmin, SuperAdmin → 403). In the handler a
 *   Doctor may print only a visit he treated (another doctor's visit →
 *   404 `VISIT_NOT_FOUND`, it does not reveal the visit exists); a
 *   Patient only his own (or a linked dependent's). Every print is
 *   audited.
 *   - `GET /visits/{visitId}/print` → `VisitPrintResponse` JSON for an
 *     on-screen print view.
 *   - `GET /visits/{visitId}/print.pdf` → server-rendered PDF of the
 *     visit report (`application/pdf`).
 *   - `GET /visits/{visitId}/prescription/print` → `PrintableDocument`
 *     JSON (sections + a ready thermal layout; `columns` clamped to
 *     24–64, default 48 — 32 suits 58 mm paper, 48 suits 80 mm).
 *     404 `RESOURCE_NOT_FOUND` when the visit has no prescription.
 *   - `GET /visits/{visitId}/prescription/print.pdf` → server-rendered
 *     prescription PDF.
 * - `GET /patients/{patientId}/visits` → paged
 *   `HospitalVisitSummaryResponse`, `visitedAtUtc` desc, completed
 *   visits only. Policy `HospitalClinicalRead` = Doctor / Nurse only.
 *   The handler then requires an active care relationship (the doctor
 *   of, or a nurse on the care team of, a Confirmed / CheckedIn booking
 *   until its end + 24 h, or a Completed one until 30 days after the
 *   visit) — otherwise 403 `FORBIDDEN`. Other tenants' visits appear
 *   only under the patient's history-sharing consent.
 * - `GET /reports/visits` → paged `VisitReportItemResponse`, one row
 *   per BOOKING (`scheduledStartUtc` desc), a booking with no visit yet
 *   still appears with null visit fields. Policy `HospitalStaffRead`.
 *   A Doctor is always scoped to his own bookings.
 * - `GET /analytics/research` → 200 `ResearchAnalyticsResponse`
 *   (single aggregate object, NOT paged). Policy
 *   `HospitalAnalyticsRead` (SuperAdmin / TenantAdmin / Doctor).
 */
/**
 * The prescription print is the platform-wide `PrintableDocument`
 * (`Erp.SharedKernel.Printing.PrintableDocument`: sections, footer, a
 * ready thermal layout for `thermalColumns` characters, optional tenant
 * letterhead with a short-lived logo link). Its type lives with the other
 * printable documents; re-exported here for the visit callers.
 */
export type { PrintableDocument };

const base = '/hospital-bookings';

export const visitsApi = {
  /**
   * POST /bookings/{bookingId}/visit — 200 with the created visit +
   * prescription. One visit per booking (409 `CONFLICT` on a second).
   */
  completeVisit(bookingId: string, request: CompleteVisitRequest): Promise<ClinicalVisitResponse> {
    return apiFetch<ClinicalVisitResponse>(`${base}/bookings/${bookingId}/visit`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * POST /visits/{visitId}/prescription/items — returns the FULL
   * refreshed prescription, not just the created item.
   */
  addPrescriptionItem(
    visitId: string,
    request: PrescriptionItemRequest,
  ): Promise<VisitPrescriptionDto> {
    return apiFetch<VisitPrescriptionDto>(`${base}/visits/${visitId}/prescription/items`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * PUT /visits/{visitId}/prescription/items/{itemId} — FULL replace;
   * omitted optional fields are cleared to `null`. Returns the FULL
   * refreshed prescription.
   */
  updatePrescriptionItem(
    visitId: string,
    itemId: string,
    request: PrescriptionItemRequest,
  ): Promise<VisitPrescriptionDto> {
    return apiFetch<VisitPrescriptionDto>(
      `${base}/visits/${visitId}/prescription/items/${itemId}`,
      { method: 'PUT', body: request },
    );
  },

  /**
   * DELETE /visits/{visitId}/prescription/items/{itemId} — soft
   * delete; returns the FULL refreshed prescription without the item.
   */
  deletePrescriptionItem(visitId: string, itemId: string): Promise<VisitPrescriptionDto> {
    return apiFetch<VisitPrescriptionDto>(
      `${base}/visits/${visitId}/prescription/items/${itemId}`,
      { method: 'DELETE' },
    );
  },

  /**
   * GET /visits/{visitId}/print — print-ready JSON for the on-screen
   * print view. The same content is also served as a PDF
   * (`printVisitPdf`).
   */
  printVisit(visitId: string): Promise<VisitPrintResponse> {
    return apiFetch<VisitPrintResponse>(`${base}/visits/${visitId}/print`);
  },

  /** GET /visits/{visitId}/print.pdf — the visit report as a server-rendered PDF. */
  printVisitPdf(visitId: string): Promise<Blob> {
    return apiFetch<Blob>(`${base}/visits/${visitId}/print.pdf`, { responseType: 'blob' });
  },

  /**
   * GET /visits/{visitId}/prescription/print — the prescription as a
   * `PrintableDocument` (structured sections + a thermal layout for
   * `columns` characters per line; the server clamps it to 24–64,
   * default 48).
   */
  printPrescription(visitId: string, columns?: number): Promise<PrintableDocument> {
    return apiFetch<PrintableDocument>(
      `${base}/visits/${visitId}/prescription/print`,
      columns === undefined ? {} : { query: { columns } },
    );
  },

  /** GET /visits/{visitId}/prescription/print.pdf — the prescription as a server-rendered PDF. */
  printPrescriptionPdf(visitId: string): Promise<Blob> {
    return apiFetch<Blob>(`${base}/visits/${visitId}/prescription/print.pdf`, {
      responseType: 'blob',
    });
  },

  /**
   * GET /patients/{patientId}/visits — clinical history (Doctor /
   * Nurse with an active care relationship; 403 otherwise). No 404: a
   * patient with no visits → empty page.
   */
  listPatientVisits(
    patientId: string,
    query: PatientVisitsQuery = {},
  ): Promise<PagedResult<HospitalVisitSummaryResponse>> {
    const { pageNumber = 1, pageSize = 50 } = query;
    return apiFetch<PagedResult<HospitalVisitSummaryResponse>>(
      `${base}/patients/${patientId}/visits`,
      { query: { pageNumber, pageSize } },
    );
  },

  /** GET /reports/visits — one row per booking, `scheduledStartUtc` desc. */
  listVisitReports(query: VisitReportQuery = {}): Promise<PagedResult<VisitReportItemResponse>> {
    const { pageNumber = 1, pageSize = 50, ...filters } = query;
    return apiFetch<PagedResult<VisitReportItemResponse>>(`${base}/reports/visits`, {
      query: { ...filters, pageNumber, pageSize },
    });
  },

  /**
   * GET /analytics/research — single aggregate object (not paged).
   * SuperAdmin / TenantAdmin / Doctor only.
   */
  getResearchAnalytics(query: ResearchAnalyticsQuery): Promise<ResearchAnalyticsResponse> {
    return apiFetch<ResearchAnalyticsResponse>(`${base}/analytics/research`, {
      query: { from: query.from, to: query.to },
    });
  },
};
