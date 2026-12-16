import { AccessDenied } from '@/features/access-control/components/AccessDenied';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { CONSULTANT_ROLES, isConsultantRole } from '@/features/access-control/policy';
import { AdminDashboardPage } from '@/features/admin/pages/AdminDashboardPage';
import { DashboardPage } from '@/features/consultation/pages/DashboardPage';
import { DoctorDashboardPage } from '@/features/hospital-bookings/pages/DoctorDashboardPage';
import { ReceptionDashboardPage } from '@/features/hospital-bookings/pages/ReceptionDashboardPage';
import { TenantDashboardPage } from '@/features/hospital-bookings/pages/TenantDashboardPage';

/**
 * The /app index — one home per role (Adel decision 2026-12-09,
 * "اعمل داشبورد لكل دور"):
 * - TenantAdmin → TenantDashboardPage (his hospitals, today's
 *   bookings, pending refunds, staff).
 * - Doctor → DoctorDashboardPage (his cases, today's bookings,
 *   upcoming slots).
 * - Reception → ReceptionDashboardPage (today's totals, pending
 *   check-ins queue, walk-in action).
 * - SuperAdmin → AdminDashboardPage (the existing admin dashboard —
 *   this also fixes the index denial SuperAdmin used to hit at /app).
 * - Consultant/Pharmacist → DashboardPage, unchanged.
 *
 * The consultant permission gate moved here from the registry entry
 * (the entry is now role-only so the other roles are not blocked by
 * `consultation.dashboard.view`): a consultant without that
 * permission still gets the same in-shell denial, rendered by the
 * same AccessDenied component RouteGuard uses. A role with no home
 * here (e.g. a Patient token) is denied the same way — the registry
 * entry's role list keeps such roles out before this component
 * mounts, and this is the backstop.
 *
 * NOTE: the three HospitalBookings dashboard pages render their
 * `hospitalBookings.dashboards.*` keys as raw key strings until the
 * coordinator lands their locale values (sibling worker's report).
 */
export function ConsoleHomePage() {
  const { check, role } = useAccess();

  if (role === 'TenantAdmin') return <TenantDashboardPage />;
  if (role === 'Doctor') return <DoctorDashboardPage />;
  if (role === 'Reception') return <ReceptionDashboardPage />;
  if (role === 'SuperAdmin') return <AdminDashboardPage />;

  if (isConsultantRole(role)) {
    const decision = check({
      module: 'consultation',
      roles: CONSULTANT_ROLES,
    });
    if (!decision.allowed) return <AccessDenied reason={decision.reason} />;
    return <DashboardPage />;
  }

  return <AccessDenied reason="permission" />;
}
