import type { ReactNode } from 'react';
import { useAccess } from '../hooks/useAccess';
import type { ModuleKey } from '../types';

interface ModuleGateProps {
  module: ModuleKey;
  fallback?: ReactNode;
  children: ReactNode;
}

/**
 * Renders children only if the user may open the module. UX only.
 * (Staff-only console: no patient rule — see policy.ts.)
 */
export function ModuleGate({ module, fallback = null, children }: ModuleGateProps) {
  const { hasModule } = useAccess();
  return <>{hasModule(module) ? children : fallback}</>;
}
