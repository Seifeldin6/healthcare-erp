import { useCallback, useMemo, type ReactNode } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Box, Button } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { entitlementsService } from '../api/entitlementsService';
import { evaluateAccess } from '../policy';
import {
  AccessContext,
  entitlementsKey,
  type AccessContextValue,
  type EntitlementsStatus,
} from '../hooks/useAccess';

function FullScreen({ children }: { children: ReactNode }) {
  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', bgcolor: 'background.default', px: 2 }}>
      {children}
    </Box>
  );
}

/**
 * Server state for GET /core/me (profile + module access), owned by TanStack Query
 * (never copied into Zustand). Refetches on window focus so a subscription
 * change shows up without a manual reload. UX only — the backend enforces
 * real access on every request.
 *
 * The query only runs while a session exists (`enabled` follows the auth
 * store). While it is loading, or if it errors, the whole app is replaced
 * by a loading/error screen — a console must never render before access is
 * known, and a failed fetch (e.g. the 500 from a corrupt EnabledModulesJson,
 * BACKEND_FIXES.md #7) must show a clear error with retry instead of a
 * white page or a silent lockout. The error screen also offers sign-out,
 * so a user is never stuck if retry keeps failing; signing out clears the
 * query cache (useLogout does the same) so no other user's entitlements
 * can leak across sessions.
 *
 * When logged out the provider renders its children untouched (idle state).
 */
export function EntitlementsProvider({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const status = useAuthStore((s) => s.status);
  const role = useAuthStore((s) => s.user?.role ?? null);
  const qc = useQueryClient();

  const query = useQuery({
    queryKey: entitlementsKey,
    queryFn: () => entitlementsService.get(),
    enabled: status === 'authenticated',
    staleTime: 60_000,
    refetchOnWindowFocus: true,
  });

  const refresh = useCallback(async () => {
    await qc.invalidateQueries({ queryKey: entitlementsKey });
  }, [qc]);

  const signOut = useCallback(() => {
    // Clear the client this provider actually runs under (useQueryClient),
    // not the imported singleton — in tests the provider mounts under a
    // fresh client per render.
    void qc.clear();
    useAuthStore.getState().clearSession();
  }, [qc]);

  const value = useMemo<AccessContextValue>(() => {
    const data = query.data;
    const accessStatus: EntitlementsStatus =
      status !== 'authenticated' ? 'idle' : data ? 'ready' : query.isError ? 'error' : 'loading';
    return {
      status: accessStatus,
      entitlements: data,
      role,
      refresh,
      check: (req) => evaluateAccess(data, role, req),
      hasModule: (m) => evaluateAccess(data, role, { module: m }).allowed,
      moduleAccess: (m) => data?.moduleAccess?.[m] ?? (data?.modules.includes(m) ? 'Enabled' : 'NotEnabled'),
      isReadOnly: (m) => data?.moduleAccess?.[m] === 'ReadOnly',
      can: (p) => evaluateAccess(data, role, { permission: p }).allowed,
      profile: data?.profile ?? null,
    };
  }, [query.data, query.isError, status, role, refresh]);

  if (status !== 'authenticated') {
    return <AccessContext.Provider value={value}>{children}</AccessContext.Provider>;
  }

  if (query.isPending) {
    return (
      <AccessContext.Provider value={value}>
        <FullScreen>
          <LoadingState label={t('access.loadingEntitlements')} minHeight="40vh" />
        </FullScreen>
      </AccessContext.Provider>
    );
  }

  if (query.isError) {
    return (
      <AccessContext.Provider value={value}>
        <FullScreen>
          <ErrorState
            title={t('access.entitlementsError')}
            description={t('errors.generic')}
            onRetry={() => void query.refetch()}
            minHeight="40vh"
            action={
              <Button color="inherit" onClick={signOut}>
                {t('nav.logout')}
              </Button>
            }
          />
        </FullScreen>
      </AccessContext.Provider>
    );
  }

  return <AccessContext.Provider value={value}>{children}</AccessContext.Provider>;
}
