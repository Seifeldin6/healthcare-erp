import { useEffect, useState } from 'react';
import { Box, Drawer } from '@mui/material';
import { Outlet, useLocation } from 'react-router-dom';
import { Sidebar } from './Sidebar';
import { Navbar } from './Navbar';
import { tokens } from '@/shared/theme/theme';

/**
 * React Router does NOT reset the window scroll on navigation (there is
 * no <ScrollRestoration /> anywhere in the app): opening a page from a
 * scrolled page — e.g. Messages (tall chat list) -> Availability — left
 * the new page scrolled down, so its PageHeader and the top half of the
 * first cards sat hidden under the sticky 64px navbar. That is exactly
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

/**
 * The single console shell (ported from the old project, one console
 * instead of three). The desktop sidebar is an in-flow flex child, so it
 * sits at the inline-start edge automatically: left in English, right in
 * Arabic (driven by <html dir>), with no fixed positioning to flip by hand.
 */
export function AppShell() {
  const [mobileOpen, setMobileOpen] = useState(false);
  const w = tokens.sidebarWidth;

  return (
    // Old-project shell: the root takes the page background colour and the
    // content keeps the old padding scale (xs 2 / sm 3 / md 4).
    <Box sx={{ display: 'flex', minHeight: '100vh', bgcolor: 'background.default' }}>
      <ScrollToTop />
      <Drawer
        variant="temporary"
        open={mobileOpen}
        onClose={() => setMobileOpen(false)}
        ModalProps={{ keepMounted: true }}
        sx={{ display: { xs: 'block', md: 'none' }, '& .MuiDrawer-paper': { width: `min(${w}px, 86vw)`, border: 0 } }}
      >
        <Sidebar onNavigate={() => setMobileOpen(false)} />
      </Drawer>
      <Box
        component="aside"
        sx={{ display: { xs: 'none', md: 'block' }, width: w, flexShrink: 0, position: 'sticky', top: 0, height: '100vh' }}
      >
        <Sidebar />
      </Box>

      <Box sx={{ flex: 1, minWidth: 0, display: 'flex', flexDirection: 'column' }}>
        <Navbar onMenuClick={() => setMobileOpen(true)} />
        <Box component="main" sx={{ flex: 1, p: { xs: 2, sm: 3, md: 4 }, width: '100%', maxWidth: 1280, mx: 'auto', minWidth: 0 }}>
          <Outlet />
        </Box>
      </Box>
    </Box>
  );
}
