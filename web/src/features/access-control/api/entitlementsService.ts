import { apiFetch } from '@/shared/api/client';
import { normalizeEntitlements } from './normalizeEntitlements';
import type { Entitlements } from '../types';

/**
 * Real entitlements service — talks to the backend only, no mocks.
 *
 * Contract (API_CONTRACT.md §3.4, §2.5): GET /api/core/access/me/entitlements
 * (apiFetch's base is /api, so the path here is '/core/access/me/entitlements'),
 * any authenticated user. 200 → EntitlementsResponse; 401/403 with no body;
 * 500 if the tenant's EnabledModulesJson is corrupt (BACKEND_FIXES.md #7).
 *
 * Error handling is dual-shape like the rest of v2 (see errors.ts /
 * BACKEND_FIXES.md #13): apiFetch preserves an error `code` when the backend
 * sends one and falls back to the HTTP status otherwise. This service does
 * NOT fabricate fallback entitlements on error — a failed fetch must surface
 * as an error state (EntitlementsProvider), never as a silent lockout or a
 * fake "everything is allowed".
 */
export const entitlementsService = {
  async get(): Promise<Entitlements> {
    const response = await apiFetch<unknown>('/core/access/me/entitlements');
    return normalizeEntitlements(response);
  },
};
