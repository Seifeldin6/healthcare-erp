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
 * The staff roles that may open consultation routes. The backend issues
 * no permission keys to Doctor / TenantAdmin / SuperAdmin (only a
 * verified pharmacist holds the 4 keys), so staff screens are gated on
 * module + role, never on a permission they can never hold. A Patient
 * (or Nurse, or any other role) is deliberately NOT in this list.
 */
export const STAFF_ROLES: readonly string[] = ['Pharmacist', 'Doctor', 'TenantAdmin', 'SuperAdmin'];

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
