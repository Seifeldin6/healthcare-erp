import { createElement, Suspense } from 'react';
import { createBrowserRouter, Link as RouterLink, Outlet, redirect, type RouteObject } from 'react-router-dom';
import { Box, Button, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { AuthLifecycle } from '@/features/auth/components/AuthLifecycle';
import { ProtectedRoute } from '@/features/auth/components/ProtectedRoute';
import { RouteGuard } from '@/features/access-control/components/RouteGuard';
import { SubscriptionGate } from '@/features/access-control/components/SubscriptionGate';
import { AppShell } from '@/app/layouts/AppShell';
import { routeRegistry, type AppRouteDef } from './routeRegistry';
import { LoadingState } from '@/shared/components/LoadingState';
import { useAuthStore } from '@/app/store/authStore';
import { HomePage } from '@/app/pages/HomePage';
import { LoginPage } from '@/app/pages/LoginPage';
import { SoonPage } from '@/app/pages/SoonPage';
import ModuleNotEnabledPage from '@/app/pages/ModuleNotEnabledPage';
import UnauthorizedPage from '@/app/pages/UnauthorizedPage';

function NotFound() {
  const { t } = useTranslation();
  return (
    <Box sx={{ minHeight: '60vh', display: 'grid', placeItems: 'center', alignContent: 'center', gap: 2, textAlign: 'center', px: 2 }}>
      <Typography variant="h4">404</Typography>
      <Typography color="text.secondary">{t('errors.generic')}</Typography>
      <Button component={RouterLink} to="/" variant="outlined">{t('nav.home')}</Button>
    </Box>
  );
}

/**
 * Root layout: AuthLifecycle must live inside the router (it navigates to
 * /login when the session expires). It renders nothing itself.
 */
function RootLayout() {
  return (
    <>
      <AuthLifecycle />
      <Outlet />
    </>
  );
}

/**
 * The /app children are built from the registry — the single source of
 * truth for routing AND the sidebar. Every child is wrapped in a
 * RouteGuard for its own access requirement (module / role / permission),
 * so a denied user gets the in-shell access-denied message instead of the
 * page. Entries without a component yet render the Soon placeholder.
 *
 * v2 uses a STATIC route table (createBrowserRouter) with a guard per
 * route. The old project built the table dynamically from entitlements
 * and did not register denied routes at all; the static table is simpler
 * with React Router 7 data APIs, and RouteGuard covers the same cases
 * (including entitlements changing while a page is mounted).
 */
function appChild(def: AppRouteDef): RouteObject {
  const page = def.component
    ? createElement(def.component)
    : <SoonPage def={def} />;
  const element = (
    <RouteGuard access={def.access}>
      <Suspense fallback={<LoadingState minHeight="40vh" />}>{page}</Suspense>
    </RouteGuard>
  );
  return def.path === '' ? { index: true, element } : { path: def.path, element };
}

export const routes: RouteObject[] = [
  {
    element: <RootLayout />,
    children: [
      { path: '/', element: <HomePage /> },
      {
        path: '/login',
        element: <LoginPage />,
        // A logged-in user who lands on /login is bounced to the console.
        // This lives in the loader (not in LoginPage) on purpose: after a
        // successful submit, useLogin navigates to `from` and then stores
        // the session — a redirect inside LoginPage would race that
        // navigation and send the user to '/app' instead of `from`
        // (verified by a failing test before this change in Step 2).
        // Loaders only run on navigation to /login, so they can never fire
        // mid-submit.
        loader: () => {
          const state = useAuthStore.getState();
          if (state.status === 'authenticated') {
            // Staff-only console: everyone bounces to /app after login.
            throw redirect('/app');
          }
          return null;
        },
      },
      // NOTE (SuperAdmin-only provisioning, decision 2026-12-08): pharmacist
      // self-registration is RETIRED — there is no self-registration endpoint
      // in the repo backend (679a664), and consultants are provisioned by
      // SuperAdmin via `POST /api/admin/consultants` (see
      // `features/admin/pages/AddConsultantPage.tsx`, route
      // /app/admin/add-consultant). RegisterPage.tsx, registrationService.ts
      // and usePharmacistSignUp.ts were DELETED; /register is NOT a route —
      // it renders the 404 below.
      { path: '/module-not-enabled', element: <ModuleNotEnabledPage /> },
      { path: '/unauthorized', element: <UnauthorizedPage /> },
      {
        path: '/app',
        element: (
          <ProtectedRoute>
            <SubscriptionGate>
              <AppShell />
            </SubscriptionGate>
          </ProtectedRoute>
        ),
        children: [
          ...routeRegistry.map(appChild),
          // Unknown path inside the console: the same 404, rendered inside
          // the shell (with the sidebar still visible).
          { path: '*', element: <NotFound /> },
        ],
      },
      { path: '*', element: <NotFound /> },
    ],
  },
];

export const router = createBrowserRouter(routes);
