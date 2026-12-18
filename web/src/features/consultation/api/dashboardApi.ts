import { apiFetch } from '@/shared/api/client';
import { consultantApi } from './consultantApi';
import { earningsApi } from './earningsApi';
import type { ConsultationResponse, PagedResult } from './consultationApi';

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
  /**
   * The consultant's own full name from GET /consultations/consultants/me
   * (fetched best-effort by the derivation below) — null when there is no
   * profile. The dashboard banner shows the name when present and no name
   * line at all when null; never an invented one.
   */
  fullName: string | null;
}

/**
 * Statuses counted as "waiting" (awaiting the consultant's accept) and
 * "in progress" (accepted and live). PendingApproval / Confirmed are the
 * new-backend statuses (679a664): a slot-booked consultation starts in
 * PendingApproval and becomes Confirmed after payment, so both belong in
 * the same buckets as their no-slot equivalents.
 */
const WAITING_STATUSES: readonly string[] = ['Pending', 'PendingApproval'];
const IN_PROGRESS_STATUSES: readonly string[] = ['Confirmed', 'ActiveChat', 'InVideoCall'];

/** One page is all the dashboard needs (pageSize is clamped 1–50 by the server). */
const DASHBOARD_PAGE_SIZE = 50;

/** "Today" on the UTC calendar — the server counted completedToday the same way. */
function isTodayUtc(iso: string | null | undefined): boolean {
  if (!iso) return false;
  const at = new Date(iso);
  if (Number.isNaN(at.getTime())) return false;
  const now = new Date();
  return (
    at.getUTCFullYear() === now.getUTCFullYear()
    && at.getUTCMonth() === now.getUTCMonth()
    && at.getUTCDate() === now.getUTCDate()
  );
}

export const dashboardApi = {
  /**
   * Derived dashboard — there is NO server dashboard endpoint on the pure
   * repo backend (679a664): `GET /telepharmacy/pharmacists/me/dashboard`
   * was a zip-line-only endpoint and is gone, so this function does NOT
   * call it. Instead it derives the same response shape from
   * `GET /api/consultations` (page 1, 50 rows) plus the consultant's own
   * profile for `isAvailableForRequests`:
   *
   * - waiting = Pending + PendingApproval; inProgress = Confirmed +
   *   ActiveChat + InVideoCall; completedToday = Completed with a
   *   completedAtUtc dated today (UTC).
   * - unreadMessages = sum of `unreadMessageCount` over the fetched page
   *   (new-backend field; 0 when the server omits it).
   * - recentCases = the 5 most recent consultations by requestedAtUtc
   *   desc. NOTE: only the fetched page is considered, so a consultant
   *   with more than 50 consultations could miss a newer case if the
   *   server ever sorts page 1 differently — the list is role-filtered
   *   to the consultant, so 50 covers the realistic case.
   * - awaitingPatient / rating stay null (never computed anywhere — the
   *   page renders them as unavailable). pendingEarnings is the real
   *   pending ledger balance from GET /consultants/me/earnings.
   * - isAvailableForRequests comes from the consultant profile; when
   *   there is no profile (404) it is false — without a profile the
   *   consultant cannot accept requests anyway.
   * - fullName is the profile's fullName (null when there is no profile)
   *   — the banner prefixes it with د/ / Dr. (see `formatDoctorName`
   *   in DashboardPage), never inventing a name.
   *
   * Exported names and return shapes are EXACTLY as before, so
   * DashboardPage keeps working unchanged.
   */
  async getMyDashboard(): Promise<PharmacistDashboardResponse> {
    const page = await apiFetch<PagedResult<ConsultationResponse>>('/consultations', {
      query: { pageNumber: 1, pageSize: DASHBOARD_PAGE_SIZE },
    });
    const items = page.items ?? [];

    // The profile read is best-effort: a missing/failed profile means
    // "not available for requests", never a failed dashboard.
    const profile = await consultantApi.getMyProfile().catch(() => null);

    // Earnings are real (server-computed). Best-effort too: if the call
    // fails the stat stays null and the page shows a dash, never a fake 0.
    const pendingEarnings = await earningsApi
      .getEarnings(1, 1)
      .then((earnings) => earnings.pendingAmount)
      .catch(() => null);

    const waiting = items.filter((c) => c.status !== null && WAITING_STATUSES.includes(c.status)).length;
    const inProgress = items.filter(
      (c) => c.status !== null && IN_PROGRESS_STATUSES.includes(c.status),
    ).length;
    const completedToday = items.filter(
      (c) => c.status === 'Completed' && isTodayUtc(c.completedAtUtc),
    ).length;
    const unreadMessages = items.reduce((sum, c) => sum + (c.unreadMessageCount ?? 0), 0);
    const recentCases: PharmacistDashboardCase[] = [...items]
      .sort((a, b) => Date.parse(b.requestedAtUtc) - Date.parse(a.requestedAtUtc))
      .slice(0, 5)
      .map((c) => ({
        id: c.id,
        patientId: c.patientId,
        status: c.status,
        requestedAtUtc: c.requestedAtUtc,
        chiefComplaintAndSymptoms: c.chiefComplaintAndSymptoms,
      }));

    return {
      stats: {
        waiting,
        inProgress,
        awaitingPatient: null,
        completedToday,
        rating: null,
        unreadMessages,
        pendingEarnings,
      },
      recentCases,
      isAvailableForRequests: profile?.isAvailableForRequests ?? false,
      fullName: profile?.fullName ?? null,
    };
  },
};
