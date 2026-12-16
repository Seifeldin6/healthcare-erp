import type { Entitlements, ModuleKey } from './types';
import type { Permission } from './permissions';

/** What a route, menu item or action needs. Modules and permissions stay separate concepts. */
export interface AccessRequirement {
  module?: ModuleKey;
  permission?: Permission;
  /** Allowed if the user holds at least one of these. */
  anyPermission?: readonly Permission[];
  /** Allowed only if the user's role is one of these (null/unknown role denies). */
  roles?: readonly string[];
}

export type AccessDecision = { allowed: true } | { allowed: false; reason: 'module' | 'permission' };

/**
 * The staff roles that may open shared staff routes. Doctor and
 * TenantAdmin are here, but SuperAdmin is deliberately NOT: the
 * SuperAdmin has its own admin console (add consultant + admin
 * history) and must never see the consultant entries (cases, messages,
 * earnings, consultant history). The backend issues no permission keys
 * to Doctor / TenantAdmin / SuperAdmin (only a verified pharmacist
 * holds the 4 keys), so staff screens are gated on module + role,
 * never on a permission they can never hold. A Patient (or Nurse, or
 * any other role) is deliberately NOT in this list.
 *
 * NOTE (2026-12-09): TenantAdmin is in this list ONLY for the shared
 * staff entries the backend actually serves him — the notifications
 * entry (`roles: [...STAFF_ROLES, ...SUPERADMIN_ROLES]`). The
 * consultation list pages use CONSULTANT_ROLES instead: the
 * backend GET /api/consultations list policy is
 * Patient/Consultant/Pharmacist/SuperAdmin/Doctor, so a TenantAdmin
 * gets 403 there and the sidebar must not show him those entries.
 * The Doctor is excluded from the consultation pages too (decision
 * 2026-12-09): the profile-less seeded doctor has no consultant
 * profile, so the list 404s CONSULTANT_NOT_FOUND for him and the
 * detail pages 403 — he has no consultation entries at all.
 */
export const STAFF_ROLES: readonly string[] = ['Pharmacist', 'Consultant', 'Doctor', 'TenantAdmin'];

/**
 * The two roles that do consultant work in this console. The backend kept
 * the old `Pharmacist` role (the seeded account still has it) and added
 * `Consultant` — SuperAdmin provisioning assigns `Consultant`
 * (`AdminConsultantEndpoints.cs` → `ProvisionUserAsync(..., "Consultant")`,
 * docs/API_Integration_Guide.md §2.2), and the chat hub stamps such a
 * user's messages `ChatSenderRole.Consultant`. Both roles are the same
 * person in the UI: the consultant running the case. Any gate that says
 * "the pharmacist" must accept both.
 */
export const CONSULTANT_ROLES: readonly string[] = ['Pharmacist', 'Consultant'];

/**
 * The three roles the backend's "ClinicalStaff" policy accepts
 * (Consultant, Pharmacist, Doctor) — used by the herbs management page
 * (`POST /api/consultations/herbs` is ClinicalStaff-only). Unlike
 * CONSULTANT_ROLES it includes Doctor, and unlike STAFF_ROLES it
 * excludes TenantAdmin (a TenantAdmin gets 403 from the herbs
 * endpoints — they have no clinical role).
 */
export const CLINICAL_STAFF_ROLES: readonly string[] = ['Pharmacist', 'Consultant', 'Doctor'];

/**
 * The platform-wide admin role. SuperAdmin provisioning (`POST
 * /api/admin/consultants`, `AdminConsultantEndpoints.cs`) is the only way
 * consultants are created — there is no self-registration. The admin
 * pages are gated on this role alone (no module, no permission): the
 * backend issues no permission keys to SuperAdmin, and the pages are
 * platform-wide, not a consultation-module feature.
 */
export const SUPERADMIN_ROLES: readonly string[] = ['SuperAdmin'];

/**
 * The organization admin role. The tenant staff page (`/app/tenant/staff`)
 * is gated on this role alone: the backend's `/api/tenant/staff`
 * endpoints require a tenant context, which only a TenantAdmin has —
 * SuperAdmin is platform-wide with `tenantId: null` and gets 403 there.
 */
export const TENANTADMIN_ROLES: readonly string[] = ['TenantAdmin'];

/**
 * Reception staff — the hospital front desk (`HospitalFrontDesk`
 * policy in the repo backend). Reception can walk-in, check-in,
 * no-show and create slots; reschedule/swap only when the hospital's
 * `allowReceptionRescheduleOrSwap` flag is on (spec §7.2).
 */
export const RECEPTION_ROLES: readonly string[] = ['Reception'];

/** Doctors — the `HospitalDoctor` policy (visit recording, own bookings). */
export const DOCTOR_ROLES: readonly string[] = ['Doctor'];

