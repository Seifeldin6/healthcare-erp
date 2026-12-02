import { env } from '@/shared/config/env';
import { useAuthStore } from '@/app/store/authStore';
import { ApiError, type ProblemDetails } from './errors';

interface RequestOptions extends Omit<RequestInit, 'body'> {
  body?: unknown;
  query?: Record<string, string | number | boolean | undefined>;
}

const joinUrl = (baseUrl: string, path: string) =>
  `${baseUrl.replace(/\/+$/, '')}/${path.replace(/^\/+/, '')}`;

/**
 * The single HTTP client. Always real — there is no mock fallback in v2.
 * Reads the access token straight from the auth store and clears the session
 * on 401, so an expired token can never leave the app half-logged-in.
 */
export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { body, query, headers, ...rest } = options;
  const qs = query
    ? `?${new URLSearchParams(
        Object.entries(query)
          .filter(([, v]) => v !== undefined)
          .map(([k, v]) => [k, String(v)]),
      ).toString()}`
    : '';
  const token = useAuthStore.getState().accessToken;

  let res: Response;
  try {
    res = await fetch(`${joinUrl(env.apiBaseUrl, path)}${qs}`, {
      ...rest,
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...headers,
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch (e) {
    // Network failure (backend down, DNS, CORS): status 0 so the query
    // client never retries it, and the UI can show "backend unreachable".
    throw new ApiError(0, e instanceof Error ? e.message : 'Network request failed.');
  }

  if (res.ok) return (res.status === 204 ? undefined : await res.json()) as T;

  let problem: ProblemDetails | undefined;
  const responseText = await res.text();
  try {
    problem = responseText ? (JSON.parse(responseText) as ProblemDetails) : undefined;
  } catch {
    if (responseText) problem = { message: responseText };
  }
  const error = new ApiError(res.status, problem?.title ?? problem?.message ?? res.statusText, problem);

  if (res.status === 401) useAuthStore.getState().clearSession();

  throw error;
}
