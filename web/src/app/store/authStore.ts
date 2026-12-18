import { create } from 'zustand';
import { queryClient } from '@/shared/api/queryClient';

/**
 * Auth state. The session is persisted as JSON in sessionStorage so a
 * refresh keeps the user logged in (same trade-off as the old project: an
 * XSS hole could read it — the backend issues 7-day JWTs with a rotating
 * refresh token, see API_CONTRACT.md; the client refreshes on 401 and
 * AuthLifecycle refreshes on expiry instead of forcing a re-login).
 *
 * Rehydration happens at module import (readStoredSession below), so the
 * initial state already reflects the stored session. Expiry is NOT checked
 * here — AuthLifecycle drops expired sessions on mount and by timer, and
 * ProtectedRoute refuses to render on an expired token.
 */
export interface AuthUser {
  id: string;
  role: string;
  tenantId: string | null;
  patientId: string | null;
}

export interface Session {
  user: AuthUser;
  accessToken: string;
  /** Rotating refresh token (repo backend 679a664); null on servers without refresh. */
  refreshToken: string | null;
  expiresAt: number | null;
}

const STORAGE_KEY = 'merp.v2.session';

function readStoredSession(): Session | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY);
    if (!raw) return null;
    const parsed = JSON.parse(raw) as Partial<Session>;
    if (
      typeof parsed.accessToken !== 'string'
      || typeof parsed.user?.id !== 'string'
      || typeof parsed.user?.role !== 'string'
    ) return null;
    return {
      user: {
        id: parsed.user.id,
        role: parsed.user.role,
        tenantId: parsed.user.tenantId ?? null,
        patientId: parsed.user.patientId ?? null,
      },
      accessToken: parsed.accessToken,
      // Old stored sessions (pre-refresh) have no refresh token — null
      // means "no refresh available", never a crash.
      refreshToken: typeof parsed.refreshToken === 'string' ? parsed.refreshToken : null,
      expiresAt: typeof parsed.expiresAt === 'number' ? parsed.expiresAt : null,
    };
  } catch {
    return null;
  }
}

interface AuthState {
  status: 'authenticated' | 'unauthenticated';
  user: AuthUser | null;
  accessToken: string | null;
  refreshToken: string | null;
  expiresAt: number | null;
  setSession: (session: Session) => void;
  clearSession: () => void;
}

const stored = readStoredSession();

/**
 * Query keys are not scoped by user (['consultation', 'list'], the
 * entitlements key, …), so cached server data must never outlive the user
 * it was fetched for. Both transitions below drop the whole React Query
 * cache: a new user logging in on the same tab, and any session end —
 * including the 401 path in apiFetch, which previously cleared only the
 * session and let the next user see the old entitlements and case lists
 * for up to the 30 s staleTime.
 */
export const useAuthStore = create<AuthState>()((set, get) => ({
  status: stored ? 'authenticated' : 'unauthenticated',
  user: stored?.user ?? null,
  accessToken: stored?.accessToken ?? null,
  refreshToken: stored?.refreshToken ?? null,
  expiresAt: stored?.expiresAt ?? null,
  setSession: (session) => {
    if (get().user?.id !== session.user.id) queryClient.clear();
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    set({
      status: 'authenticated',
      user: session.user,
      accessToken: session.accessToken,
      refreshToken: session.refreshToken,
      expiresAt: session.expiresAt,
    });
  },
  clearSession: () => {
    queryClient.clear();
    sessionStorage.removeItem(STORAGE_KEY);
    set({ status: 'unauthenticated', user: null, accessToken: null, refreshToken: null, expiresAt: null });
  },
}));
