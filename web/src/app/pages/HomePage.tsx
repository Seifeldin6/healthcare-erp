import type { ReactNode } from 'react';
import { Link as RouterLink } from 'react-router-dom';
import { Box, Button, Stack, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { checkBackend } from '@/shared/api/backendHealth';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useAuthStore } from '@/app/store/authStore';
import { getConsoleTitleKey } from '@/features/access-control/policy';
import { useUiStore } from '@/app/store/uiStore';
import { useLogout } from '@/features/auth/hooks/useLogout';
import { numericSx } from '@/shared/theme/theme';

/**
 * Home page. Its job is to tell the truth: the app name, whether the real
 * backend is reachable, and — once logged in — who is logged in. There is
 * no mock data anywhere in v2: if the backend is down, the page says so.
 */
export function HomePage() {
  const { t } = useTranslation();
  const { language, toggleLanguage } = useUiStore();
  const health = useQuery({ queryKey: ['backend', 'health'], queryFn: () => checkBackend() });
  const status = useAuthStore((s) => s.status);
  const user = useAuthStore((s) => s.user);
  const expiresAt = useAuthStore((s) => s.expiresAt);
  const logout = useLogout();
  // Role-dependent console title, same as Navbar/Sidebar:
  // SuperAdmin sees "Admin Unit", TenantAdmin sees "Tenant Unit",
  // consultants see the combined-form name.
  const consoleTitle = user ? t(getConsoleTitleKey(user.role)) : t('nav.console');

  const expiresText = expiresAt
    ? new Date(expiresAt).toLocaleString(language === 'ar' ? 'ar-EG' : 'en-GB')
    : '—';

  const reachable = health.data?.reachable === true;
  const down = health.isError || health.data?.reachable === false;

  return (
    <Box component="main" sx={{ maxWidth: 720, mx: 'auto', px: { xs: 2, md: 3.5 }, py: 4 }}>
      <Stack direction="row" spacing={2} sx={{ alignItems: 'center', justifyContent: 'space-between', pb: 2, borderBottom: 1, borderColor: 'divider' }}>
        <Typography component="h1" sx={{ fontSize: 22, fontWeight: 600, lineHeight: 1.3 }}>
          {t('common.appName')}
        </Typography>
        <Button variant="outlined" onClick={toggleLanguage} lang={language === 'ar' ? 'en' : 'ar'}>
          {language === 'ar' ? 'English' : 'العربية'}
        </Button>
      </Stack>

      <HomeSection title={t('uiBilling.app.connection')}>
        <Stack direction="row" spacing={1.5} useFlexGap sx={{ alignItems: 'center', flexWrap: 'wrap' }} aria-live="polite">
          {health.isPending ? (
            <StatusBadge tone="neutral" indicator="ring" label={t('backend.checking')} />
          ) : reachable ? (
            <StatusBadge tone="success" indicator="dot" label={t('backend.reachable')} />
          ) : (
            <StatusBadge tone="error" indicator="square" label={t('backend.unreachable')} />
          )}
          {down && (
            <Button size="small" variant="outlined" disabled={health.isFetching} onClick={() => void health.refetch()}>
              {t('common.retry')}
            </Button>
          )}
        </Stack>
        {down && (
          <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mt: 1 }}>{t('uiBilling.app.unreachableHint')}</Typography>
        )}
      </HomeSection>

      {status === 'authenticated' && user ? (
        <HomeSection title={t('home.session.title')}>
          <Stack spacing={0.75}>
            <Typography sx={{ fontSize: 14 }}>{t('home.session.role', { role: user.role })}</Typography>
            <Typography sx={{ fontSize: 14, ...numericSx }}>{t('home.session.userId', { id: user.id })}</Typography>
            <Typography sx={{ fontSize: 13.5, color: 'text.secondary', ...numericSx }}>{t('home.session.expiresAt', { date: expiresText })}</Typography>
          </Stack>
          <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap', mt: 2 }}>
            <Button component={RouterLink} to="/app" variant="contained">
              {consoleTitle}
            </Button>
            <Button variant="outlined" onClick={logout}>
              {t('nav.logout')}
            </Button>
          </Box>
        </HomeSection>
      ) : (
        <HomeSection title={t('uiBilling.app.signInTitle')}>
          <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mb: 1.5 }}>{t('uiBilling.app.signInHint')}</Typography>
          <Button component={RouterLink} to="/login" variant="contained">
            {t('nav.login')}
          </Button>
        </HomeSection>
      )}
    </Box>
  );
}

function HomeSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <Box component="section" sx={{ pt: 2, pb: 2.5, borderBottom: 1, borderColor: 'divider' }}>
      <Typography component="h2" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4, mb: 1.25 }}>
        {title}
      </Typography>
      {children}
    </Box>
  );
}
