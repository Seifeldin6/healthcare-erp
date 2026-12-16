import { env } from '@/shared/config/env';

export interface BackendHealth {
  reachable: boolean;
  error?: string;
}

const joinUrl = (baseUrl: string, path: string) =>
  `${baseUrl.replace(/\/+$/, '')}/${path.replace(/^\/+/, '')}`;

/**
 * Probe target: GET /api/core/me (`ProfileEndpoints.cs`, any authenticated
 * user). Without credentials the backend answers 401 straight from the
 * authentication middleware (no database work) with its JSON error envelope,
 * which is enough to prove the API is up.
 *
 * Why not `/health`: `app.MapHealthChecks("/health")` is mapped at the server
 * ROOT, not under `/api`. In development the Vite proxy forwards only `/api`
 * and `/hubs`, so `/health` would be answered by the dev server itself (the
 * SPA fallback), and in production `apiBaseUrl` points at `.../api`. Probing
 * a real route under the configured API base works in both setups.
 *
 * Only a JSON response counts as "reachable": the backend writes its error
 * envelope (`application/json`) for every status, while a dev-proxy failure
 * (backend down) comes back as a non-JSON 5xx, and a host without the API
 * answers HTML. A network failure (connection refused, DNS, timeout) also
 * means unreachable. Used by the home page so the app states the truth
 * instead of mocking data.
 */
export async function checkBackend(timeoutMs = 5000): Promise<BackendHealth> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    const res = await fetch(joinUrl(env.apiBaseUrl, '/core/me'), {
      method: 'GET',
      credentials: 'omit',
      headers: { Accept: 'application/json' },
      signal: controller.signal,
    });
    const contentType = res.headers.get('content-type') ?? '';
    if (contentType.toLowerCase().includes('application/json')) return { reachable: true };
    return { reachable: false, error: `HTTP ${res.status}${res.statusText ? ` ${res.statusText}` : ''}` };
  } catch (e) {
    return { reachable: false, error: e instanceof Error ? e.message : 'Network request failed.' };
  } finally {
    clearTimeout(timer);
  }
}
