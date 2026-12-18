import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { entitlementsKey } from '@/features/access-control/hooks/useAccess';
import { authService } from '@/features/auth/api/authService';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import { sessionApi, sessionKeys } from '../api/sessionApi';

/** Roles that work inside a branch session (`BranchSessionService.IsTenantStaff`). */
export const BRANCH_STAFF_ROLES: readonly string[] = ['TenantAdmin', 'Reception', 'Doctor', 'Nurse'];

export function useBranches(enabled = true) {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const role = useAuthStore((s) => s.user?.role ?? null);
  return useQuery({
    queryKey: sessionKeys.branches(tenantId),
    queryFn: () => sessionApi.listBranches(tenantId as string),
    enabled: enabled && Boolean(tenantId) && BRANCH_STAFF_ROLES.includes(role ?? ''),
    staleTime: 5 * 60_000,
  });
}

export function branchErrorKey(e: unknown): string | null {
  if (!(e instanceof ApiError)) return null;
  if (e.code === 'BRANCH_NOT_FOUND') return 'session.branch.errors.notFound';
  if (e.code === 'BRANCH_SWITCH_NOT_ALLOWED') return 'session.branch.errors.deviceLocked';
  if (e.status === 403) return 'session.branch.errors.forbidden';
  return null;
}

/**
 * POST /core/auth/select-branch. The response carries a NEW access token
 * (the old one is revoked at once), so it is stored before anything else
 * runs; then every cached query is dropped, because branch-scoped data
 * (bookings, queue, cash drawer) belongs to the previous branch.
 */
export function useSelectBranch() {
  const qc = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (branchId: string) => authService.selectBranch(branchId),
    onSuccess: (result) => {
      const state = useAuthStore.getState();
      if (state.user && state.accessToken) {
        state.setSession({
          user: state.user,
          accessToken: result.accessToken,
          refreshToken: state.refreshToken,
          expiresAt: result.expiresAt,
        });
      }
      qc.removeQueries({ predicate: (q) => q.queryKey[0] !== entitlementsKey[0] });
      void qc.invalidateQueries({ queryKey: entitlementsKey });
      notify(t('session.branch.switched', { name: result.branchName }));
    },
    onError: (e) => {
      const key = branchErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
