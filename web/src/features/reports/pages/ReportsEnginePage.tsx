import { localizeCatalog } from '../reportCatalogAr';
import { Box } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { numericSx } from '@/shared/theme/theme';
import { reportKeys, reportsApi } from '../api/reportsApi';
import { ReportWorkbench } from '../components/ReportWorkbench';

/** `/app/reports` — every report the caller's role may run (`GET /reports/catalog`). */
export function ReportsEnginePage() {
  const { t } = useTranslation();
  // Same query (and cache entry) as the workbench: the faceplate shows the catalog's frame of reference.
  const { i18n: catalogI18n } = useTranslation();
  const catalog = useQuery({ queryKey: reportKeys.catalog, queryFn: reportsApi.catalog, staleTime: 5 * 60_000, select: (d) => localizeCatalog(d, catalogI18n.language) });
  const c = catalog.data;
  const meta: PageHeaderMetaItem[] | undefined = c
    ? [
        { id: 'reports', label: t('uiBilling.reports.available'), value: <Box component="span" sx={numericSx}>{c.reports.length}</Box>, emphasis: true },
        { id: 'tz', label: t('uiBilling.reports.timeZone'), value: <Box component="span" dir="ltr" sx={numericSx}>{c.timeZone}</Box> },
        { id: 'currency', label: t('uiBilling.reports.currency'), value: <Box component="span" dir="ltr" sx={numericSx}>{c.currency}</Box> },
        {
          id: 'k',
          label: t('uiBilling.reports.minGroup'),
          value: <Box component="span" sx={numericSx}>{c.minimumGroupSize}</Box>,
          hint: t('uiBilling.reports.minGroupHint'),
        },
      ]
    : undefined;
  return (
    <Box>
      <PageHeader title={t('reports2.title')} subtitle={t('reports2.subtitle')} meta={meta} />
      <ReportWorkbench />
    </Box>
  );
}
