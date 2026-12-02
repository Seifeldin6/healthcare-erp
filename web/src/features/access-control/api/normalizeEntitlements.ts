import { MODULE_KEYS, type Entitlements, type ModuleKey, type SubscriptionStatus } from '../types';

const STATUSES: readonly SubscriptionStatus[] = ['active', 'expired', 'suspended'];

const isModuleKey = (v: unknown): v is ModuleKey =>
  typeof v === 'string' && (MODULE_KEYS as readonly string[]).includes(v);

const asRecord = (v: unknown): Record<string, unknown> | null =>
  v !== null && typeof v === 'object' ? (v as Record<string, unknown>) : null;

/**
 * Adapter between the backend response and the app model.
 *
 * Wire format (API_CONTRACT.md §6.1): `modules` is a string array whose only
 * possible value is "consultation" — the backend already maps its internal
 * "TelePharmacy" to "consultation" and filters "Core" out. This adapter is
 * defensive anyway: it also accepts the raw "TelePharmacy" name (in case a
 * future backend version stops mapping it) and the old object form
 * `{ key | moduleKey | name, enabled }`, and drops everything else
 * (including "Core" and any module name the backend cannot produce).
 *
 * Unknown subscription statuses — including the old frontend-only
 * 'grace_period' — map to null (unknown), never to a made-up status.
 * Unknown permission strings are kept as-is (deduplicated): the backend
 * owns the catalogue, and a future key should work without a frontend
 * release to recognize it.
 */
export function normalizeEntitlements(raw: unknown): Entitlements {
  const r = asRecord(raw);
  if (!r) throw new Error('Invalid entitlements response');

  const modules = (Array.isArray(r.modules) ? r.modules : []).flatMap((m): ModuleKey[] => {
    if (typeof m === 'string') {
      if (m === 'TelePharmacy') return ['consultation'];
      if (isModuleKey(m)) return [m];
      return [];
    }
    const o = asRecord(m);
    if (!o || o.enabled === false) return [];
    const key = o.key ?? o.moduleKey ?? o.name;
    if (key === 'TelePharmacy') return ['consultation'];
    return isModuleKey(key) ? [key] : [];
  });

  const permissions = (Array.isArray(r.permissions) ? r.permissions : []).filter(
    (p): p is string => typeof p === 'string',
  );

  const tenant = asRecord(r.tenant);
  const plan = r.planName ?? r.plan;
  const planName =
    typeof plan === 'string'
      ? plan
      : typeof asRecord(plan)?.name === 'string'
        ? (asRecord(plan)?.name as string)
        : null;
  const status = r.subscriptionStatus ?? r.status;

  return {
    tenant:
      tenant && typeof tenant.id === 'string' && typeof tenant.name === 'string'
        ? { id: tenant.id, name: tenant.name }
        : null,
    planName,
    subscriptionStatus: STATUSES.includes(status as SubscriptionStatus)
      ? (status as SubscriptionStatus)
      : null,
    modules: [...new Set(modules)],
    permissions: [...new Set(permissions)],
  };
}
