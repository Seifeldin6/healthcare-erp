import { apiFetch } from '@/shared/api/client';
import { normalizeEntitlements } from './normalizeEntitlements';
import type { Entitlements } from '../types';

/**
 * Access service — GET /api/core/me (any authenticated user,
 * `ProfileEndpoints.cs`). Returns the caller's profile (name, tenant,
 * branch session) plus the tenant's module access levels.
 *
 * There is no fallback: the previous `/core/access/me/entitlements`
 * endpoint does not exist in this backend, and a failed profile fetch
 * must surface as an error state (with retry and sign-out), never as a
 * silent lockout or a silently permissive result.
 */
export const entitlementsService = {
  async get(): Promise<Entitlements> {
    const response = await apiFetch<unknown>('/core/me');
    return normalizeEntitlements(response);
  },
};
