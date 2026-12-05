import { create } from 'zustand';

/**
 * Auth state. The session is persisted as JSON in sessionStorage so a
 * refresh keeps the user logged in (same trade-off as the old project: an
 * XSS hole could read it — the backend issues 7-day JWTs with no refresh,
 * see API_CONTRACT.md; silent refresh needs a backend fix).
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
  expiresAt: number | null;
  setSession: (session: Session) => void;
  clearSession: () => void;
}

const stored = readStoredSession();

export const useAuthStore = create<AuthState>()((set) => ({
  status: stored ? 'authenticated' : 'unauthenticated',
  user: stored?.user ?? null,
  accessToken: stored?.accessToken ?? null,
  expiresAt: stored?.expiresAt ?? null,
  setSession: (session) => {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(session));
    set({
      status: 'authenticated',
      user: session.user,
      accessToken: session.accessToken,
      expiresAt: session.expiresAt,
    });
  },
  clearSession: () => {
    sessionStorage.removeItem(STORAGE_KEY);
    set({ status: 'unauthenticated', user: null, accessToken: null, expiresAt: null });
  },
}));
