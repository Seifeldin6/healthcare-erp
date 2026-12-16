import ExtensionOffOutlined from '@mui/icons-material/ExtensionOffOutlined';
import LockOutlined from '@mui/icons-material/LockOutlined';
import { Box, Button, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { PharmacistActivationNotice } from '@/features/consultation/components/PharmacistActivationNotice';
import { useAccess } from '../hooks/useAccess';
import { isConsultantRole } from '../policy';

interface AccessDeniedProps {
  reason: 'module' | 'permission';
}

/**
 * In-shell message for a page the user cannot open (module not in the plan,
 * or missing permission / wrong role). The "back" button always goes to the
 * public home page ('/'): going back to '/app' would loop when the console
 * index itself is denied.
 *
 * Special case: a self-registered pharmacist has no organisation yet, so the
 * backend grants no modules at all. "Not in your plan" would be misleading
 * there — they get the activation notice (status + re-check) instead.
 */
export function AccessDenied({ reason }: AccessDeniedProps) {
  const { t } = useTranslation();
  const { entitlements, role } = useAccess();
  const moduleCase = reason === 'module';
  if (
    moduleCase
    && isConsultantRole(role)
    && entitlements?.tenant === null
    && entitlements.modules.length === 0
  ) {
    return <PharmacistActivationNotice />;
  }
  return (
    <Box sx={{ minHeight: '50vh', display: 'grid', placeItems: 'center', alignContent: 'center', gap: 1.5, textAlign: 'center', px: 2 }}>
      {moduleCase ? (
        <ExtensionOffOutlined color="action" fontSize="large" />
      ) : (
        <LockOutlined color="action" fontSize="large" />
      )}
      <Typography variant="h5">
        {t(moduleCase ? 'access.moduleTitle' : 'access.unauthorizedTitle')}
      </Typography>
      <Typography color="text.secondary">
        {t(moduleCase ? 'access.moduleBody' : 'access.unauthorizedBody')}
      </Typography>
      <Button component={RouterLink} to="/" variant="contained">
        {t('nav.home')}
      </Button>
    </Box>
  );
}
