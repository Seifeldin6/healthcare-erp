import { Alert, Card, CardContent } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';

/**
 * Earnings — a Soon placeholder with an honest note, not a fake chart:
 * the backend does not compute earnings (no earnings endpoint, and the
 * dashboard "pending earnings" value is always null — contract §7).
 * The page exists in the nav (old design) so the gap is visible instead
 * of hidden.
 */
export function EarningsPage() {
  const { t } = useTranslation();
  return (
    <>
      <PageHeader
        title={t('consultation.earnings.title')}
        subtitle={t('consultation.earnings.subtitle')}
      />
      <Card>
        <CardContent>
          <Alert severity="info" variant="outlined">
            {t('consultation.earnings.notAvailable')}
          </Alert>
        </CardContent>
      </Card>
    </>
  );
}
