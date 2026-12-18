import { useMutation } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { OWNER_CONSOLE_ERRORS } from '@/shared/i18n/locales/modules/ownerConsole';
import { adminConsoleKeys } from '../api/adminConsoleApi';
import { superadminKeys } from '../api/adminSuperadminApi';
import {
  adminUserApi,
  type AdminUserResponse,
  type CreateAdminUserRequest,
  type UpdateAdminUserStatusRequest,
} from '../api/adminUserApi';

/**
 * Maps the create-user endpoint's error codes to friendly locale keys
 * (same pattern as `provisionErrorKey` in useProvisionConsultant).
 * The dialog renders the mapped message when present, otherwise the
 * raw backend envelope message.
 */
export function createAdminUserErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'EMAIL_ALREADY_EXISTS') return 'admin.users.errors.emailTaken';
    if (e.code === 'PHONE_ALREADY_EXISTS') return 'admin.users.errors.phoneTaken';
    if (e.status === 404 || e.code === 'TENANT_NOT_FOUND')
      return 'admin.users.errors.tenantNotFound';
    if (e.code === 'VALIDATION_ERROR') return 'admin.users.errors.validation';
  }
  return null;
}

/**
 * Create a staff user in a tenant — POST /api/admin/users,
 * SuperAdmin only. The dialog renders its own inline success/error
 * states, so this mutation toasts nothing. There is no users list to
 * invalidate: the backend has no GET /api/admin/users.
 */
export function useCreateAdminUser() {
  return useMutation({
    mutationFn: (request: CreateAdminUserRequest) => adminUserApi.createUser(request),
  });
}

export interface UpdateAdminUserStatusVars {
  userId: string;
  request: UpdateAdminUserStatusRequest;
}

/**
 * Change any account's active status — PATCH /api/admin/users/{userId}/
 * status, SuperAdmin only. Toasts "activated"/"deactivated" only after
 * the backend confirmed, maps 404 USER_NOT_FOUND and the 409
 * CANNOT_DEACTIVATE_SELF / LAST_SUPERADMIN_PROTECTED guards to
 * friendly messages, and refreshes the lists that show accounts: the
 * console's subscribers (consultant `isActive`) and the super admins.
 */
export function useUpdateAdminUserStatus(onSuccess?: (user: AdminUserResponse, vars: UpdateAdminUserStatusVars) => void) {
  const { t } = useTranslation();
  return useApiMutation<UpdateAdminUserStatusVars, AdminUserResponse>({
    mutationFn: ({ userId, request }) => adminUserApi.updateUserStatus(userId, request),
    invalidate: [adminConsoleKeys.subscribersRoot, adminConsoleKeys.summary, superadminKeys.all],
    errorCodes: OWNER_CONSOLE_ERRORS,
    success: (user) => t(user.isActive ? 'ownerConsole.users.activated' : 'ownerConsole.users.deactivated'),
    onSuccess,
  });
}
