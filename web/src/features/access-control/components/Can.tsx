import type { ReactNode } from 'react';
import { useAccess } from '../hooks/useAccess';
import type { Permission } from '../permissions';

interface CanProps {
  permission?: Permission;
  /** Show if the user holds at least one of these. */
  anyOf?: readonly Permission[];
  fallback?: ReactNode;
  children: ReactNode;
}

/**
 * Renders children only if the user holds the permission(s). UX only —
 * never a security boundary. Note the backend only ever grants permissions
 * to a verified pharmacist (API_CONTRACT.md §2.5), so `Can` is only
 * meaningful for pharmacist-only actions; Doctor/Admin screens
 * must not be gated on a permission they can never hold.
 */
export function Can({ permission, anyOf, fallback = null, children }: CanProps) {
  const { check } = useAccess();
  return <>{check({ permission, anyPermission: anyOf }).allowed ? children : fallback}</>;
}
