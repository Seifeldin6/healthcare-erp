import {
  BACKEND_MODULE_NAMES,
  MODULE_KEYS,
  type CurrentProfile,
  type Entitlements,
  type ModuleAccessLevel,
  type ModuleKey,
} from '../types';

const asRecord = (v: unknown): Record<string, unknown> | null =>
  v !== null && typeof v === 'object' ? (v as Record<string, unknown>) : null;

const str = (v: unknown): string | null => (typeof v === 'string' && v !== '' ? v : null);

const ACCESS_LEVELS: readonly ModuleAccessLevel[] = ['Enabled', 'ReadOnly', 'NotEnabled'];

/**
 * Adapter between GET /api/core/me (`CurrentUserProfileResponse`) and the
 * app's access model.
 *
 * `modules` is `[{ name, access }]` for the caller's tenant, where `name` is
 * a backend module name (`Consultations`, `HospitalBookings`, `Inpatient`)
 * and `access` is `Enabled | ReadOnly | NotEnabled`. A module the backend
 * does not list counts as NotEnabled for a tenant user. A caller without a
 * tenant (SuperAdmin, independent consultant) is never gated by the backend
 * module gate (`ModuleGate.UseModuleGate`), so every module is Enabled.
 * Unknown access strings are treated as NotEnabled (fail closed in the UI;
 * the backend stays authoritative either way).
 */
export function normalizeEntitlements(raw: unknown): Entitlements {
  const r = asRecord(raw);
  if (!r || typeof r.userId !== 'string' || typeof r.role !== 'string') {
    throw new Error('Invalid profile response');
  }

  const tenantId = str(r.tenantId);
  const tenantName = str(r.tenantName);

  const moduleAccess = Object.fromEntries(
    MODULE_KEYS.map((k) => [k, tenantId ? 'NotEnabled' : 'Enabled']),
  ) as Record<ModuleKey, ModuleAccessLevel>;

  if (tenantId && Array.isArray(r.modules)) {
    for (const entry of r.modules) {
      const m = asRecord(entry);
      if (!m) continue;
      const key = MODULE_KEYS.find((k) => BACKEND_MODULE_NAMES[k] === m.name);
      const access = ACCESS_LEVELS.find((a) => a === m.access) ?? 'NotEnabled';
      if (key) moduleAccess[key] = access;
    }
  }

  const profile: CurrentProfile = {
    userId: r.userId,
    fullName: str(r.fullName) ?? '',
    email: str(r.email),
    role: r.role,
    preferredLocale: str(r.preferredLocale),
    tenantId,
    tenantName,
    branchId: str(r.branchId),
    branchName: str(r.branchName),
    sessionId: str(r.sessionId),
    deviceId: str(r.deviceId),
    branchSelectionRequired: r.branchSelectionRequired === true,
    photoUrl: str(r.photoUrl),
  };

  return {
    tenant: tenantId ? { id: tenantId, name: tenantName ?? '' } : null,
    planName: null,
    subscriptionStatus: null,
    modules: MODULE_KEYS.filter((k) => moduleAccess[k] !== 'NotEnabled'),
    moduleAccess,
    permissions: [],
    profile,
  };
}
