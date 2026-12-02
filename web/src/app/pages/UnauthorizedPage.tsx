import LockOutlined from '@mui/icons-material/LockOutlined';
import { Box, Button, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';

/**
 * Standalone "unauthorized" page (route /unauthorized). Same content as
 * the in-shell AccessDenied for the permission case — kept as its own
 * route so it can be linked to directly. The back button goes to the
 * public home page.
 */
export default function UnauthorizedPage() {
  const { t } = useTranslation();
  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', alignContent: 'center', gap: 1.5, textAlign: 'center', px: 2 }}>
      <LockOutlined color="action" fontSize="large" />
      <Typography variant="h4">{t('access.unauthorizedTitle')}</Typography>
      <Typography color="text.secondary">{t('access.unauthorizedBody')}</Typography>
      <Button component={RouterLink} to="/" variant="contained">
        {t('nav.home')}
      </Button>
    </Box>
  );
}
