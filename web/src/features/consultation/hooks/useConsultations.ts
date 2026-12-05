import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import { consultationKeys } from '../api/pharmacistApi';
import {
  consultationApi,
  resolveListQuery,
  type ConsultationListQuery,
  type RedFlagReviewDecision,
} from '../api/consultationApi';
import { herbApi, resolveHerbQuery, type HerbListQuery } from '../api/herbApi';
import { prescriptionApi, type IssueHerbalPrescriptionRequest } from '../api/prescriptionApi';
import {
  videoApi,
  type StartVideoResponse,
  type VideoTokenResponse,
} from '../api/videoApi';

/** List of consultations — status filter + paging only (contract §3.5). */
export function useConsultationList(query: ConsultationListQuery) {
  const resolved = resolveListQuery(query);
  return useQuery({
    queryKey: [...consultationKeys.list, resolved],
    queryFn: () => consultationApi.listConsultations(resolved),
  });
}

/** One consultation's detail (chat room + prescription + video session). */
export function useConsultationDetail(id: string) {
  return useQuery({
    queryKey: consultationKeys.detail(id),
    queryFn: () => consultationApi.getConsultation(id),
    enabled: Boolean(id),
  });
}

/**
 * Clinical summary of one patient (staff view, contract §3.2). Callers
 * must only enable it when consent was granted and the role is
 * Pharmacist/Doctor — see ClinicalSummaryCard.
 */
export function useClinicalSummary(patientId: string, enabled: boolean) {
  return useQuery({
    queryKey: consultationKeys.clinicalSummary(patientId),
    queryFn: () => consultationApi.getClinicalSummary(patientId),
    enabled: enabled && Boolean(patientId),
  });
}

function useInvalidateConsultation() {
  const queryClient = useQueryClient();
  return (id: string) => {
    // Prefix invalidation: every status/page variant of the list goes stale.
    void queryClient.invalidateQueries({ queryKey: consultationKeys.list });
    void queryClient.invalidateQueries({ queryKey: consultationKeys.detail(id) });
  };
}

/**
 * A 409 from accept/reject means the server-side state differs
 * from what the UI showed (BACKEND_FIXES.md #10: an expired accept flips
 * the consultation to Expired AND saves before returning 409). So a 409
 * invalidates list + detail just like a success — otherwise the UI keeps
 * showing the stale status. Other errors only toast.
 */
function useConsultationMutation<TInput extends { id: string }>(
  run: (input: TInput) => Promise<unknown>,
  toastKey: string,
  opts?: { onSuccess?: () => void },
) {
  const invalidate = useInvalidateConsultation();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: async (input: TInput) => {
      await run(input);
      return input.id;
    },
    onSuccess: (id) => {
      invalidate(id);
      notify(t(toastKey));
      opts?.onSuccess?.();
    },
    onError: (e, input) => {
      if (e instanceof ApiError && e.status === 409) invalidate(input.id);
      notify(e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

export function useAcceptConsultation(opts?: { onSuccess?: () => void }) {
  return useConsultationMutation(
    ({ id, fee }: { id: string; fee: number }) => consultationApi.acceptConsultation(id, fee),
    'consultation.toast.accepted',
    opts,
  );
}

export function useRejectConsultation(opts?: { onSuccess?: () => void }) {
  return useConsultationMutation(
    ({ id, reason }: { id: string; reason: string }) => consultationApi.rejectConsultation(id, reason),
    'consultation.toast.rejected',
    opts,
  );
}

/**
 * POST /{id}/red-flag-review (guide §3.6, BACKEND_FIXES.md #6) —
 * assigned pharmacist only, Pending + unreviewed flag only (the server
 * 409s otherwise, and a 409 invalidates list + detail like accept/reject
 * — see useConsultationMutation). `Cleared` unblocks accept/prescribe;
 * `EmergencyReferral` rejects the consultation.
 */
export function useReviewRedFlag(opts?: { onSuccess?: () => void }) {
  return useConsultationMutation(
    ({ id, decision, notes }: { id: string; decision: RedFlagReviewDecision; notes?: string | null }) =>
      consultationApi.reviewRedFlag(id, decision, notes),
    'consultation.toast.redFlagReviewed',
    opts,
  );
}

/** Herbs approved for prescription — server-side search, only while the picker is open (Step 7). */
export function useHerbs(query: HerbListQuery, enabled: boolean) {
  const resolved = resolveHerbQuery(query);
  return useQuery({
    queryKey: [...consultationKeys.herbs, resolved],
    queryFn: () => herbApi.listHerbs(resolved),
    enabled,
  });
}

/**
 * Video mutations (Step 7) — like useConsultationMutation, but the
 * response matters: the caller opens the Jitsi frame from the returned
 * `serverUrl` / `roomName` / `token`. A 409 invalidates list + detail
 * (the call already ended or the status moved on — fix #10 pattern).
 *
 * `toastKey` may be null: the video-token call reports its failure
 * inline in the panel (a 409 there means "the call ended"), so it must
 * not ALSO toast.
 */
function useVideoMutation<TResult>(
  run: (id: string) => Promise<TResult>,
  toastKey: string | null,
  opts?: { onSuccess?: (result: TResult) => void },
) {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: run,
    onSuccess: (result, id) => {
      void queryClient.invalidateQueries({ queryKey: consultationKeys.list });
      void queryClient.invalidateQueries({ queryKey: consultationKeys.detail(id) });
      if (toastKey) notify(t(toastKey));
      opts?.onSuccess?.(result);
    },
    onError: (e, id) => {
      if (e instanceof ApiError && e.status === 409) {
        void queryClient.invalidateQueries({ queryKey: consultationKeys.list });
        void queryClient.invalidateQueries({ queryKey: consultationKeys.detail(id) });
      }
      if (toastKey) notify(e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/** POST /{id}/start-video — pharmacist only, from ActiveChat. Returns the pharmacist's token. */
export function useStartVideo(opts?: { onSuccess?: (result: StartVideoResponse) => void }) {
  return useVideoMutation<StartVideoResponse>(
    (id) => videoApi.startVideo(id),
    'consultation.toast.videoStarted',
    opts,
  );
}

/** POST /{id}/video-token — pharmacist rejoin only while InVideoCall (the patient joins from Flutter). No toast (see above). */
export function useVideoToken(opts?: { onSuccess?: (result: VideoTokenResponse) => void }) {
  return useVideoMutation<VideoTokenResponse>((id) => videoApi.getVideoToken(id), null, opts);
}

/** POST /{id}/end-video — pharmacist only, from InVideoCall; the consultation returns to ActiveChat. */
export function useEndVideo(opts?: { onSuccess?: () => void }) {
  return useConsultationMutation(
    ({ id }: { id: string }) => videoApi.endVideo(id),
    'consultation.toast.videoEnded',
    opts,
  );
}

/**
 * POST /{id}/herbal-prescription — assigned pharmacist only, in
 * ActiveChat / InVideoCall, gated on `consultation.case.manage` (the
 * detail page hides the button otherwise). Success closes the chat and
 * completes the consultation — the detail refetch shows the prescription
 * summary and the chat composer locks (live, via PrescriptionIssued).
 */
export function useIssuePrescription(opts?: { onSuccess?: () => void }) {
  return useConsultationMutation(
    ({ id, request }: { id: string; request: IssueHerbalPrescriptionRequest }) =>
      prescriptionApi.issueHerbalPrescription(id, request),
    'consultation.toast.prescriptionIssued',
    opts,
  );
}
