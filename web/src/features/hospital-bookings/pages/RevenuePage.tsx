import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { ReportWorkbench } from '@/features/reports/components/ReportWorkbench';

/**
 * Revenue — the backend has no `/hospital-bookings/revenue/*` routes; the
 * figures come from report `hospital.revenue` (TenantAdmin scope) through
 * the reports engine (`POST /reports/hospital.revenue/run` + exports).
 */
export function RevenuePage() {
  const { t } = useTranslation();
  return (
    <>
      <PageHeader title={t('reports2.revenueTitle')} subtitle={t('reports2.revenueSubtitle')} />
      <ReportWorkbench fixedReportKey="hospital.revenue" />
    </>
  );
}
