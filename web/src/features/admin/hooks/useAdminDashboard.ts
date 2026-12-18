import { useQuery } from '@tanstack/react-query';
import { adminDashboardApi, adminDashboardKeys } from '../api/adminDashboardApi';

/**
 * The SuperAdmin dashboard — GET /api/admin/dashboard (no pagination,
 * no filters). Thin wrapper, same pattern as useDashboard.
 */
export function useAdminDashboard() {
  return useQuery({
    queryKey: adminDashboardKeys.dashboard,
    queryFn: () => adminDashboardApi.getDashboard(),
  });
}
