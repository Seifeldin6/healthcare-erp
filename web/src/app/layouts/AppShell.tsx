import { useEffect, useState } from 'react';
import { Box, Drawer } from '@mui/material';
import { matchPath, Outlet, useLocation } from 'react-router-dom';
import { pathFor, routeRegistry } from '@/app/router/routeRegistry';
import { PageIconContext } from '@/shared/components/pageIconContext';
import { Sidebar } from './Sidebar';
import { Navbar } from './Navbar';
import { tokens } from '@/shared/theme/theme';
import { useNotificationLiveUpdates } from '@/features/notifications/hooks/useNotificationLiveUpdates';
import { BranchSelectionDialog } from '@/features/session/components/BranchSelectionDialog';
import { LegalAcceptanceDialog } from '@/features/session/components/LegalAcceptanceDialog';
import { ModuleStatusBanner } from '@/features/session/components/ModuleStatusBanner';

/**
 * React Router does NOT reset the window scroll on navigation (there is
 * no <ScrollRestoration /> anywhere in the app): opening a page from a
 * scrolled page — e.g. Messages (tall chat list) -> Availability — left
 * the new page scrolled down, so its PageHeader and the top half of the
 * first cards sat hidden under the sticky top bar. That is exactly
 * the Availability screenshot: no page title at all, the green status
 * hero cut in half. Every /app navigation now starts at the top.
 * The scrollY guard keeps jsdom tests quiet (scrollY is always 0 there,
 * so no scrollTo call is ever made in tests).
 */
function ScrollToTop() {
  const { pathname } = useLocation();
  useEffect(() => {
    if (window.scrollY > 0) window.scrollTo(0, 0);
  }, [pathname]);
  return null;
}

/** The sidebar docks above this width; at 1100px and below it becomes a drawer. */
const DESKTOP_UP = `@media (min-width:${tokens.dockBreakpoint + 1}px)`;

/**
 * The single console shell (ported from the old project, one console
 * instead of three). The desktop sidebar is an in-flow flex child, so it
 * sits at the inline-start edge automatically: left in English, right in
 * Arabic (driven by <html dir>), with no fixed positioning to flip by hand.
 *
 * Look ("precision instrument"): the page is one white work surface
 * (background.default), the sidebar and top bar are chrome separated from
 * it by hairlines. The content padding comes from the layout tokens
 * (pagePadX / pagePadTop / pagePadBottom) with no max width, so a
 * PageHeader faceplate can bleed full-width with the negative tokens.
 */
export function AppShell() {
  const [mobileOpen, setMobileOpen] = useState(false);
  const w = tokens.sidebarWidth;
  const { pathname } = useLocation();
  const pageIcon = routeRegistry.find((r) => matchPath({ path: pathFor(r), end: true }, pathname))?.icon ?? null;
  // Live notifications for the session: the hub connection starts here
  // and stops when the shell unmounts (logout). The bell badge and the
  // list page refetch from REST on each live event.
  useNotificationLiveUpdates();

  return (
    <Box sx={{ display: 'flex', minHeight: '100vh', bgcolor: 'background.default' }}>
      <ScrollToTop />
      <BranchSelectionDialog />
      <LegalAcceptanceDialog />
      <Drawer
        variant="temporary"
        open={mobileOpen}
        onClose={() => setMobileOpen(false)}
        ModalProps={{ keepMounted: true }}
        sx={{
          display: 'block',
          [DESKTOP_UP]: { display: 'none' },
          '& .MuiDrawer-paper': { width: `min(${w}px, 86vw)`, bgcolor: 'surface.chrome' },
        }}
      >
        <Sidebar onNavigate={() => setMobileOpen(false)} />
      </Drawer>
      <Box
        component="aside"
        sx={{
          display: 'none',
          [DESKTOP_UP]: { display: 'block' },
          width: w,
          flexShrink: 0,
          position: 'sticky',
          top: 0,
          height: '100vh',
          bgcolor: 'surface.chrome',
          borderInlineEnd: (th) => `1px solid ${th.palette.divider}`,
        }}
      >
        <Sidebar />
      </Box>

      <Box sx={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
        <Navbar onMenuClick={() => setMobileOpen(true)} />
        <Box
          component="main"
          sx={{
            flex: 1,
            width: '100%',
            minWidth: 0,
            px: tokens.pagePadX,
            pt: tokens.pagePadTop,
            pb: tokens.pagePadBottom,
            bgcolor: 'background.default',
          }}
        >
          <ModuleStatusBanner />
          <PageIconContext.Provider value={pageIcon}>
            <Outlet />
          </PageIconContext.Provider>
        </Box>
      </Box>
    </Box>
  );
}
