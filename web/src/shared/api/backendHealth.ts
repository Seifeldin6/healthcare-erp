import { env } from '@/shared/config/env';

export interface BackendHealth {
  reachable: boolean;
  error?: string;
}

const joinUrl = (baseUrl: string, path: string) =>
  `${baseUrl.replace(/\/+$/, '')}/${path.replace(/^\/+/, '')}`;

/**
 * Probes the backend without any credentials. ANY HTTP response — 200, 401,
 * 403 — proves the server is up (the entitlements endpoint requires auth, so
 * an unauthenticated call is expected to come back 401). Only a network
 * failure (connection refused, DNS, timeout) means "backend unreachable".
 * Used by the home page so the app states the truth instead of mocking data.
 */
export async function checkBackend(timeoutMs = 5000): Promise<BackendHealth> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  try {
    await fetch(joinUrl(env.apiBaseUrl, '/core/access/me/entitlements'), {
      method: 'GET',
      signal: controller.signal,
    });
    return { reachable: true };
  } catch (e) {
    return { reachable: false, error: e instanceof Error ? e.message : 'Network request failed.' };
  } finally {
    clearTimeout(timer);
  }
}