/**
 * Every role that may open a HospitalBookings staff page
 * (hospitals / slots / bookings / patient visits / reports /
 * analytics — each registry entry narrows this list further).
 * SuperAdmin + TenantAdmin + Reception + Doctor + Nurse: the
 * backend's `HospitalStaff` policy set (spec §2). Consultant /
 * Pharmacist are deliberately NOT here — they have no access to
 * HospitalBookings endpoints except the bare-`RequireAuthorization()`
 * GETs, and the in-handler rules exclude them from almost all of
 * those too.
 */
export const HOSPITAL_STAFF_ROLES: readonly string[] = [
  'SuperAdmin',
  'TenantAdmin',
  'Reception',
  'Doctor',
  'Nurse',
];

export function isConsultantRole(role: string | null | undefined): boolean {
  return role === 'Pharmacist' || role === 'Consultant';
}

/** Platform admin — owns the admin console (add consultant + admin history). */
export function isSuperAdminRole(role: string | null | undefined): boolean {
  return role === 'SuperAdmin';
}

/** Organization admin — owns the tenant console (staff, payments, settings). */
export function isTenantAdminRole(role: string | null | undefined): boolean {
  return role === 'TenantAdmin';
}

/** Doctor — owns the doctor console (own bookings/slots/history + analytics). */
export function isDoctorRole(role: string | null | undefined): boolean {
  return role === 'Doctor';
}

/** Reception — owns the reception console (bookings + patient record). */
export function isReceptionRole(role: string | null | undefined): boolean {
  return role === 'Reception';
}

/**
 * i18n key for the console title shown in Sidebar / Navbar / HomePage.
 * Five titles, one per console (decision 2026-12-09): the SuperAdmin
 * sees "Admin Unit", the TenantAdmin sees "Tenant Unit", the Doctor
 * sees "Doctor Unit", Reception sees "Reception Unit", and everyone
 * else (consultants) sees the combined-form console name.
 * Before the TenantAdmin fix the TenantAdmin fell through to the
 * consultant title, which is why his console read "وحدة الاستشاري/صيدلي";
 * the Doctor and Reception had the same fall-through until 2026-12-09.
 */
export type ConsoleTitleKey =
  | 'nav.adminConsole'
  | 'nav.tenantConsole'
  | 'nav.doctorConsole'
  | 'nav.receptionConsole'
  | 'nav.console';
export function getConsoleTitleKey(role: string | null | undefined): ConsoleTitleKey {
  if (isSuperAdminRole(role)) return 'nav.adminConsole';
  if (isTenantAdminRole(role)) return 'nav.tenantConsole';
  if (isDoctorRole(role)) return 'nav.doctorConsole';
  if (isReceptionRole(role)) return 'nav.receptionConsole';
  return 'nav.console';
}

/**
 * Single, pure place where access is decided (UX only — the backend enforces
 * real authorization and tenant isolation on every request).
 *
 * Check order: role first, then module, then permission. Role goes
 * first on purpose: a non-staff role (e.g. a Patient, who always has
 * empty entitlements) must report "no permission" — if the module
 * check ran first, a patient would see the misleading "module not in
 * your plan" message for a module they were never meant to buy. A
 * staff user with the right role but a missing module still reports
 * "module" (the tenant really did not buy it).
 *
 * STAFF-ONLY console: the patient lives in the Flutter mobile app, not
 * here. There is deliberately NO patient rule in this file any more (the
 * old rule — a Patient counting as having the 'consultation' module
 * despite empty entitlements — was removed when the patient was removed
 * from the console): a Patient can never log in (authService rejects
 * them with a staff-only message), and if one ever held a token the
 * module + role checks below deny them like any other non-staff role.
 * The backend still authorizes patients for Flutter (API_CONTRACT.md
 * §2.5) — that is a backend fact, not a console rule.
 *
 * Subscription is DELIBERATELY NOT checked here. `subscriptionStatus`
 * is enforced separately by SubscriptionGate, which replaces the whole
 * console with an expired/suspended notice. Reasons: (1) the notice
 * needs the plan name and a retry/logout action, which a boolean
 * decision cannot carry; (2) staff without a tenant (SuperAdmin /
 * TenantAdmin) have `subscriptionStatus: null` and must never be
 * blocked by a subscription check.
 */
export function evaluateAccess(
  entitlements: Entitlements | null | undefined,
  role: string | null | undefined,
  req: AccessRequirement,
): AccessDecision {
  if (!entitlements) return { allowed: false, reason: 'permission' };
  if (req.roles && (!role || !req.roles.includes(role))) {
    return { allowed: false, reason: 'permission' };
  }
  if (req.module) {
    const hasModule = entitlements.modules.includes(req.module);
    if (!hasModule) return { allowed: false, reason: 'module' };
  }
  if (req.permission && !entitlements.permissions.includes(req.permission)) {
    return { allowed: false, reason: 'permission' };
  }
  if (
    req.anyPermission &&
    !req.anyPermission.some((p) => entitlements.permissions.includes(p))
  ) {
    return { allowed: false, reason: 'permission' };
  }
  return { allowed: true };
}
