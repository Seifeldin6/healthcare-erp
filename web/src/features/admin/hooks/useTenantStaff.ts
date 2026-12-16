import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import {
  resolveTenantStaffListQuery,
  tenantStaffApi,
  tenantStaffKeys,
  type CreateTenantStaffRequest,
  type TenantStaffListQuery,
} from '../api/tenantStaffApi';

/**
 * Maps the tenant-staff endpoints' error codes to friendly locale
 * keys (same pattern as `provisionErrorKey` in
 * useProvisionConsultant). The page/hook toasts the mapped message
 * when present, otherwise the raw backend envelope message — never a
 * new parse. 403/404 are matched on status: the backend sends no
 * distinct code for them beyond FORBIDDEN / USER_NOT_FOUND.
 */
export function tenantStaffErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'EMAIL_ALREADY_EXISTS') return 'admin.tenantStaff.errors.emailTaken';
    if (e.code === 'PHONE_ALREADY_EXISTS') return 'admin.tenantStaff.errors.phoneTaken';
    if (e.code === 'VALIDATION_ERROR') return 'admin.tenantStaff.errors.validation';
    if (e.code === 'SUBSCRIPTION_INACTIVE') return 'admin.tenantStaff.errors.subscriptionInactive';
    if (e.code === 'DEPARTMENT_NOT_IN_HOSPITAL') return 'admin.tenantStaff.errors.departmentNotInHospital';
    if (e.status === 403) return 'admin.tenantStaff.errors.forbidden';
    if (e.status === 404) return 'admin.tenantStaff.errors.notFound';
  }
  return null;
}

/**
 * The tenant's staff list — GET /api/tenant/staff, newest first.
 * Thin wrapper, same pattern as useAdminConsultants.
 */
export function useTenantStaff(query: TenantStaffListQuery = {}) {
  const resolved = resolveTenantStaffListQuery(query);
  return useQuery({
    queryKey: [...tenantStaffKeys.list, resolved],
    queryFn: () => tenantStaffApi.listTenantStaff(resolved),
  });
}

/**
 * POST /api/tenant/staff — TenantAdmin only. On success the list is
 * invalidated (the new staff member appears immediately) and a
 * success toast names them. On error the mapped key is toasted.
 * The caller (TenantStaffPage) closes the create dialog on success.
 */
export function useCreateTenantStaff() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (request: CreateTenantStaffRequest) =>
      tenantStaffApi.createTenantStaff(request),
    onSuccess: (created) => {
      void queryClient.invalidateQueries({ queryKey: tenantStaffKeys.list });
      notify(t('admin.tenantStaff.success', { name: created.fullName }));
    },
    onError: (e) => {
      const key = tenantStaffErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/**
 * PATCH /api/tenant/staff/{userId}/status — TenantAdmin only. On
 * success the list is invalidated (the new status shows immediately)
 * and a toast confirms the change. On error the mapped key is
 * toasted (403 = cross-tenant / privileged role, 404 = gone).
 */
export function useUpdateTenantStaffStatus() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: async ({
      userId,
      isActive,
      reason,
    }: {
      userId: string;
      isActive: boolean;
      reason?: string | null;
    }) =>
      // The account flag decides who can sign in; deactivating also revokes sessions.
      tenantStaffApi.updateTenantStaffStatus(userId, { isActive, reason: reason ?? null }),
    onSuccess: () => notify(t('admin.tenantStaff.statusChanged')),
    onSettled: () => {
      void queryClient.invalidateQueries({ queryKey: tenantStaffKeys.list });
    },
    onError: (e) => {
      const key = tenantStaffErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
