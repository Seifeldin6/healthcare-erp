import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import {
  adminConsultantApi,
  adminKeys,
  resolveAdminConsultantListQuery,
  type AdminConsultantListQuery,
  type AdminConsultantResponse,
  type UpdateConsultantStatusRequest,
  type VerifyConsultantRequest,
} from '../api/adminConsultantApi';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { ADMIN_PAYOUTS_ERRORS } from '@/shared/i18n/locales/modules/adminPayouts';

/**
 * The SuperAdmin's record of the consultants it added — GET
 * /api/admin/consultants, newest first (the backend orders by
 * CreatedAt descending). Thin wrapper, same pattern as
 * useConsultationHistory. The optional `specialization` /
 * `subscriptionStatus` filters are passed straight through to the
 * backend (server-side); omitting them lists everything, exactly as
 * before — existing callers are unaffected.
 */
export function useAdminConsultants(query: AdminConsultantListQuery = {}) {
  const resolved = resolveAdminConsultantListQuery(query);
  return useQuery({
    queryKey: [...adminKeys.list, resolved],
    queryFn: () => adminConsultantApi.listConsultants(resolved),
  });
}

/**
 * PATCH /api/admin/consultants/{consultantId}/status — SuperAdmin only.
 * Sets the consultant's account status (Active | Suspended) with a
 * required reason. Replaces the deprecated PATCH .../subscription alias.
 * On success the consultants list is invalidated and a toast confirms;
 * errors are mapped through ADMIN_PAYOUTS_ERRORS (CONSULTANT_NOT_FOUND,
 * VALIDATION_ERROR). `onSuccess` lets the caller close its dialog.
 */
export function useUpdateConsultantStatus(onSuccess?: (result: AdminConsultantResponse) => void) {
  return useApiMutation<{ consultantId: string; request: UpdateConsultantStatusRequest }, AdminConsultantResponse>({
    mutationFn: ({ consultantId, request }) => adminConsultantApi.updateConsultantStatus(consultantId, request),
    invalidate: [adminKeys.list],
    errorCodes: ADMIN_PAYOUTS_ERRORS,
    success: 'adminPayouts.status.success',
    onSuccess: (result) => onSuccess?.(result),
  });
}

/**
 * Maps the license-verify endpoint's errors to a friendly locale
 * key: 404 = CONSULTANT_NOT_FOUND (the row was deleted meanwhile).
 * The endpoint has no validation (the handler never 400s), so
 * anything else falls back to the raw message.
 */
export function verifyErrorKey(e: unknown): string | null {
  if (e instanceof ApiError && e.status === 404) {
    return 'admin.history.verifyDialog.errors.notFound';
  }
  return null;
}

/**
 * POST /api/consultations/consultants/{consultantId}/verify —
 * SuperAdmin only (UI-gated: the endpoint itself only requires any
 * logged-in user — known backend hole). On success the consultants
 * list is invalidated (the new verification status shows
 * immediately) and a toast confirms the decision (approved vs
 * rejected). On error the mapped key is toasted. The caller
 * (AdminHistoryPage) closes the dialog on success.
 */
export function useVerifyConsultant() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: ({
      consultantId,
      request,
    }: {
      consultantId: string;
      request: VerifyConsultantRequest;
    }) => adminConsultantApi.verifyConsultant(consultantId, request),
    onSuccess: (_data, variables) => {
      void queryClient.invalidateQueries({ queryKey: adminKeys.list });
      notify(
        t(
          variables.request.approve
            ? 'admin.history.verifyDialog.approved'
            : 'admin.history.verifyDialog.rejected',
        ),
      );
    },
    onError: (e) => {
      const key = verifyErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/** Pages fetched at most for the consultant picker (50 per page). */
const CONSULTANT_OPTION_PAGES = 10;

/**
 * Every consultant the SuperAdmin can pick in a filter (the payouts
 * queue's consultant picker): GET /api/admin/consultants walked page by
 * page (50 per page, the client cap) up to 500 consultants, since the
 * endpoint has no name search. Loaded only while `enabled` (the picker is
 * open or a consultant is already chosen), and cached for 5 minutes.
 */
export function useConsultantOptions(enabled: boolean) {
  return useQuery({
    queryKey: [...adminKeys.list, 'options'],
    enabled,
    staleTime: 5 * 60_000,
    queryFn: async () => {
      const all: AdminConsultantResponse[] = [];
      for (let pageNumber = 1; pageNumber <= CONSULTANT_OPTION_PAGES; pageNumber += 1) {
        const page = await adminConsultantApi.listConsultants({ pageNumber, pageSize: 50 });
        all.push(...(page.items ?? []));
        if (!page.totalPages || pageNumber >= page.totalPages) break;
      }
      return all;
    },
  });
}
