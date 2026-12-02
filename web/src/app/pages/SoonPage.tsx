import { Alert, Box } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import type { AppRouteDef } from '@/app/router/routeRegistry';

/**
 * Placeholder for a registry entry whose real page is built in a later
 * rebuild step. The route exists and is guarded like a real page — only
 * the content is "coming soon", with the step number that builds it.
 */
export function SoonPage({ def }: { def: AppRouteDef }) {
  const { t } = useTranslation();
  return (
    <Box>
      <PageHeader title={t(`nav.${def.labelKey}`)} />
      <Alert severity="info">
        {def.comingInStep !== undefined
          ? t('console.soon', { step: def.comingInStep })
          : t('common.soon')}
      </Alert>
    </Box>
  );
}
