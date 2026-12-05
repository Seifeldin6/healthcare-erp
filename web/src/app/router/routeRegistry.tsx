import type { ComponentType, ReactNode } from 'react';
import AssignmentOutlined from '@mui/icons-material/AssignmentOutlined';
import DashboardOutlined from '@mui/icons-material/DashboardOutlined';
import EventAvailableOutlined from '@mui/icons-material/EventAvailableOutlined';
import ForumOutlined from '@mui/icons-material/ForumOutlined';
import HistoryOutlined from '@mui/icons-material/HistoryOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import type { AccessRequirement } from '@/features/access-control/policy';
import { PERMISSIONS } from '@/features/access-control/permissions';
import { STAFF_ROLES } from '@/features/access-control/policy';
import { AvailabilityPage } from '@/features/consultation/pages/AvailabilityPage';
import { ConsultationsPage } from '@/features/consultation/pages/ConsultationsPage';
import { ConsultationDetailPage } from '@/features/consultation/pages/ConsultationDetailPage';
import { DashboardPage } from '@/features/consultation/pages/DashboardPage';
import { EarningsPage } from '@/features/consultation/pages/EarningsPage';
import { HistoryPage } from '@/features/consultation/pages/HistoryPage';
import { MessagesPage } from '@/features/consultation/pages/MessagesPage';

/**
 * Typed route metadata — the single source of truth for BOTH routing and
 * the sidebar. An entry with a `component` renders that page (guarded by
 * `access`); an entry without one renders the Soon placeholder page, which
 * says which step builds it. Unlike the old project, Soon entries are
 * still clickable nav items (with a "Soon" chip) — the placeholder page is
 * the point of the step, and a disabled button would hide it.
 *
 * Access notes (API_CONTRACT.md §2.5):
 * - The dashboard is pharmacist-only: module + role Pharmacist +
 *   `consultation.dashboard.view`. Only a VERIFIED pharmacist holds that
 *   permission (the backend issues it to no other role), so a pending
 *   pharmacist gets the in-shell access-denied message at /app — and
 *   the sidebar hides the entry from them. Everyone lands on /app after
 *   login (useLogin + the /login loader); staff without a console home
 *   yet (Doctor/Admin) see the denial there until Step 9.
 * - The consultations pages require the 'consultation' module AND a
 *   staff role (STAFF_ROLES in policy.ts). The patient lives in the
 *   Flutter mobile app, not in this console: a Patient can never log
 *   in (authService rejects them), and a patient token that somehow
 *   reached these routes gets /unauthorized from the role check.
 * - Availability is pharmacist-only (`roles: ['Pharmacist']`): the
 *   backend endpoint is PharmacistOnly, and a patient must never see the
 *   entry. There is deliberately NO permission on this entry: the backend
 *   issues no availability-manage permission at all (permissions.ts), so
 *   the page is gated on module + role and the backend enforces the rest
 *   (PharmacistOnly, Approved required to go available — Step 4).
 *
 * Deliberate omission vs the old project: there is NO admin console and NO
 * hospital console in this registry. The backend has no tenants/plans/
 * subscriptions/complaints endpoints at all (contract §7), so admin
 * screens would have nothing to call — Step 9, after the backend grows
 * them. The old admin routes also carried `permission` with no `module`,
 * so they were never package-gated; v2 will not repeat that: every future
 * admin entry gets a module AND a permission.
 */
export interface AppRouteDef {
  id: string;
  /** Relative to /app; '' is the index route. */
  path: string;
  /** i18n key under `nav.*`. */
  labelKey: string;
  icon: ReactNode;
  access: AccessRequirement;
  component?: ComponentType;
  /** Which rebuild step builds this page (shown on the Soon placeholder). */
  comingInStep?: number;
  /** Routable but not a menu entry. */
  hideInNav?: boolean;
}

export const routeRegistry: readonly AppRouteDef[] = [
  {
    id: 'dashboard',
    path: '',
    labelKey: 'dashboard',
    icon: <DashboardOutlined />,
    access: {
      module: 'consultation',
      roles: ['Pharmacist'],
      permission: PERMISSIONS.consultationDashboardView,
    },
    component: DashboardPage,
  },
  {
    id: 'consultations',
    path: 'consultations',
    labelKey: 'cases',
    icon: <AssignmentOutlined />,
    access: { module: 'consultation', roles: STAFF_ROLES },
    component: ConsultationsPage,
  },
  {
    id: 'consultation-detail',
    path: 'consultations/:id',
    labelKey: 'cases',
    icon: <AssignmentOutlined />,
    access: { module: 'consultation', roles: STAFF_ROLES },
    component: ConsultationDetailPage,
    hideInNav: true,
  },
  {
    id: 'messages',
    path: 'messages',
    labelKey: 'messages',
    icon: <ForumOutlined />,
    access: { module: 'consultation', roles: STAFF_ROLES },
    component: MessagesPage,
  },
  {
    id: 'availability',
    path: 'availability',
    labelKey: 'availability',
    icon: <EventAvailableOutlined />,
    access: { module: 'consultation', roles: ['Pharmacist'] },
    component: AvailabilityPage,
  },
  {
    id: 'earnings',
    path: 'earnings',
    labelKey: 'earnings',
    icon: <PaymentsOutlined />,
    access: { module: 'consultation', roles: STAFF_ROLES },
    component: EarningsPage,
  },
  {
    id: 'history',
    path: 'history',
    labelKey: 'history',
    icon: <HistoryOutlined />,
    access: { module: 'consultation', roles: STAFF_ROLES },
    component: HistoryPage,
  },
];

/** Absolute path of a registry entry under /app. */
export const pathFor = (r: AppRouteDef): string => `/app${r.path ? `/${r.path}` : ''}`;
