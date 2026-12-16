import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import {
  adminSuperadminApi,
  resolveSuperadminListQuery,
  superadminKeys,
  type CreateSuperadminRequest,
  type SuperadminListQuery,
  type UpdateSuperadminStatusRequest,
} from '../api/adminSuperadminApi';

/**
 * Maps the create-superadmin endpoint's error codes to friendly locale
 * keys (same pattern as `provisionErrorKey` in useProvisionConsultant).
 * The dialog renders the mapped message when present, otherwise the raw
 * backend envelope message (`ApiError.message`) — never a new parse.
 */
export function createSuperadminErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'EMAIL_ALREADY_EXISTS') return 'admin.superadmins.errors.emailTaken';
    if (e.code === 'PHONE_ALREADY_EXISTS') return 'admin.superadmins.errors.phoneTaken';
    if (e.code === 'VALIDATION_ERROR') return 'admin.superadmins.errors.validation';
  }
  return null;
}

/**
 * Maps the status-change endpoint's error codes to friendly locale
 * keys. The page renders the mapped message when present, otherwise
 * the raw backend envelope message — never a new parse. The two 409
 * guards are deactivation-only (the backend has no guards on
 * activation), but the mapping covers them wherever they appear.
 */
export function superadminStatusErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'CANNOT_DEACTIVATE_SELF') return 'admin.superadmins.cannotDeactivateSelf';
    if (e.code === 'LAST_SUPERADMIN_PROTECTED') return 'admin.superadmins.lastSuperadmin';
    if (e.code === 'USER_NOT_FOUND') return 'admin.superadmins.notFound';
  }
  return null;
}

function useInvalidateSuperadmins() {
  const queryClient = useQueryClient();
  return () => {
    void queryClient.invalidateQueries({ queryKey: superadminKeys.all });
  };
}

/**
 * One page of the SuperAdmin accounts — GET /api/admin/superadmins,
 * newest first (the backend orders by CreatedAt descending). Thin
 * wrapper, same pattern as useAdminConsultants.
 */
export function useAdminSuperadmins(query: SuperadminListQuery = {}) {
  const resolved = resolveSuperadminListQuery(query);
  return useQuery({
    queryKey: superadminKeys.list(resolved),
    queryFn: () => adminSuperadminApi.listSuperadmins(resolved),
  });
}

/**
 * Create a SuperAdmin (`POST /api/admin/superadmins`). The list
 * refreshes on success; the dialog renders its own inline success /
 * error states, so this mutation toasts nothing — the caller reads
 * `isSuccess` / `isError` / `data` / `error` and shows them.
 */
export function useCreateSuperadmin() {
  const invalidate = useInvalidateSuperadmins();
  return useMutation({
    mutationFn: (request: CreateSuperadminRequest) =>
      adminSuperadminApi.createSuperadmin(request),
    onSuccess: () => invalidate(),
  });
}

/**
 * Activate / deactivate one SuperAdmin (`PATCH
 * /api/admin/superadmins/{userId}/status`). The list refreshes on
 * success. A 404 means the account is gone (deleted from another
 * device) — still invalidate, so the list drops the stale row (same
 * pattern as the notification mark/delete mutations).
 */
export function useUpdateSuperadminStatus() {
  const invalidate = useInvalidateSuperadmins();
  return useMutation({
    mutationFn: ({ userId, request }: { userId: string; request: UpdateSuperadminStatusRequest }) =>
      adminSuperadminApi.updateSuperadminStatus(userId, request),
    onSuccess: () => invalidate(),
    onError: (e) => {
      if (e instanceof ApiError && e.status === 404) invalidate();
    },
  });
}
