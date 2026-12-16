import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { Alert, Box, Button, Stack, TextField } from '@mui/material';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { numericSx, tokens } from '@/shared/theme/theme';
import { WorkSection } from '../components/WorkSection';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { FilterBar } from '@/shared/components/FilterBar';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate } from '@/shared/utils/format';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import type {
  ResearchAnalyticsByDiagnosis,
  ResearchAnalyticsByStatus,
  ResearchAnalyticsBySpecialty,
  ResearchAnalyticsDailyTrend,
} from '@/features/hospital-bookings/api/types';

export { fetchAllVisitReports } from '@/features/hospital-bookings/api/visitReports';

const MAX_RANGE_DAYS = 366;

const isoDate = (d: Date) => d.toISOString().slice(0, 10);
const defaultRange = () => {
  const to = new Date();
  const from = new Date(to.getTime() - 29 * 86_400_000);
  return { from: isoDate(from), to: isoDate(to) };
};

/**
 * Research analytics — `GET /hospital-bookings/analytics/research`
 * (HospitalAnalyticsRead). The backend requires BOTH dates (≤ 366 days),
 * scopes to the caller's tenant, and suppresses any count covering fewer
 * than `minimumGroupSize` patients (null → shown as "suppressed").
 */
export function AnalyticsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [draft, setDraft] = useState(defaultRange);
  const [applied, setApplied] = useState(defaultRange);

  const days = (Date.parse(draft.to) - Date.parse(draft.from)) / 86_400_000;
  const rangeError = !draft.from || !draft.to || !(days >= 0) ? 'order' : days > MAX_RANGE_DAYS ? 'long' : null;

  const analytics = useQuery({
    queryKey: ['hospital-bookings', 'research-analytics', applied],
    queryFn: () =>
      visitsApi.getResearchAnalytics({
        from: `${applied.from}T00:00:00.000Z`,
        to: `${applied.to}T23:59:59.999Z`,
      }),
  });

  const n = (v: number | null | undefined) => (v === null || v === undefined ? t('hb2.analytics.suppressed') : String(v));

  const specialtyColumns: Column<ResearchAnalyticsBySpecialty>[] = [
    { id: 'specialty', header: t('hospitalBookings.analytics.bySpecialty.columns.specialty'), render: (r) => r.specialty },
    { id: 'bookings', header: t('hospitalBookings.analytics.bySpecialty.columns.bookings'), numeric: true, render: (r) => r.bookingsCount },
    { id: 'completed', header: t('hospitalBookings.analytics.bySpecialty.columns.completedVisits'), numeric: true, render: (r) => n(r.completedVisitsCount) },
    { id: 'online', header: t('hospitalBookings.analytics.bySpecialty.columns.online'), numeric: true, render: (r) => n(r.onlineCount) },
    { id: 'walkIn', header: t('hospitalBookings.analytics.bySpecialty.columns.walkIn'), numeric: true, render: (r) => n(r.walkInCount) },
  ];
  const diagnosisColumns: Column<ResearchAnalyticsByDiagnosis>[] = [
    { id: 'code', header: t('hb2.analytics.diagnosisCode'), nowrap: true, render: (r) => <Box component="span" dir="ltr" sx={numericSx}>{r.diagnosisCode}</Box> },
    { id: 'count', header: t('hospitalBookings.analytics.byDiagnosis.columns.count'), numeric: true, render: (r) => r.count },
    { id: 'pct', header: t('hospitalBookings.analytics.byDiagnosis.columns.percentage'), numeric: true, render: (r) => `${r.percentage}%` },
  ];
  const statusColumns: Column<ResearchAnalyticsByStatus>[] = [
    { id: 'status', header: t('hospitalBookings.analytics.byStatus.columns.status'), render: (r) => t(`hospitalBookings.status.${r.status}`, { defaultValue: r.status }) },
    { id: 'count', header: t('hospitalBookings.analytics.byStatus.columns.count'), numeric: true, render: (r) => r.count },
  ];
  const trendColumns: Column<ResearchAnalyticsDailyTrend>[] = [
    { id: 'date', header: t('hospitalBookings.analytics.dailyTrends.columns.date'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDate(r.date, language)}</Box>, sortValue: (r) => r.date },
    { id: 'bookings', header: t('hospitalBookings.analytics.dailyTrends.columns.bookings'), numeric: true, render: (r) => r.bookingsCount },
    { id: 'completed', header: t('hospitalBookings.analytics.dailyTrends.columns.completedVisits'), numeric: true, render: (r) => n(r.completedVisitsCount) },
    { id: 'online', header: t('hospitalBookings.analytics.dailyTrends.columns.online'), numeric: true, render: (r) => n(r.onlineCount) },
    { id: 'walkIn', header: t('hospitalBookings.analytics.dailyTrends.columns.walkIn'), numeric: true, render: (r) => n(r.walkInCount) },
  ];

  const data = analytics.data;
  const stats: { key: string; value: number | null }[] = data
    ? [
        { key: 'totalBookings', value: data.totalBookings },
        { key: 'onlineBookings', value: data.onlineBookingsCount },
        { key: 'walkInBookings', value: data.walkInBookingsCount },
        { key: 'completedVisits', value: data.completedVisitsCount },
        { key: 'cancelled', value: data.cancelledCount },
        { key: 'noShow', value: data.noShowCount },
      ]
    : [];

  const isDefaultRange = (() => {
    const d = defaultRange();
    return applied.from === d.from && applied.to === d.to;
  })();

  return (
    <>
      <PageHeader
        title={t('hospitalBookings.analytics.title')}
        subtitle={t('hospitalBookings.analytics.subtitle')}
        instrument={
          data ? (
            <ReadoutStrip variant="inline" aria-label={t('hospitalBookings.analytics.title')}>
              {stats.map((s) => (
                <Readout
                  key={s.key}
                  label={t(`hospitalBookings.analytics.stats.${s.key}`)}
                  value={n(s.value)}
                  text={s.value === null}
                  size="md"
                />
              ))}
            </ReadoutStrip>
          ) : undefined
        }
      />
      <FilterBar
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ gap: 1.5, alignItems: { sm: 'flex-start' }, flexWrap: 'wrap' }}
        onClear={() => {
          const r = defaultRange();
          setDraft(r);
          setApplied(r);
        }}
        canClear={!isDefaultRange}
        clearLabel={t('hospitalBookings.analytics.filters.reset')}
      >
        <TextField
          type="date"
          label={t('hospitalBookings.analytics.filters.from')}
          value={draft.from}
          onChange={(e) => setDraft((d) => ({ ...d, from: e.target.value }))}
          slotProps={{ inputLabel: { shrink: true } }}
          size="small"
        />
        <TextField
          type="date"
          label={t('hospitalBookings.analytics.filters.to')}
          value={draft.to}
          onChange={(e) => setDraft((d) => ({ ...d, to: e.target.value }))}
          slotProps={{ inputLabel: { shrink: true } }}
          size="small"
          error={Boolean(rangeError)}
          helperText={rangeError ? t(rangeError === 'long' ? 'hb2.analytics.rangeTooLong' : 'hb2.analytics.rangeOrder') : undefined}
        />
        <Button variant="contained" disabled={Boolean(rangeError)} onClick={() => setApplied(draft)} sx={{ minHeight: 40 }}>
          {t('hospitalBookings.analytics.filters.apply')}
        </Button>
      </FilterBar>

      <Alert severity="info" icon={<InfoOutlined />} sx={{ mb: tokens.sectionGap }}>
        {t('hb2.analytics.privacy', { n: data?.minimumGroupSize ?? 5 })}
        {data && data.suppressedGroupsCount > 0 && ` ${t('hb2.analytics.suppressedGroups', { count: data.suppressedGroupsCount })}`}
      </Alert>

      {analytics.isPending ? (
        <LoadingState />
      ) : analytics.isError ? (
        <ErrorState description={apiErrorMessage(analytics.error, t)} onRetry={() => void analytics.refetch()} />
      ) : (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <Box sx={{ display: 'grid', gridTemplateColumns: { xs: '1fr', lg: 'repeat(2, minmax(0, 1fr))' }, columnGap: 4, rowGap: tokens.sectionGap }}>
            <WorkSection title={t('hospitalBookings.analytics.bySpecialty.title')}>
              <DataTable columns={specialtyColumns} rows={data?.bySpecialty ?? []} getRowId={(r) => r.specialty} emptyTitle={t('hospitalBookings.analytics.empty')} />
            </WorkSection>
            <WorkSection title={t('hospitalBookings.analytics.byStatus.title')}>
              <DataTable columns={statusColumns} rows={data?.byStatus ?? []} getRowId={(r) => r.status} emptyTitle={t('hospitalBookings.analytics.empty')} />
            </WorkSection>
          </Box>
          <WorkSection title={t('hospitalBookings.analytics.byDiagnosis.title')} subtitle={t('hospitalBookings.analytics.byDiagnosis.note')}>
            <DataTable columns={diagnosisColumns} rows={data?.byDiagnosis ?? []} getRowId={(r) => r.diagnosisCode} emptyTitle={t('hospitalBookings.analytics.empty')} />
          </WorkSection>
          <WorkSection title={t('hospitalBookings.analytics.dailyTrends.title')}>
            <DataTable
              columns={trendColumns}
              rows={data?.dailyTrends ?? []}
              getRowId={(r) => r.date}
              defaultSort={{ id: 'date', dir: 'desc' }}
              emptyTitle={t('hospitalBookings.analytics.empty')}
            />
          </WorkSection>
        </Stack>
      )}
    </>
  );
}
