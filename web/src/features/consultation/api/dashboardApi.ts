import { apiFetch } from '@/shared/api/client';

/**
 * PharmacistDashboardStats (live swagger `PharmacistDashboardStats`,
 * contract §3.7). Three fields are ALWAYS null in the backend — they are
 * literal placeholders in the handler (`AwaitingPatient: null,
 * Rating: null, PendingEarnings: null`) with no computation behind them.
 * The UI must render them as "not available yet" (a dash + a note),
 * NEVER as 0 and NEVER hidden. If the backend ever returns a real value,
 * the dashboard shows it — the types already allow it.
 */
export interface PharmacistDashboardStats {
  waiting: number;
  inProgress: number;
  awaitingPatient: number | null;
  completedToday: number;
  rating: number | null;
  unreadMessages: number;
  pendingEarnings: number | null;
}

/** PharmacistDashboardCase (live swagger) — last 5 by RequestedAtUtc desc. */
export interface PharmacistDashboardCase {
  id: string;
  patientId: string;
  /** Plain string in the DTO (swagger); null when the backend sends none. */
  status: string | null;
  requestedAtUtc: string;
  chiefComplaintAndSymptoms: string | null;
}

/** PharmacistDashboardResponse (live swagger, contract §3.7). */
export interface PharmacistDashboardResponse {
  stats: PharmacistDashboardStats;
  /** Nullable in swagger — treat null as an empty list. */
  recentCases: PharmacistDashboardCase[] | null;
  isAvailableForRequests: boolean;
}

export const dashboardApi = {
  /**
   * GET /telepharmacy/pharmacists/me/dashboard — PharmacistOnly +
   * `consultation.dashboard.view`. 403 when there is no permission OR no
   * profile (contract §3.7) — both are `Forbid` with no body, so the UI
   * cannot tell them apart and shows one honest note covering both.
   * There is no 404 for this endpoint in the live swagger.
   */
  getMyDashboard(): Promise<PharmacistDashboardResponse> {
    return apiFetch<PharmacistDashboardResponse>('/telepharmacy/pharmacists/me/dashboard');
  },
};
