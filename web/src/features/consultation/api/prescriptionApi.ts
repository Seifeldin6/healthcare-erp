import { apiFetch } from '@/shared/api/client';
import type { PrescriptionItemDto, PrescriptionItemType } from './consultationApi';

/**
 * Unified prescription — repo backend 679a664 (`IssuePrescriptionRequest`
 * / `PrescriptionResponse`). The old herbal-only endpoint
 * `POST …/herbal-prescription` is GONE; the unified endpoint takes
 * `items[]` with a per-row `itemType` ('Herb' | 'Medication').
 *
 * - Assigned pharmacist only, in `ActiveChat`, `InVideoCall` or
 *   `Confirmed`, gated on `consultation.case.manage` — NOT
 *   `consultation.recommendation.issue` (that key does not exist in
 *   the backend at all — BACKEND_FIXES.md #19 / Step 3 discovery).
 * - Every item needs `name` + `dosage`; `Herb` items with `herbId`
 *   are verified against the catalog (unknown id → 400). At least one
 *   item is required; `durationDays` defaults to 30 and must be > 0.
 * - Issuing closes the chat room (`chatRoomClosed: true` in the
 *   response, SignalR `PrescriptionIssued` with `IsChatClosed=true`)
 *   and completes the consultation. There is no correction path.
 * - `interactionWarnings` is free text the pharmacist writes — the
 *   backend does NOT check items against the catalog's
 *   contraindications or the patient's allergies/medications beyond
 *   the intake allergy block at issue time, so the UI must not imply
 *   that a full check happened.
 */
export interface CreatePrescriptionItemRequest {
  itemType: PrescriptionItemType;
  herbId?: string | null;
  name: string;
  dosage: string;
  frequency?: string | null;
  duration?: string | null;
  instructions?: string | null;
}

export interface IssuePrescriptionRequest {
  clinicalDiagnosisSummary?: string | null;
  items: CreatePrescriptionItemRequest[];
  interactionWarnings?: string | null;
  dietaryAndLifestyleInstructions?: string | null;
  /** Required, must be > 0 (the backend returns 400 otherwise). */
  durationDays: number;
  pdfDocumentUrl?: string | null;
}

export interface PrescriptionResponse {
  prescriptionId: string;
  prescriptionNumber: string;
  consultationId: string;
  patientId: string;
  /** Renamed by the repo backend (679a664): was `pharmacistProfileId`. */
  consultantProfileId: string;
  clinicalDiagnosisSummary?: string | null;
  interactionWarnings?: string | null;
  dietaryAndLifestyleInstructions?: string | null;
  durationDays: number;
  pdfDocumentUrl?: string | null;
  issuedAtUtc: string;
  /** "Completed" on success. */
  consultationStatus: string | null;
  /** Always true — issuing closes the chat. */
  chatRoomClosed: boolean;
  items: PrescriptionItemDto[];
}

const base = '/consultations';

export const prescriptionApi = {
  /**
   * POST /{id}/prescriptions. 400 when durationDays <= 0, no items
   * were sent, an item has no name/dosage, or a Herb item's herbId is
   * unknown to the catalog; 409 when the consultation is not
   * ActiveChat / InVideoCall / Confirmed.
   */
  issuePrescription(
    id: string,
    request: IssuePrescriptionRequest,
  ): Promise<PrescriptionResponse> {
    return apiFetch<PrescriptionResponse>(`${base}/${id}/prescriptions`, {
      method: 'POST',
      body: request,
    });
  },
};
