import { Alert, AlertTitle } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { MODULE_KEYS } from '@/features/access-control/types';

/**
 * A ReadOnly module (subscription pending, expired, suspended or removed)
 * still serves reads; the backend refuses new activity with
 * 403 SUBSCRIPTION_INACTIVE. The banner tells the user up front instead of
 * letting every write fail by surprise. Nothing renders when every module
 * is Enabled or NotEnabled.
 */
export function ModuleStatusBanner() {
  const { t } = useTranslation();
  const { isReadOnly } = useAccess();
  const readOnly = MODULE_KEYS.filter((m) => isReadOnly?.(m) ?? false);
  if (readOnly.length === 0) return null;
  const names = readOnly.map((m) => t(`session.modules.names.${m}`)).join('، ');
  return (
    <Alert severity="warning" variant="outlined" sx={{ mb: 2 }}>
      <AlertTitle>{t('session.modules.readOnlyTitle')}</AlertTitle>
      {t('session.modules.readOnlyBody', { modules: names })}
    </Alert>
  );
}
