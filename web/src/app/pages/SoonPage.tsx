import { Box } from '@mui/material';
import ConstructionOutlined from '@mui/icons-material/ConstructionOutlined';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { EmptyState } from '@/shared/components/EmptyState';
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
      <Box sx={{ borderTop: 1, borderBottom: 1, borderColor: 'divider' }}>
        <EmptyState
          icon={<ConstructionOutlined />}
          title={t('common.soon')}
          description={def.comingInStep !== undefined ? t('console.soon', { step: def.comingInStep }) : t('uiBilling.app.soonHint')}
        />
      </Box>
    </Box>
  );
}
