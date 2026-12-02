import { useQuery } from '@tanstack/react-query';
import { consultationKeys } from '../api/pharmacistApi';
import { dashboardApi } from '../api/dashboardApi';

/**
 * The pharmacist dashboard (contract §3.7, Step 8).
 *
 * The query key is `consultationKeys.dashboard` — the SAME key the
 * availability toggle invalidates on success (usePharmacistProfile), so
 * flipping availability on /app/availability refetches this page
 * (verified by the invalidation test in usePharmacistProfile.test.tsx).
 */
export function useDashboard() {
  return useQuery({
    queryKey: consultationKeys.dashboard,
    queryFn: () => dashboardApi.getMyDashboard(),
  });
}
