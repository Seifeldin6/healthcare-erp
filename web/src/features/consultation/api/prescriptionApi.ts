import { apiFetch } from '@/shared/api/client';
import type {
  HerbalPrescriptionDetailResponse,
  PrescribedHerbItem,
} from './consultationApi';

/**
 * Herbal prescription — API_CONTRACT.md §3.5 (endpoint) + §6.5 (DTOs),
 * live swagger: `IssueHerbalPrescriptionRequest` /
 * `IssueHerbalPrescriptionResponse` / `PrescribedHerbItem`.
 *
 * - Assigned pharmacist only, in `ActiveChat` or `InVideoCall`, gated on
 *   `consultation.case.manage` — NOT `consultation.recommendation.issue`
 *   (that key does not exist in the backend at all — BACKEND_FIXES.md
 *   #19 / Step 3 discovery).
 * - The request carries EITHER the `herbs` array OR a
 *   `prescribedHerbsJson` string — the array takes priority (contract
 *   §3.5). The UI always sends the array.
 * - Issuing does three things at once: creates the prescription, closes
 *   the chat room (`IsReadOnly = true`) and completes the consultation.
 *   There is no way to complete a consultation without a prescription,
 *   and no correction path (contract §7).
 * - `drugHerbInteractionWarnings` is free text the pharmacist writes —
 *   the backend does NOT check herbs against the catalog's
 *   contraindications or the patient's allergies/medications, so the UI
 *   must not imply that any check happened.
 */
export interface IssueHerbalPrescriptionRequest {
  clinicalDiagnosisSummary?: string | null;
  /** The UI always sends this (array wins over prescribedHerbsJson). */
  herbs?: PrescribedHerbItem[] | null;
  prescribedHerbsJson?: string | null;
  drugHerbInteractionWarnings?: string | null;
  dietaryAndLifestyleInstructions?: string | null;
  /** Required, must be > 0 (the backend returns 400 otherwise). */
  durationDays: number;
  pdfDocumentUrl?: string | null;
}

export interface IssueHerbalPrescriptionResponse extends HerbalPrescriptionDetailResponse {
  prescriptionId: string;
  consultationId: string;
  patientId: string;
  pharmacistProfileId: string;
  /** "Completed" on success. */
  consultationStatus: string | null;
  /** Always true — issuing closes the chat. */
  chatRoomClosed: boolean;
}

const base = '/telepharmacy/consultations';

export const prescriptionApi = {
  /**
   * POST /{id}/herbal-prescription. 400 when durationDays <= 0, no
   * herbs were sent, or prescribedHerbsJson is not valid JSON; 409 when
   * the consultation is not ActiveChat / InVideoCall.
   */
  issueHerbalPrescription(
    id: string,
    request: IssueHerbalPrescriptionRequest,
  ): Promise<IssueHerbalPrescriptionResponse> {
    return apiFetch<IssueHerbalPrescriptionResponse>(`${base}/${id}/herbal-prescription`, {
      method: 'POST',
      body: request,
    });
  },
};
