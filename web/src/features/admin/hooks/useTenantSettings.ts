import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useToast } from '@/shared/components/toastContext';
import {
  tenantSettingsApi,
  tenantSettingsErrorKey,
  tenantSettingsKeys,
  type UpdateTenantSettingsRequest,
} from '../api/tenantSettingsApi';

/**
 * The tenant's hospital centers — GET
 * /api/hospital-bookings/hospitals, the global list of active
 * centers, filtered client-side by the session tenantId (there is
 * no tenant settings GET and no tenant filter on the endpoint, so
 * the page does the filtering). The query key is tenant-scoped only
 * through the filter the page applies; the list itself is the same
 * for every authenticated user.
 */
export function useTenantCenters() {
  return useQuery({
    queryKey: tenantSettingsKeys.centers,
    queryFn: () => tenantSettingsApi.listCenters(),
  });
}

/**
 * PATCH /api/tenant/settings — TenantAdmin only. On success the
 * centers query is invalidated (the current-value badges refresh)
 * and a success toast shows. On error the mapped friendly message
 * is toasted, or the raw error when nothing maps.
 */
export function useUpdateTenantSettings() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (request: UpdateTenantSettingsRequest) =>
      tenantSettingsApi.updateSettings(request),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: tenantSettingsKeys.all });
      notify(t('tenant.settings.success'));
    },
    onError: (e) => {
      const key = tenantSettingsErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
