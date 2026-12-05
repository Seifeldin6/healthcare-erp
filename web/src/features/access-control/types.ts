/**
 * Application-level entitlements model, normalized from
 * GET /api/core/access/me/entitlements (API_CONTRACT.md §6.1, §2.5).
 *
 * Deliberate differences from the old project's types (which were written
 * against the roadmap PDF, not the backend):
 * - `ModuleKey` is ONLY 'consultation'. The contract proves the backend can
 *   only ever return that one value ("TelePharmacy" -> "consultation",
 *   "Core" is filtered out). There are no Patients/Clinical/Pharmacy/
 *   Inventory/Billing/Appointments/Marketplace modules in the backend, so
 *   inventing module keys for them would be a lie the UI could never satisfy.
 * - `SubscriptionStatus` has NO 'grace_period'. The contract (§2.5) proves
 *   the backend only ever returns "active" | "expired" | "suspended" — the
 *   old 'grace_period' value was frontend-only. normalizeEntitlements maps
 *   anything else (including 'grace_period') to null.
 * - `permissions` stay plain strings: the backend defines the catalogue
 *   (see permissions.ts — exactly 4 keys exist).
 */
export type ModuleKey = 'consultation';

export const MODULE_KEYS: readonly ModuleKey[] = ['consultation'];

export type SubscriptionStatus = 'active' | 'expired' | 'suspended';

export interface Entitlements {
  tenant: { id: string; name: string } | null;
  planName: string | null;
  subscriptionStatus: SubscriptionStatus | null;
  modules: ModuleKey[];
  permissions: string[];
}
