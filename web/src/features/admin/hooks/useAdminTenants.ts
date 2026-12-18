import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import {
  adminTenantApi,
  adminTenantKeys,
  resolveAdminTenantListQuery,
  type AdminTenantListQuery,
  type CreateTenantRequest,
  type UpdateTenantSubscriptionRequest,
} from '../api/adminTenantApi';

/**
 * Maps the create-tenant endpoint's error codes to friendly locale
 * keys (same pattern as `provisionErrorKey` in
 * useProvisionConsultant). The dialog renders the mapped message
 * when present, otherwise the raw backend envelope message.
 */
export function createTenantErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'EMAIL_ALREADY_EXISTS') return 'admin.tenants.errors.emailTaken';
    if (e.code === 'PHONE_ALREADY_EXISTS') return 'admin.tenants.errors.phoneTaken';
    if (e.code === 'VALIDATION_ERROR') return 'admin.tenants.errors.validation';
  }
  return null;
}

/**
 * Maps the update-subscription endpoint's error codes to friendly
 * locale keys. The 400 VALIDATION_ERROR is the backend's "reason is
 * required" rejection — the dialog also validates the reason
 * client-side, so this fires only when the server disagrees.
 */
export function updateTenantSubscriptionErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 404 || e.code === 'TENANT_NOT_FOUND')
      return 'admin.tenants.subscriptionEdit.errors.notFound';
    if (e.code === 'VALIDATION_ERROR') return 'admin.tenants.subscriptionEdit.errors.validation';
  }
  return null;
}

/**
 * The SuperAdmin's tenant list — GET /api/admin/tenants, newest
 * first, with server-side subscription-status / tenant-type filters.
 * Thin wrapper, same pattern as useAdminConsultants.
 */
export function useAdminTenants(query: AdminTenantListQuery = {}) {
  const resolved = resolveAdminTenantListQuery(query);
  return useQuery({
    queryKey: [...adminTenantKeys.list, resolved],
    queryFn: () => adminTenantApi.listTenants(resolved),
  });
}

/**
 * Create a tenant (+ its initial TenantAdmin) — POST
 * /api/admin/tenants, SuperAdmin only. Invalidates the tenant list
 * on success so the new tenant appears immediately. The dialog
 * renders its own inline success/error states, so this mutation
 * toasts nothing.
 */
export function useCreateTenant() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateTenantRequest) => adminTenantApi.createTenant(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: adminTenantKeys.list });
    },
  });
}

/**
 * Update a tenant's subscription — PATCH
 * /api/admin/tenants/{tenantId}/subscription, SuperAdmin only.
 * Invalidates the tenant list on success so the row shows the new
 * status/plan/expiry immediately.
 */
export function useUpdateTenantSubscription() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ tenantId, request }: { tenantId: string; request: UpdateTenantSubscriptionRequest }) =>
      adminTenantApi.updateTenantSubscription(tenantId, request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: adminTenantKeys.list });
    },
  });
}
