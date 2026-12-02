import ExtensionOffOutlined from '@mui/icons-material/ExtensionOffOutlined';
import { Box, Button, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';

/**
 * Standalone "module not enabled" page (route /module-not-enabled).
 * Same content as the in-shell AccessDenied for the module case — kept as
 * its own route so it can be linked to directly (e.g. from an error toast
 * in a later step). The back button goes to the public home page.
 */
export default function ModuleNotEnabledPage() {
  const { t } = useTranslation();
  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', alignContent: 'center', gap: 1.5, textAlign: 'center', px: 2 }}>
      <ExtensionOffOutlined color="action" fontSize="large" />
      <Typography variant="h4">{t('access.moduleTitle')}</Typography>
      <Typography color="text.secondary">{t('access.moduleBody')}</Typography>
      <Button component={RouterLink} to="/" variant="contained">
        {t('nav.home')}
      </Button>
    </Box>
  );
}
