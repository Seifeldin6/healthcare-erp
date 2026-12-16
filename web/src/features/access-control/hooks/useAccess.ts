import { createContext, useContext } from 'react';
import type { AccessDecision, AccessRequirement } from '../policy';
import type { Permission } from '../permissions';
import type { CurrentProfile, Entitlements, ModuleAccessLevel, ModuleKey } from '../types';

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
  /** The module's access level for the caller's tenant ('Enabled' when the caller has no tenant). */
  moduleAccess?: (m: ModuleKey) => ModuleAccessLevel;
  /** True when the module is ReadOnly: reads work, new activity is refused by the backend. */
  isReadOnly?: (m: ModuleKey) => boolean;
  can: (p: Permission) => boolean;
  /** The signed-in user's profile from GET /core/me (null while loading). */
  profile?: CurrentProfile | null;
}

export const AccessContext = createContext<AccessContextValue | null>(null);

/** Single React Query key for the entitlements query (shared with the provider). */
export const entitlementsKey = ['entitlements'] as const;

export function useAccess(): AccessContextValue {
  const ctx = useContext(AccessContext);
  if (!ctx) throw new Error('useAccess must be used inside <EntitlementsProvider>');
  return ctx;
}
