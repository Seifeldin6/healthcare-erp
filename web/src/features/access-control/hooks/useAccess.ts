import { createContext, useContext } from 'react';
import type { AccessDecision, AccessRequirement } from '../policy';
import type { Permission } from '../permissions';
import type { Entitlements, ModuleKey } from '../types';

export type EntitlementsStatus = 'idle' | 'loading' | 'error' | 'ready';

export interface AccessContextValue {
  status: EntitlementsStatus;
  entitlements: Entitlements | undefined;
  /** Role from the session (the JWT claim), or null when logged out. */
  role: string | null;
  /** Re-fetch entitlements now (e.g. after a subscription change). */
  refresh: () => Promise<void>;
  check: (req: AccessRequirement) => AccessDecision;
  hasModule: (m: ModuleKey) => boolean;
  can: (p: Permission) => boolean;
}

export const AccessContext = createContext<AccessContextValue | null>(null);

/** Single React Query key for the entitlements query (shared with the provider). */
export const entitlementsKey = ['entitlements'] as const;

export function useAccess(): AccessContextValue {
  const ctx = useContext(AccessContext);
  if (!ctx) throw new Error('useAccess must be used inside <EntitlementsProvider>');
  return ctx;
}
