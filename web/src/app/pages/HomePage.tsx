import { Link as RouterLink } from 'react-router-dom';
import { Alert, Box, Button, Card, CardContent, Stack, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { checkBackend } from '@/shared/api/backendHealth';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { useLogout } from '@/features/auth/hooks/useLogout';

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

  const expiresText = expiresAt
    ? new Date(expiresAt).toLocaleString(language === 'ar' ? 'ar-EG' : 'en-GB')
    : '—';

  return (
    <Box sx={{ maxWidth: 720, mx: 'auto', px: 2, py: 4 }}>
      <PageHeader
        title={t('common.appName')}
        actions={
          <Button variant="outlined" onClick={toggleLanguage}>
            {language === 'ar' ? 'English' : 'العربية'}
          </Button>
        }
      />
      <Stack sx={{ gap: 2.5 }}>
        <Card variant="outlined">
          <CardContent>
            <Stack sx={{ gap: 2 }}>
              {health.isPending && <LoadingState label={t('backend.checking')} minHeight={80} />}
              {health.isError && (
                <Alert severity="error" action={<Button size="small" onClick={() => void health.refetch()}>{t('common.retry')}</Button>}>
                  {t('backend.unreachable')}
                </Alert>
              )}
              {health.data && (
                <Alert
                  severity={health.data.reachable ? 'success' : 'error'}
                  action={!health.data.reachable ? <Button size="small" onClick={() => void health.refetch()}>{t('common.retry')}</Button> : undefined}
                >
                  {health.data.reachable ? t('backend.reachable') : t('backend.unreachable')}
                </Alert>
              )}
            </Stack>
          </CardContent>
        </Card>
        {status === 'authenticated' && user ? (
          <Card variant="outlined">
            <CardContent>
              <Stack sx={{ gap: 1.5 }}>
                <Typography variant="h6">{t('home.session.title')}</Typography>
                <Typography>{t('home.session.role', { role: user.role })}</Typography>
                <Typography>{t('home.session.userId', { id: user.id })}</Typography>
                <Typography color="text.secondary">{t('home.session.expiresAt', { date: expiresText })}</Typography>
                <Box sx={{ display: 'flex', gap: 1.5, flexWrap: 'wrap' }}>
                  <Button component={RouterLink} to="/app" variant="contained">
                    {t('nav.console')}
                  </Button>
                  <Button variant="outlined" onClick={logout}>
                    {t('nav.logout')}
                  </Button>
                </Box>
              </Stack>
            </CardContent>
          </Card>
        ) : (
          <Box>
            <Button component={RouterLink} to="/login" variant="contained">
              {t('nav.login')}
            </Button>
          </Box>
        )}
      </Stack>
    </Box>
  );
}
