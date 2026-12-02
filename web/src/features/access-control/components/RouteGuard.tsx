import type { ReactNode } from 'react';
import { useAccess } from '../hooks/useAccess';
import { AccessDenied } from './AccessDenied';
import type { AccessRequirement } from '../policy';

interface RouteGuardProps {
  access: AccessRequirement;
  children: ReactNode;
}

/**
 * Defence in depth around a registered page. The route IS registered
 * (v2 uses a static createBrowserRouter table, unlike the old project's
 * dynamically-built console routes), so this guard is what actually keeps
 * a denied user out of the page — and it also covers the brief window
 * where entitlements change while a page is mounted. It renders the same
 * in-shell access-denied message instead of the page.
 */
export function RouteGuard({ access, children }: RouteGuardProps) {
  const { check } = useAccess();
  const decision = check(access);
  return decision.allowed ? <>{children}</> : <AccessDenied reason={decision.reason} />;
}
