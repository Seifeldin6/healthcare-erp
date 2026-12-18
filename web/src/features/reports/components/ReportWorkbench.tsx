import { localizeCatalog, localizeRun } from '../reportCatalogAr';
import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useMemo, useRef, useState } from 'react';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Checkbox,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Grid,
  IconButton,
  ListItemText,
  Menu,
  MenuItem,
  Stack,
  Switch,
  Tab,
  Tabs,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
  useMediaQuery,
} from '@mui/material';
import PlayArrowRounded from '@mui/icons-material/PlayArrowRounded';
import FileDownloadOutlined from '@mui/icons-material/FileDownloadOutlined';
import BookmarkAddOutlined from '@mui/icons-material/BookmarkAddOutlined';
import DeleteOutline from '@mui/icons-material/DeleteOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import DriveFileRenameOutlineOutlined from '@mui/icons-material/DriveFileRenameOutlineOutlined';
import CloseRounded from '@mui/icons-material/CloseRounded';
import AddRounded from '@mui/icons-material/AddRounded';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { adminSuperadminApi } from '@/features/admin/api/adminSuperadminApi';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { LoadingState } from '@/shared/components/LoadingState';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { Section } from '@/features/billing/components/billingUi';
import { useToast } from '@/shared/components/toastContext';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { formatDateTime, formatMoney } from '@/shared/utils/format';
import type { StatusTone } from '@/shared/types/common';
import {
  reportKeys,
  reportsApi,
  saveBlob,
  type RelativePeriod,
  type ReportCompareTo,
  type ReportDefinitionResponse,
  type ReportDrillDownRequest,
  type ReportExportResponse,
  type ReportFormat,
  type ReportFrequency,
  type ReportQueryInput,
  type ReportRow,
  type ReportRunResponse,
  type ReportScheduleRequest,
  type ReportScheduleResponse,
  type SavedReportResponse,
} from '../api/reportsApi';
import { GuidFilterField } from './reportFilterPickers';
import { daySpan, nextDay, storedToDays, zonedDayStartIso } from './reportTime';

const PERIODS: RelativePeriod[] = [
  'Today',
  'Yesterday',
  'Last7Days',
  'Last30Days',
  'ThisWeek',
  'LastWeek',
  'ThisMonth',
  'LastMonth',
  'ThisYear',
];
const FORMATS: ReportFormat[] = ['Csv', 'Xlsx', 'Pdf'];
const FREQUENCIES: ReportFrequency[] = ['Daily', 'Weekly', 'Monthly'];
/** `ReportEndpoints.ShareableRoles`. */
const SHARE_ROLES = ['TenantAdmin', 'Reception', 'Doctor', 'Nurse'];
/** `ReportScheduleRequestValidator`: HH:mm (24 h), 1..20 recipients, day of month 1..28. */
const LOCAL_TIME = /^([01][0-9]|2[0-3]):[0-5][0-9]$/;
const MAX_RECIPIENTS = 20;
const EXPORT_POLL_MS = 3000;
const DRILL_PAGE_SIZE = 20;
const ERROR_CODES: Record<string, string> = {
  REPORT_QUERY_INVALID: 'reports2.errors.REPORT_QUERY_INVALID',
  INVALID_DATE_RANGE: 'reports2.errors.INVALID_DATE_RANGE',
  REPORT_NOT_FOUND: 'reports2.errors.REPORT_NOT_FOUND',
  REPORT_EXPORT_NOT_READY: 'reports2.errors.REPORT_EXPORT_NOT_READY',
  TOO_MANY_REQUESTS: 'reports2.errors.TOO_MANY_REQUESTS',
  REPORT_RECIPIENT_NOT_ALLOWED: 'reports2.errors.REPORT_RECIPIENT_NOT_ALLOWED',
  SAVED_REPORT_NOT_FOUND: 'reportsExtra.errors.SAVED_REPORT_NOT_FOUND',
  REPORT_SCHEDULE_NOT_FOUND: 'reportsExtra.errors.REPORT_SCHEDULE_NOT_FOUND',
  REPORT_EXPORT_NOT_FOUND: 'reportsExtra.errors.REPORT_EXPORT_NOT_FOUND',
  STORAGE_UNAVAILABLE: 'reportsExtra.errors.STORAGE_UNAVAILABLE',
};

interface Draft {
  period: RelativePeriod | 'Custom';
  from: string;
  to: string;
  groupBy: string[];
  measures: string[];
  filters: Record<string, string>;
  compareTo: ReportCompareTo | '';
  /** '' = the server's default order (time grain ascending, else the first measure descending). */
  sortBy: string;
  sortDescending: boolean;
}

const draftFor = (def: ReportDefinitionResponse): Draft => ({
  period: 'ThisMonth',
  from: '',
  to: '',
  groupBy: [...def.defaultGroupBy],
  measures: [...def.defaultMeasures],
  filters: {},
  compareTo: '',
  sortBy: '',
  sortDescending: true,
});

/** The run's query. Custom days are whole days of the reporting time zone (see reportTime.ts). */
function toQuery(d: Draft, timeZone: string): ReportQueryInput {
  const filters = Object.fromEntries(Object.entries(d.filters).filter(([, v]) => v.trim() !== ''));
  // `ReportEngine.Resolve`: sortBy must be one of the grouped dimensions or chosen measures.
  const sortBy = d.sortBy && (d.groupBy.includes(d.sortBy) || d.measures.includes(d.sortBy)) ? d.sortBy : null;
  return {
    ...(d.period === 'Custom'
      ? { from: zonedDayStartIso(d.from, timeZone), to: d.to ? zonedDayStartIso(nextDay(d.to), timeZone) : null }
      : { relativePeriod: d.period }),
    groupBy: d.groupBy,
    measures: d.measures,
    filters: Object.keys(filters).length ? filters : null,
    compareTo: d.compareTo || null,
    sortBy,
    sortDescending: sortBy ? d.sortDescending : null,
  };
}

function fromQuery(def: ReportDefinitionResponse, q: ReportQueryInput, timeZone: string): Draft {
  const days = storedToDays(q.from, q.to, timeZone);
  return {
    period: q.relativePeriod ?? (q.from ? 'Custom' : 'ThisMonth'),
    from: days.from,
    to: days.to,
    groupBy: q.groupBy ?? [...def.defaultGroupBy],
    measures: q.measures && q.measures.length ? q.measures : [...def.defaultMeasures],
    filters: q.filters ?? {},
    compareTo: q.compareTo ?? '',
    sortBy: q.sortBy ?? '',
    sortDescending: q.sortDescending ?? true,
  };
}

/** What a clicked row drills into: the run's period/filters, its groupBy and the row's keys. */
interface DrillTarget {
  reportKey: string;
  title: string;
  request: ReportDrillDownRequest;
}

interface TrackedExport {
  id: string;
  format: ReportFormat;
}

type PanelTab = 'exports' | 'saved' | 'schedules';
const PANEL_TABS: readonly PanelTab[] = ['exports', 'saved', 'schedules'];

/**
 * Generic report runner over `/api/reports`: pick a report (or use a
 * fixed one), choose period / grouping / measures / filters / order, run
 * it, drill into a row, export it asynchronously (tracked until it is
 * ready, then downloaded), save / update it and schedule saved reports.
 * Every figure comes from the server; only formatting happens here.
 * The chosen report and the lower panel's tab live in the URL.
 */
export function ReportWorkbench({ fixedReportKey }: { fixedReportKey?: string }) {
  const { t } = useTranslation();
  const { role, profile } = useAccess();
  // `ValidateSharing`: only callers with a tenant may share (a SuperAdmin has none).
  const canShare = profile ? Boolean(profile.tenantId) : role !== 'SuperAdmin';

  const { i18n: catalogI18n } = useTranslation();
  const catalog = useQuery({ queryKey: reportKeys.catalog, queryFn: reportsApi.catalog, staleTime: 5 * 60_000, select: (d) => localizeCatalog(d, catalogI18n.language) });
  const reports = catalog.data?.reports ?? [];
  const timeZone = catalog.data?.timeZone ?? 'Africa/Cairo';
  const url = useUrlFilters({ report: '', panel: 'exports' });
  const urlReport = url.filters.report;
  const setUrlFilter = url.setFilter;
  const selectedKey = fixedReportKey ?? urlReport;
  const setSelectedKey = (key: string) => setUrlFilter('report', key);
  const def = reports.find((r) => r.key === selectedKey) ?? null;
  const tab: PanelTab = PANEL_TABS.includes(url.filters.panel as PanelTab) ? (url.filters.panel as PanelTab) : 'exports';

  const [draft, setDraft] = useState<Draft | null>(null);
  const [applied, setApplied] = useState<{ key: string; query: ReportQueryInput } | null>(null);
  const [page, setPage] = useState(1);
  const [loadedSaved, setLoadedSaved] = useState<SavedReportResponse | null>(null);
  const [tracked, setTracked] = useState<TrackedExport[]>([]);
  const [drill, setDrill] = useState<DrillTarget | null>(null);

  // No (or an unknown) report in the URL: open the first one the caller may run.
  useEffect(() => {
    if (fixedReportKey || reports.length === 0) return;
    if (!reports.some((r) => r.key === urlReport)) setUrlFilter('report', reports[0]?.key ?? '');
  }, [reports, urlReport, setUrlFilter, fixedReportKey]);

  // A saved report opened for another report definition is applied once that definition is selected.
  const pendingSaved = useRef<SavedReportResponse | null>(null);
  const applySaved = (target: ReportDefinitionResponse, s: SavedReportResponse) => {
    setDraft(fromQuery(target, s.query, timeZone));
    setPage(1);
    setApplied({ key: target.key, query: s.query });
    setLoadedSaved(s);
  };

  useEffect(() => {
    if (!def) return;
    const pending = pendingSaved.current;
    if (pending && pending.reportKey === def.key) {
      pendingSaved.current = null;
      applySaved(def, pending);
      return;
    }
    setDraft(draftFor(def));
    setApplied(null);
    setPage(1);
    setLoadedSaved(null);
  }, [def?.key]); // eslint-disable-line react-hooks/exhaustive-deps

  const run = useQuery({
    queryKey: applied ? reportKeys.run(applied.key, applied.query, page) : ['reports', 'idle'],
    queryFn: () => reportsApi.run(applied!.key, applied!.query, page),
    select: (d) => localizeRun(d, catalogI18n.language),
    enabled: applied !== null,
    placeholderData: keepPreviousData,
  });

  const customMissing = draft?.period === 'Custom' && (!draft.from || !draft.to);
  const customOrder = draft?.period === 'Custom' && Boolean(draft.from && draft.to) && draft.to < draft.from;
  const customTooLong = Boolean(
    def && draft?.period === 'Custom' && draft.from && draft.to && !customOrder && daySpan(draft.from, draft.to) > def.maxRangeDays,
  );
  const rangeInvalid = customMissing || customOrder || customTooLong;

  if (catalog.isPending) return <LoadingState />;
  if (catalog.isError) return <ErrorState description={apiErrorMessage(catalog.error, t)} onRetry={() => void catalog.refetch()} />;
  if (reports.length === 0 || (fixedReportKey && !def)) {
    return <EmptyState title={t('reports2.noReports')} description={t('uiBilling.reports.noReportsHint')} />;
  }

  const openSaved = (s: SavedReportResponse) => {
    const target = reports.find((r) => r.key === s.reportKey);
    if (!target) return;
    if (def && def.key === target.key) {
      applySaved(target, s);
    } else {
      pendingSaved.current = s;
      setSelectedKey(target.key);
    }
  };

  // Drill-down needs the same groupBy as the run; the grand total drills with no grouping, which a report with
  // required dimensions refuses (`ReportEngine.Resolve`), so its total stays plain.
  const drillable = Boolean(def?.supportsDrillDown && applied && applied.key === def.key);
  const onDrill = (groupBy: string[], groupKeys: (string | null)[], title: string) => {
    if (!applied) return;
    const q = applied.query;
    setDrill({
      reportKey: applied.key,
      title,
      request: {
        from: q.from ?? null,
        to: q.to ?? null,
        relativePeriod: q.relativePeriod ?? null,
        filters: q.filters ?? null,
        groupBy,
        groupKeys,
      },
    });
  };

  const sortOptions = def && draft
    ? [
        ...draft.groupBy.map((k) => ({ key: k, label: def.dimensions.find((d) => d.key === k)?.label ?? k })),
        ...draft.measures.map((k) => ({ key: k, label: def.measures.find((m) => m.key === k)?.label ?? k })),
      ]
    : [];
  const sortBy = draft && sortOptions.some((o) => o.key === draft.sortBy) ? draft.sortBy : '';
  const rangeHelper = customOrder ? t('reports2.rangeInvalid') : customTooLong && def ? t('uiBilling.reports.rangeTooLong', { n: def.maxRangeDays }) : undefined;

  return (
    <Box>
      {def && draft && (
        <Section
          id="report-options"
          title={t('uiBilling.reports.optionsTitle')}
          note={t('reports2.dateBasis', { basis: def.dateBasis })}
        >
          {def.description && (
            <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mb: 1.5, maxWidth: 820 }}>{def.description}</Typography>
          )}
          <Grid container spacing={2}>
            {!fixedReportKey && (
              <Grid size={{ xs: 12, md: 6 }}>
                <TextField select fullWidth size="small" name="report" label={t('reports2.catalog')} value={selectedKey} onChange={(e) => setSelectedKey(e.target.value)}>
                  {reports.map((r) => (
                    <MenuItem key={r.key} value={r.key}>
                      {r.title}
                    </MenuItem>
                  ))}
                </TextField>
              </Grid>
            )}
            <Grid size={{ xs: 12, sm: 6, md: fixedReportKey ? 4 : 6 }}>
              <TextField
                select
                fullWidth
                size="small"
                name="period"
                label={t('reports2.period')}
                value={draft.period}
                onChange={(e) => setDraft({ ...draft, period: e.target.value as Draft['period'] })}
              >
                {PERIODS.map((p) => (
                  <MenuItem key={p} value={p}>
                    {t(`reports2.periods.${p}`)}
                  </MenuItem>
                ))}
                <MenuItem value="Custom">{t('reports2.custom')}</MenuItem>
              </TextField>
            </Grid>
            {draft.period === 'Custom' && (
              <>
                <Grid size={{ xs: 6, md: 3 }}>
                  <TextField
                    fullWidth
                    size="small"
                    type="date"
                    name="from"
                    label={t('reports2.from')}
                    value={draft.from}
                    error={customOrder || customTooLong}
                    onChange={(e) => setDraft({ ...draft, from: e.target.value })}
                    slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr', max: draft.to || undefined } }}
                  />
                </Grid>
                <Grid size={{ xs: 6, md: 3 }}>
                  <TextField
                    fullWidth
                    size="small"
                    type="date"
                    name="to"
                    label={t('reports2.to')}
                    value={draft.to}
                    error={customOrder || customTooLong}
                    helperText={rangeHelper ?? t('uiBilling.reports.zoneHint', { tz: timeZone })}
                    onChange={(e) => setDraft({ ...draft, to: e.target.value })}
                    slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr', min: draft.from || undefined } }}
                  />
                </Grid>
              </>
            )}
            <Grid size={{ xs: 12, md: 6 }}>
              <MultiSelect
                label={t('reports2.groupBy')}
                helper={t('reports2.maxDims', { n: def.maxDimensions })}
                options={def.dimensions.map((d) => ({ key: d.key, label: d.label }))}
                value={draft.groupBy}
                max={def.maxDimensions}
                onChange={(groupBy) => setDraft({ ...draft, groupBy })}
              />
            </Grid>
            <Grid size={{ xs: 12, md: 6 }}>
              <MultiSelect
                label={t('reports2.measures')}
                helper={draft.measures.length === 0 ? t('uiBilling.reports.pickMeasure') : undefined}
                error={draft.measures.length === 0}
                options={def.measures.map((m) => ({ key: m.key, label: m.label, hint: m.definition ?? undefined }))}
                value={draft.measures}
                onChange={(measures) => setDraft({ ...draft, measures })}
              />
            </Grid>
            <Grid size={12}>
              <Typography component="h3" sx={{ fontSize: 13, fontWeight: 700, color: 'text.secondary', pt: 1.5, borderTop: 1, borderColor: 'divider' }}>
                {t('reports2.filtersAndSort')}
              </Typography>
            </Grid>
            {def.filters.map((f) => (
              <Grid key={f.key} size={{ xs: 12, sm: 6, md: 3 }}>
                {f.type === 'Choice' ? (
                  <TextField
                    select
                    fullWidth
                    size="small"
                    name={f.key}
                    label={f.label}
                    value={draft.filters[f.key] ?? ''}
                    onChange={(e) => setDraft({ ...draft, filters: { ...draft.filters, [f.key]: e.target.value } })}
                  >
                    <MenuItem value="">{t('reports2.any')}</MenuItem>
                    {(f.choices ?? []).map((c) => (
                      <MenuItem key={c} value={c}>
                        {c}
                      </MenuItem>
                    ))}
                  </TextField>
                ) : f.type === 'Guid' ? (
                  <GuidFilterField
                    filter={f}
                    value={draft.filters[f.key] ?? ''}
                    onChange={(v) => setDraft({ ...draft, filters: { ...draft.filters, [f.key]: v } })}
                  />
                ) : (
                  <TextField
                    fullWidth
                    size="small"
                    name={f.key}
                    autoComplete="off"
                    label={f.label}
                    value={draft.filters[f.key] ?? ''}
                    onChange={(e) => setDraft({ ...draft, filters: { ...draft.filters, [f.key]: e.target.value } })}
                    slotProps={{ htmlInput: { dir: 'auto', maxLength: 200 } }}
                  />
                )}
              </Grid>
            ))}
            {def.supportsComparison && (
              <Grid size={{ xs: 12, sm: 6, md: 3 }}>
                <TextField
                  select
                  fullWidth
                  size="small"
                  name="compareTo"
                  label={t('reports2.compare')}
                  value={draft.compareTo}
                  onChange={(e) => setDraft({ ...draft, compareTo: e.target.value as Draft['compareTo'] })}
                >
                  <MenuItem value="">{t('reports2.noCompare')}</MenuItem>
                  <MenuItem value="PreviousPeriod">{t('reports2.compareTo.PreviousPeriod')}</MenuItem>
                  <MenuItem value="SamePeriodLastYear">{t('reports2.compareTo.SamePeriodLastYear')}</MenuItem>
                </TextField>
              </Grid>
            )}
            <Grid size={{ xs: 12, sm: 6, md: 3 }}>
              <TextField
                select
                fullWidth
                size="small"
                name="sortBy"
                label={t('uiBilling.reports.sortBy')}
                value={sortBy}
                onChange={(e) => setDraft({ ...draft, sortBy: e.target.value })}
                helperText={sortBy ? undefined : t('uiBilling.reports.sortDefaultHint')}
              >
                <MenuItem value="">{t('uiBilling.reports.sortDefault')}</MenuItem>
                {sortOptions.map((o) => (
                  <MenuItem key={o.key} value={o.key}>
                    {o.label}
                  </MenuItem>
                ))}
              </TextField>
            </Grid>
            {sortBy && (
              <Grid size={{ xs: 12, sm: 6, md: 3 }}>
                <ToggleButtonGroup
                  exclusive
                  size="small"
                  fullWidth
                  value={draft.sortDescending ? 'desc' : 'asc'}
                  onChange={(_, v: 'asc' | 'desc' | null) => v && setDraft({ ...draft, sortDescending: v === 'desc' })}
                  aria-label={t('uiBilling.reports.sortDirection')}
                  sx={{ height: 40 }}
                >
                  <ToggleButton value="desc">{t('uiBilling.reports.sortDesc')}</ToggleButton>
                  <ToggleButton value="asc">{t('uiBilling.reports.sortAsc')}</ToggleButton>
                </ToggleButtonGroup>
              </Grid>
            )}
          </Grid>
          {loadedSaved && loadedSaved.reportKey === def.key && (
            <Box sx={{ mt: 2 }}>
              <SavedReportBar
                saved={loadedSaved}
                query={toQuery(draft, timeZone)}
                disabled={rangeInvalid || draft.measures.length === 0}
                canShare={canShare}
                onChanged={setLoadedSaved}
                onClose={() => setLoadedSaved(null)}
              />
            </Box>
          )}
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', mt: 2 }}>
            <Button
              variant="contained"
              startIcon={<PlayArrowRounded />}
              disabled={rangeInvalid || draft.measures.length === 0}
              onClick={() => {
                setPage(1);
                setApplied({ key: def.key, query: toQuery(draft, timeZone) });
              }}
            >
              {t('reports2.run')}
            </Button>
            <ExportButton
              reportKey={def.key}
              query={toQuery(draft, timeZone)}
              disabled={rangeInvalid}
              onQueued={(e) => setTracked((list) => [{ id: e.id, format: e.format }, ...list.filter((x) => x.id !== e.id)])}
            />
            <SaveButton
              reportKey={def.key}
              query={toQuery(draft, timeZone)}
              disabled={rangeInvalid}
              canShare={canShare}
              onSaved={setLoadedSaved}
            />
          </Stack>
          {tracked.length > 0 && (
            <Stack spacing={1} sx={{ mt: 2 }} aria-live="polite">
              {tracked.map((x) => (
                <ExportTracker key={x.id} item={x} onDismiss={() => setTracked((list) => list.filter((y) => y.id !== x.id))} />
              ))}
            </Stack>
          )}
        </Section>
      )}

      {!applied ? (
        <Section id="report-result" title={t('uiBilling.reports.resultTitle')}>
          <Box sx={{ borderTop: 1, borderBottom: 1, borderColor: 'divider' }}>
            <EmptyState icon={<PlayArrowRounded />} title={t('reports2.notRunYet')} description={t('uiBilling.reports.notRunHint')} minHeight={160} />
          </Box>
        </Section>
      ) : run.isPending ? (
        <Section id="report-result" title={t('uiBilling.reports.resultTitle')}>
          <LoadingState />
        </Section>
      ) : run.isError ? (
        <Section id="report-result" title={t('uiBilling.reports.resultTitle')}>
          <ErrorState description={apiErrorMessage(run.error, t, ERROR_CODES)} onRetry={() => void run.refetch()} />
        </Section>
      ) : (
        <ReportResult
          result={run.data}
          fetching={run.isFetching}
          onPage={setPage}
          // While a new run loads, the rows shown belong to the previous query: no drill-down from them.
          drillable={drillable && !run.isPlaceholderData}
          totalDrillable={drillable && !run.isPlaceholderData && (def?.requiredDimensions.length ?? 0) === 0}
          onDrill={onDrill}
        />
      )}

      {fixedReportKey ? (
        <Section id="report-exports" title={t('reports2.exportsTitle')}>
          <ExportsList />
        </Section>
      ) : (
        <Box component="section" aria-label={t('reportsExtra.tabs.label')} sx={{ mt: '20px', pt: '4px', borderTop: 1, borderColor: 'divider' }}>
          <Tabs
            value={tab}
            onChange={(_, v: PanelTab) => setUrlFilter('panel', v)}
            aria-label={t('reportsExtra.tabs.label')}
            variant="scrollable"
            scrollButtons={false}
            sx={{ mb: 2, marginInlineStart: '-12px' }}
          >
            <Tab value="exports" label={t('reportsExtra.tabs.exports')} id="reports-tab-exports" aria-controls="reports-panel-exports" />
            <Tab value="saved" label={t('reportsExtra.tabs.saved')} id="reports-tab-saved" aria-controls="reports-panel-saved" />
            <Tab value="schedules" label={t('reportsExtra.tabs.schedules')} id="reports-tab-schedules" aria-controls="reports-panel-schedules" />
          </Tabs>
          <Box role="tabpanel" id={`reports-panel-${tab}`} aria-labelledby={`reports-tab-${tab}`}>
            {tab === 'exports' && <ExportsList />}
            {tab === 'saved' && (
              <SavedReports
                reports={reports}
                canShare={canShare}
                onLoad={openSaved}
                onChanged={(s) => setLoadedSaved((cur) => (cur && cur.id === s.id ? s : cur))}
                onDeleted={(id) => setLoadedSaved((cur) => (cur && cur.id === id ? null : cur))}
              />
            )}
            {tab === 'schedules' && <SchedulesPanel timeZone={timeZone} />}
          </Box>
        </Box>
      )}

      {drill && <DrillDownDialog key={JSON.stringify(drill)} target={drill} onClose={() => setDrill(null)} />}
    </Box>
  );
}

function MultiSelect({
  label,
  helper,
  error,
  options,
  value,
  max,
  onChange,
}: {
  label: string;
  helper?: string;
  error?: boolean;
  options: { key: string; label: string; hint?: string }[];
  value: string[];
  max?: number;
  onChange: (v: string[]) => void;
}) {
  const labelOf = (k: string) => options.find((o) => o.key === k)?.label ?? k;
  return (
    <TextField
      select
      fullWidth
      size="small"
      label={label}
      value={value}
      error={error}
      helperText={helper}
      onChange={(e) => {
        const raw = e.target.value as unknown as string | string[];
        const next = typeof raw === 'string' ? raw.split(',') : raw;
        onChange(max ? next.slice(0, max) : next);
      }}
      slotProps={{
        select: {
          multiple: true,
          renderValue: (selected) => (
            <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 0.5 }}>
              {(selected as string[]).map((k) => (
                <Chip key={k} size="small" label={labelOf(k)} />
              ))}
            </Box>
          ),
        },
      }}
    >
      {options.map((o) => (
        <MenuItem key={o.key} value={o.key} disabled={Boolean(max && value.length >= max && !value.includes(o.key))}>
          <Checkbox size="small" checked={value.includes(o.key)} />
          <ListItemText primary={o.label} secondary={o.hint} />
        </MenuItem>
      ))}
    </TextField>
  );
}

function useFormatValue() {
  const language = useUiStore((s) => s.language);
  return (v: number | null, kind: string, currency: string) => {
    if (v === null || v === undefined) return '—';
    switch (kind) {
      case 'Money':
        return formatMoney(v, currency, language);
      case 'Percent':
        return `${v}%`;
      case 'Minutes':
        return `${v} min`;
      case 'Hours':
        return `${v} h`;
      default:
        return new Intl.NumberFormat('en-US').format(v);
    }
  };
}

type ResultRow = ReportRow & { _i: number };

function ReportResult({
  result,
  fetching,
  onPage,
  drillable,
  totalDrillable,
  onDrill,
}: {
  result: ReportRunResponse;
  fetching: boolean;
  onPage: (p: number) => void;
  drillable: boolean;
  totalDrillable: boolean;
  onDrill: (groupBy: string[], groupKeys: (string | null)[], title: string) => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const fmt = useFormatValue();
  const compare = result.compareTo !== null;
  const rows: ResultRow[] = (result.rows.items ?? []).map((r, i) => ({ ...r, _i: i }));
  const groupBy = result.dimensions.map((d) => d.key);
  const groupOf = (r: ResultRow) => r.labels.map((l, j) => l ?? r.keys[j] ?? '—').join(' · ');
  const kindOf = (j: number) => result.measures[j]?.kind ?? 'Count';
  const n = result.measures.length || 1;

  const columns: Column<ResultRow>[] = [
    ...result.dimensions.map((d, j) => ({
      id: `d-${d.key}`,
      header: d.label,
      render: (r: ResultRow) => <span dir="auto">{r.labels[j] ?? r.keys[j] ?? '—'}</span>,
    })),
    ...result.measures.map((m, j) => ({
      id: `m-${m.key}`,
      header: m.label,
      numeric: true,
      nowrap: true,
      render: (r: ResultRow) => <span dir="ltr">{fmt(r.values[j] ?? null, kindOf(j), result.currency)}</span>,
    })),
    ...(compare
      ? result.measures.map((m, j) => ({
          id: `p-${m.key}`,
          header: `${m.label} (${t('reports2.previous')})`,
          numeric: true,
          nowrap: true,
          render: (r: ResultRow) => (
            <Box component="span" dir="ltr" sx={{ color: 'text.secondary' }}>
              {fmt(r.previousValues?.[j] ?? null, kindOf(j), result.currency)}
            </Box>
          ),
        }))
      : []),
  ];

  return (
    <Section
      id="report-result"
      title={result.title}
      note={
        <Box component="span" sx={numericSx}>
          {t('reports2.range', {
            from: formatDateTime(result.fromUtc, language),
            to: formatDateTime(result.toUtc, language),
            tz: result.timeZone,
          })}
        </Box>
      }
      actions={
        totalDrillable ? (
          <Button size="small" variant="outlined" onClick={() => onDrill([], [], t('reportsExtra.drill.allRows'))}>
            {t('uiBilling.reports.allRecords')}
          </Button>
        ) : undefined
      }
    >
      <ReadoutStrip aria-label={t('reports2.total')} columns={{ xs: Math.min(2, n), sm: Math.min(3, n), lg: Math.min(6, n) }}>
        {result.measures.map((m, j) => (
          <Readout
            key={m.key}
            size="md"
            label={m.label}
            value={fmt(result.totals[j] ?? null, kindOf(j), result.currency)}
            caption={
              compare
                ? `${t('reports2.previous')}: ${fmt(result.previousTotals?.[j] ?? null, kindOf(j), result.currency)}`
                : (m.definition ?? undefined)
            }
          />
        ))}
      </ReadoutStrip>
      {result.suppressedGroups > 0 && (
        <Alert severity="info" sx={{ mt: 2 }}>
          {t('reports2.suppressed', { count: result.suppressedGroups, k: result.minimumGroupSize ?? 5 })}
        </Alert>
      )}
      {result.totalsCoverShownGroupsOnly && (
        <Alert severity="info" sx={{ mt: 2 }}>
          {t('reports2.shownOnly')}
        </Alert>
      )}
      <Typography sx={{ fontSize: 12.5, color: 'text.secondary', mt: 2, mb: 1 }}>
        {drillable ? t('uiBilling.reports.rowDrillHint') : t('uiBilling.reports.totalsNote')}
      </Typography>
      <DataTable
        columns={columns}
        rows={rows}
        getRowId={(r) => `${r.keys.join('|')}-${r._i}`}
        fetching={fetching}
        caption={result.title}
        emptyTitle={t('reports2.noRows')}
        emptyDescription={t('uiBilling.reports.noRowsHint')}
        onRowClick={drillable ? (r) => onDrill(groupBy, r.keys, groupOf(r)) : undefined}
        footer={
          result.rows.totalPages > 1 ? (
            <Pager
              pageNumber={result.rows.pageNumber}
              totalPages={result.rows.totalPages}
              totalCount={result.rows.totalCount}
              disabled={fetching}
              onChange={onPage}
            />
          ) : undefined
        }
      />
    </Section>
  );
}

const ISO_TIMESTAMP = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/;

type DrillRow = { i: number; cells: (string | number | boolean | null)[] };

/** POST /reports/{key}/drill-down: the records behind one group, paged; never patient identifiers. */
function DrillDownDialog({ target, onClose }: { target: DrillTarget; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const fullScreen = useMediaQuery('(max-width:599.95px)');
  const [page, setPage] = useState(1);
  const body = useMemo<ReportDrillDownRequest>(
    () => ({ ...target.request, pageNumber: page, pageSize: DRILL_PAGE_SIZE }),
    [target, page],
  );
  const q = useQuery({
    queryKey: reportKeys.drillDown(target.reportKey, body),
    queryFn: () => reportsApi.drillDown(target.reportKey, body),
    placeholderData: keepPreviousData,
  });

  const cell = (v: string | number | boolean | null) => {
    if (v === null || v === undefined) return '—';
    if (typeof v === 'boolean') return t(v ? 'reportsExtra.drill.yes' : 'reportsExtra.drill.no');
    if (typeof v === 'number') return <span dir="ltr">{new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 }).format(v)}</span>;
    if (ISO_TIMESTAMP.test(v)) return <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(v, language)}</Box>;
    return <span dir="auto">{v}</span>;
  };

  const data = q.data;
  const rows: DrillRow[] = (data?.rows.items ?? []).map((cells, i) => ({ i, cells }));
  const first = rows[0]?.cells ?? [];
  const columns: Column<DrillRow>[] = (data?.columns ?? []).map((c, j) => ({
    id: c.key,
    header: c.label,
    nowrap: true,
    numeric: typeof first[j] === 'number',
    render: (r: DrillRow) => cell(r.cells[j] ?? null),
  }));
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="lg" fullScreen={fullScreen} aria-labelledby="report-drill-title">
      <DialogTitle id="report-drill-title" sx={{ paddingInlineEnd: 7 }}>
        {t('reportsExtra.drill.title')}
        <Typography component="div" dir="auto" sx={{ fontSize: 13.5, color: 'text.secondary' }}>
          {t('reportsExtra.drill.group', { group: target.title })}
        </Typography>
        {data && (
          <Typography component="div" sx={{ ...numericSx, fontSize: 12.5, color: 'text.secondary' }}>
            {t('reportsExtra.drill.range', { from: formatDateTime(data.fromUtc, language), to: formatDateTime(data.toUtc, language) })}
          </Typography>
        )}
        <IconButton aria-label={t('reportsExtra.drill.close')} onClick={onClose} sx={{ position: 'absolute', top: 12, insetInlineEnd: 12 }}>
          <CloseRounded />
        </IconButton>
      </DialogTitle>
      <DialogContent>
        {q.isPending ? (
          <LoadingState minHeight={200} />
        ) : q.isError ? (
          <ErrorState description={apiErrorMessage(q.error, t, ERROR_CODES)} onRetry={() => void q.refetch()} minHeight={200} />
        ) : (
          <DataTable
            columns={columns}
            rows={rows}
            getRowId={(r) => String(r.i)}
            fetching={q.isFetching}
            caption={t('reportsExtra.drill.title')}
            emptyTitle={t('reportsExtra.drill.noRows')}
            emptyDescription={t('uiBilling.reports.drillEmptyHint')}
          />
        )}
      </DialogContent>
      <DialogActions sx={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
        {data && data.rows.totalPages > 1 ? (
          <Pager
            pageNumber={data.rows.pageNumber}
            totalPages={data.rows.totalPages}
            totalCount={data.rows.totalCount}
            disabled={q.isFetching}
            onChange={setPage}
          />
        ) : (
          <span />
        )}
        <Button variant="outlined" onClick={onClose}>{t('reportsExtra.drill.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function ExportButton({
  reportKey,
  query,
  disabled,
  onQueued,
}: {
  reportKey: string;
  query: ReportQueryInput;
  disabled?: boolean;
  onQueued: (e: ReportExportResponse) => void;
}) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const create = useApiMutation({
    mutationFn: (format: ReportFormat) => reportsApi.createExport(reportKey, query, format),
    invalidate: [['reports', 'exports']],
    success: 'reportsExtra.exportTrack.queued',
    errorCodes: ERROR_CODES,
    onSuccess: (e) => onQueued(e),
  });
  return (
    <>
      <Button
        variant="outlined"
        startIcon={<FileDownloadOutlined />}
        disabled={disabled || create.isPending}
        onClick={(e) => setAnchor(e.currentTarget)}
      >
        {t('reports2.export')}
      </Button>
      <Menu anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)}>
        {FORMATS.map((f) => (
          <MenuItem
            key={f}
            onClick={() => {
              setAnchor(null);
              create.mutate(f);
            }}
          >
            <ListItemText primary={formatLabel(f)} secondary={f === 'Pdf' ? t('reports2.pdfNote') : undefined} />
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}

const formatLabel = (f: ReportFormat) => (f === 'Xlsx' ? 'Excel (XLSX)' : f.toUpperCase());

async function downloadExport(id: string) {
  const { blob, fileName } = await reportsApi.downloadExport(id);
  saveBlob(blob, fileName);
}

/**
 * Polls GET /reports/exports/{id} while the export is Queued / Running, then
 * fetches a fresh signed link and downloads the file once it is Ready.
 */
function ExportTracker({ item, onDismiss }: { item: TrackedExport; onDismiss: () => void }) {
  const { t } = useTranslation();
  const { notify } = useToast();
  const qc = useQueryClient();
  const q = useQuery({
    queryKey: reportKeys.exportOne(item.id),
    queryFn: () => reportsApi.getExport(item.id),
    refetchInterval: (query) => {
      if (query.state.status === 'error') return false;
      const s = query.state.data?.status;
      return !s || s === 'Queued' || s === 'Running' ? EXPORT_POLL_MS : false;
    },
  });
  const status = q.data?.status;
  const done = status === 'Ready' || status === 'Failed' || status === 'Expired';
  const downloaded = useRef(false);
  const [downloading, setDownloading] = useState(false);

  const download = async () => {
    setDownloading(true);
    try {
      await downloadExport(item.id);
    } catch (e) {
      notify(apiErrorMessage(e, t, ERROR_CODES), 'error');
    } finally {
      setDownloading(false);
    }
  };

  useEffect(() => {
    if (!done) return;
    // Refresh the exports list (not this export's own query) once the export settles.
    void qc.invalidateQueries({ queryKey: ['reports', 'exports'], predicate: (query) => query.queryKey[2] !== 'one' });
    if (status === 'Ready' && !downloaded.current) {
      downloaded.current = true;
      void download();
    }
  }, [done, status]); // eslint-disable-line react-hooks/exhaustive-deps

  const format = formatLabel(item.format);
  const dismiss = (
    <IconButton size="small" aria-label={t('reportsExtra.exportTrack.dismiss')} onClick={onDismiss}>
      <CloseRounded fontSize="small" />
    </IconButton>
  );

  if (q.isError) {
    return (
      <Alert severity="error" action={dismiss}>
        {apiErrorMessage(q.error, t, ERROR_CODES)}
      </Alert>
    );
  }
  if (status === 'Ready') {
    return (
      <Alert
        severity="success"
        action={
          <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center' }}>
            <Button size="small" color="inherit" startIcon={<FileDownloadOutlined />} disabled={downloading} onClick={() => void download()}>
              {t('reportsExtra.exportTrack.downloadAgain')}
            </Button>
            {dismiss}
          </Stack>
        }
      >
        {t('reportsExtra.exportTrack.ready', { format })}
      </Alert>
    );
  }
  if (status === 'Failed') {
    return (
      <Alert severity="error" action={dismiss}>
        {q.data?.failureCode
          ? t('reportsExtra.exportTrack.failedCode', { format, code: q.data.failureCode })
          : t('reportsExtra.exportTrack.failed', { format })}
      </Alert>
    );
  }
  if (status === 'Expired') {
    return (
      <Alert severity="warning" action={dismiss}>
        {t('reportsExtra.exportTrack.expired', { format })}
      </Alert>
    );
  }
  // A retryable failure puts the export back to Queued with its failure code set.
  const retrying = status === 'Queued' && Boolean(q.data?.failureCode);
  return (
    <Alert
      severity="info"
      icon={<CircularProgress size={18} aria-label={t('reportsExtra.exportTrack.progress')} />}
      action={dismiss}
      role="status"
    >
      {t(retrying ? 'reportsExtra.exportTrack.retrying' : 'reportsExtra.exportTrack.preparing', { format })}
    </Alert>
  );
}

function SaveButton({
  reportKey,
  query,
  disabled,
  canShare,
  onSaved,
}: {
  reportKey: string;
  query: ReportQueryInput;
  disabled?: boolean;
  canShare: boolean;
  onSaved: (s: SavedReportResponse) => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [name, setName] = useState('');
  const [roles, setRoles] = useState<string[]>([]);
  const save = useApiMutation({
    mutationFn: () => reportsApi.saveReport({ reportKey, name: name.trim(), query, sharedWithRoles: canShare ? roles : [] }),
    invalidate: [['reports', 'saved']],
    success: 'reports2.saved',
    errorCodes: ERROR_CODES,
    onSuccess: (s) => {
      setOpen(false);
      setName('');
      setRoles([]);
      onSaved(s);
    },
  });
  return (
    <>
      <Button variant="outlined" startIcon={<BookmarkAddOutlined />} disabled={disabled} onClick={() => setOpen(true)}>
        {t('reports2.save')}
      </Button>
      <Dialog open={open} onClose={() => !save.isPending && setOpen(false)} fullWidth maxWidth="xs">
        <FormDialogHeader title={t('reports2.save')} onClose={() => !save.isPending && setOpen(false)} />
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField
              label={t('reports2.saveName')}
              name="reportName"
              autoComplete="off"
              value={name}
              required
              onChange={(e) => setName(e.target.value)}
              slotProps={{ htmlInput: { maxLength: 120, dir: 'auto' } }}
            />
            {canShare && (
              <MultiSelect
                label={t('reports2.shareWith')}
                options={SHARE_ROLES.map((r) => ({ key: r, label: t(`tenantAdmin.roles.${r}`, { defaultValue: r }) }))}
                value={roles}
                onChange={setRoles}
              />
            )}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button variant="outlined" onClick={() => setOpen(false)} disabled={save.isPending}>
            {t('common.cancel')}
          </Button>
          <Button variant="contained" disabled={!name.trim() || save.isPending} onClick={() => save.mutate()}>
            {t('reports2.save')}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}

/** PUT /reports/saved/{id} with a new name / sharing; the stored query is sent back unchanged. */
function SavedMetaDialog({
  saved,
  canShare,
  onClose,
  onChanged,
}: {
  saved: SavedReportResponse;
  canShare: boolean;
  onClose: () => void;
  onChanged: (s: SavedReportResponse) => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(saved.name);
  const [roles, setRoles] = useState<string[]>(saved.sharedWithRoles);
  const update = useApiMutation({
    mutationFn: () =>
      reportsApi.updateSaved(saved.id, {
        reportKey: saved.reportKey,
        name: name.trim(),
        query: saved.query,
        sharedWithRoles: canShare ? roles : [],
      }),
    invalidate: [['reports', 'saved']],
    success: 'reportsExtra.saved.renamed',
    errorCodes: ERROR_CODES,
    onSuccess: (s) => {
      onChanged(s);
      onClose();
    },
  });
  return (
    <Dialog open onClose={() => !update.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('reportsExtra.saved.renameTitle')} onClose={() => !update.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField
            label={t('reports2.saveName')}
            value={name}
            required
            onChange={(e) => setName(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 120, dir: 'auto' } }}
          />
          {canShare && (
            <MultiSelect
              label={t('reports2.shareWith')}
              options={SHARE_ROLES.map((r) => ({ key: r, label: t(`tenantAdmin.roles.${r}`, { defaultValue: r }) }))}
              value={roles}
              onChange={setRoles}
            />
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={update.isPending}>
          {t('common.cancel')}
        </Button>
        <Button variant="contained" disabled={!name.trim() || update.isPending} onClick={() => update.mutate()}>
          {t('common.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** The saved report currently open in the workbench: update it with the current options, rename it or close it. */
function SavedReportBar({
  saved,
  query,
  disabled,
  canShare,
  onChanged,
  onClose,
}: {
  saved: SavedReportResponse;
  query: ReportQueryInput;
  disabled: boolean;
  canShare: boolean;
  onChanged: (s: SavedReportResponse) => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const [confirming, setConfirming] = useState(false);
  const [renaming, setRenaming] = useState(false);
  const update = useApiMutation({
    mutationFn: () =>
      reportsApi.updateSaved(saved.id, {
        reportKey: saved.reportKey,
        name: saved.name,
        query,
        sharedWithRoles: canShare ? saved.sharedWithRoles : [],
      }),
    invalidate: [['reports', 'saved']],
    success: 'reportsExtra.saved.updated',
    errorCodes: ERROR_CODES,
    onSuccess: (s) => {
      setConfirming(false);
      onChanged(s);
    },
  });
  return (
    <Box sx={{ border: 1, borderColor: 'surface.primaryLine', bgcolor: 'action.selected', borderRadius: tokens.radius, px: 1.5, py: 1 }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' } }}>
        <Typography dir="auto" sx={{ fontSize: 13.5, fontWeight: 600, flexGrow: 1, minWidth: 0, overflowWrap: 'anywhere' }}>
          {t('reportsExtra.saved.current', { name: saved.name })}
        </Typography>
        {saved.isOwner ? (
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', alignItems: 'center' }}>
            <Button size="small" variant="outlined" startIcon={<SaveOutlined />} disabled={disabled || update.isPending} onClick={() => setConfirming(true)}>
              {t('reportsExtra.saved.update')}
            </Button>
            <Button size="small" startIcon={<DriveFileRenameOutlineOutlined />} onClick={() => setRenaming(true)}>
              {t('reportsExtra.saved.rename')}
            </Button>
            <Tooltip title={t('reportsExtra.saved.close')}>
              <IconButton size="small" aria-label={t('reportsExtra.saved.close')} onClick={onClose}>
                <CloseRounded fontSize="small" />
              </IconButton>
            </Tooltip>
          </Stack>
        ) : (
          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
            <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
              {t('reportsExtra.saved.sharedWithYou')}
            </Typography>
            <Tooltip title={t('reportsExtra.saved.close')}>
              <IconButton size="small" aria-label={t('reportsExtra.saved.close')} onClick={onClose}>
                <CloseRounded fontSize="small" />
              </IconButton>
            </Tooltip>
          </Stack>
        )}
      </Stack>
      <ConfirmDialog
        open={confirming}
        title={t('reportsExtra.saved.update')}
        message={t('reportsExtra.saved.updateHint', { name: saved.name })}
        confirmLabel={t('reportsExtra.saved.update')}
        loading={update.isPending}
        onConfirm={() => update.mutate()}
        onClose={() => !update.isPending && setConfirming(false)}
      />
      {renaming && <SavedMetaDialog saved={saved} canShare={canShare} onClose={() => setRenaming(false)} onChanged={onChanged} />}
    </Box>
  );
}

const EXPORT_TONE: Record<string, StatusTone> = {
  Queued: 'info',
  Running: 'info',
  Ready: 'success',
  Failed: 'error',
  Expired: 'neutral',
};
const EXPORT_SHAPE: Record<string, IndicatorShape> = {
  Queued: 'ring',
  Running: 'dot',
  Ready: 'dot',
  Failed: 'square',
  Expired: 'ring',
};

function ExportsList() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const [page, setPage] = useState(1);
  const exportsQuery = useQuery({
    queryKey: reportKeys.exports(page),
    queryFn: () => reportsApi.listExports(page),
    refetchInterval: (q) =>
      (q.state.data?.items ?? []).some((e) => e.status === 'Queued' || e.status === 'Running') ? 5000 : false,
  });
  const [downloading, setDownloading] = useState<string | null>(null);
  const download = async (row: ReportExportResponse) => {
    setDownloading(row.id);
    try {
      await downloadExport(row.id);
    } catch (e) {
      notify(apiErrorMessage(e, t, ERROR_CODES), 'error');
    } finally {
      setDownloading(null);
    }
  };
  const columns: Column<ReportExportResponse>[] = [
    { id: 'report', header: t('reports2.exportColumns.report'), render: (r) => <Box component="span" dir="ltr" sx={{ ...numericSx, unicodeBidi: 'isolate' }}>{r.reportKey}</Box> },
    { id: 'format', header: t('reports2.exportColumns.format'), nowrap: true, render: (r) => formatLabel(r.format) },
    {
      id: 'status',
      header: t('reports2.exportColumns.status'),
      render: (r) => (
        <Tooltip title={r.failureCode ?? ''}>
          <span>
            <StatusBadge
              tone={EXPORT_TONE[r.status] ?? 'neutral'}
              indicator={EXPORT_SHAPE[r.status] ?? 'ring'}
              label={t(`reports2.exportStatus.${r.status}`, { defaultValue: r.status })}
            />
          </span>
        </Tooltip>
      ),
    },
    { id: 'rows', header: t('reports2.exportColumns.rows'), numeric: true, render: (r) => r.rowCount ?? '—' },
    { id: 'created', header: t('reports2.exportColumns.created'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.createdAtUtc, language)}</Box> },
    { id: 'expires', header: t('reports2.exportColumns.expires'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.expiresAtUtc, language)}</Box> },
    {
      id: 'actions',
      header: t('uiBilling.actions'),
      align: 'end',
      render: (r) =>
        r.status === 'Ready' ? (
          <Button
            size="small"
            startIcon={<FileDownloadOutlined />}
            disabled={downloading === r.id}
            aria-label={t('uiBilling.reports.downloadExport', { format: formatLabel(r.format), report: r.reportKey })}
            onClick={() => void download(r)}
          >
            {t('reports2.download')}
          </Button>
        ) : null,
    },
  ];
  return (
    <Stack spacing={1}>
      <DataTable
        columns={columns}
        rows={exportsQuery.data?.items ?? undefined}
        getRowId={(r) => r.id}
        loading={exportsQuery.isPending}
        error={exportsQuery.isError}
        onRetry={() => void exportsQuery.refetch()}
        emptyTitle={t('reports2.noExports')}
        emptyDescription={t('uiBilling.reports.noExportsHint')}
        caption={t('reports2.exportsTitle')}
        footer={
          exportsQuery.data && exportsQuery.data.totalPages > 1 ? (
            <Pager pageNumber={exportsQuery.data.pageNumber} totalPages={exportsQuery.data.totalPages} totalCount={exportsQuery.data.totalCount} onChange={setPage} />
          ) : undefined
        }
      />
    </Stack>
  );
}

function SavedReports({
  reports,
  canShare,
  onLoad,
  onChanged,
  onDeleted,
}: {
  reports: ReportDefinitionResponse[];
  canShare: boolean;
  onLoad: (s: SavedReportResponse) => void;
  onChanged: (s: SavedReportResponse) => void;
  onDeleted: (id: string) => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const qc = useQueryClient();
  const [page, setPage] = useState(1);
  const saved = useQuery({ queryKey: reportKeys.saved(page), queryFn: () => reportsApi.listSaved(page), placeholderData: keepPreviousData });
  const [toDelete, setToDelete] = useState<SavedReportResponse | null>(null);
  const [renaming, setRenaming] = useState<SavedReportResponse | null>(null);
  const [opening, setOpening] = useState<string | null>(null);
  const del = useApiMutation({
    mutationFn: (id: string) => reportsApi.deleteSaved(id),
    // Deleting a saved report also deletes its schedules.
    invalidate: [['reports', 'saved'], ['reports', 'schedules']],
    success: 'reports2.deleted',
    errorCodes: ERROR_CODES,
    onSuccess: (_, id) => {
      setToDelete(null);
      onDeleted(id);
    },
  });
  const titleOf = useMemo(() => new Map(reports.map((r) => [r.key, r.title])), [reports]);

  // GET /reports/saved/{id}: open the current stored version, not the list's copy.
  const open = async (r: SavedReportResponse) => {
    setOpening(r.id);
    try {
      const fresh = await qc.fetchQuery({ queryKey: reportKeys.savedOne(r.id), queryFn: () => reportsApi.getSaved(r.id), staleTime: 0 });
      onLoad(fresh);
    } catch (e) {
      notify(apiErrorMessage(e, t, ERROR_CODES), 'error');
    } finally {
      setOpening(null);
    }
  };

  const columns: Column<SavedReportResponse>[] = [
    { id: 'name', header: t('reports2.savedColumns.name'), render: (r) => <Box component="span" dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{r.name}</Box> },
    { id: 'report', header: t('reports2.savedColumns.report'), render: (r) => titleOf.get(r.reportKey) ?? <span dir="ltr">{r.reportKey}</span> },
    {
      id: 'shared',
      header: t('reports2.savedColumns.shared'),
      render: (r) => (r.sharedWithRoles.length ? r.sharedWithRoles.map((x) => t(`tenantAdmin.roles.${x}`, { defaultValue: x })).join(language === 'ar' ? '، ' : ', ') : '—'),
    },
    { id: 'updated', header: t('reports2.savedColumns.updated'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.updatedAtUtc, language)}</Box> },
    {
      id: 'actions',
      header: t('uiBilling.actions'),
      align: 'end',
      render: (r) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end', alignItems: 'center' }}>
          <Button size="small" variant="outlined" disabled={!titleOf.has(r.reportKey) || opening === r.id} aria-label={t('uiBilling.reports.openSaved', { name: r.name })} onClick={() => void open(r)}>
            {t('reportsExtra.saved.open')}
          </Button>
          {r.isOwner && (
            <>
              <Tooltip title={t('reportsExtra.saved.rename')}>
                <IconButton size="small" aria-label={t('reportsExtra.saved.rename')} onClick={() => setRenaming(r)}>
                  <DriveFileRenameOutlineOutlined fontSize="small" />
                </IconButton>
              </Tooltip>
              <Tooltip title={t('reports2.deleteSaved')}>
                <IconButton size="small" color="error" aria-label={t('reports2.deleteSaved')} onClick={() => setToDelete(r)}>
                  <DeleteOutline fontSize="small" />
                </IconButton>
              </Tooltip>
            </>
          )}
        </Stack>
      ),
    },
  ];
  return (
    <Stack spacing={1}>
      <DataTable
        columns={columns}
        rows={saved.data?.items ?? undefined}
        getRowId={(r) => r.id}
        loading={saved.isPending}
        fetching={saved.isFetching}
        error={saved.isError}
        onRetry={() => void saved.refetch()}
        emptyTitle={t('reports2.noSaved')}
        emptyDescription={t('uiBilling.reports.noSavedHint')}
        caption={t('reports2.savedTitle')}
        footer={
          saved.data && saved.data.totalPages > 1 ? (
            <Pager pageNumber={saved.data.pageNumber} totalPages={saved.data.totalPages} totalCount={saved.data.totalCount} onChange={setPage} />
          ) : undefined
        }
      />
      <ConfirmDialog
        open={toDelete !== null}
        title={t('reports2.deleteSaved')}
        message={t('reports2.deleteConfirm', { name: toDelete?.name ?? '' })}
        confirmLabel={t('reports2.deleteSaved')}
        destructive
        loading={del.isPending}
        onConfirm={() => toDelete && del.mutate(toDelete.id)}
        onClose={() => !del.isPending && setToDelete(null)}
      />
      {renaming && <SavedMetaDialog saved={renaming} canShare={canShare} onClose={() => setRenaming(null)} onChanged={onChanged} />}
    </Stack>
  );
}

/* ------------------------------------------------------------------ schedules */

interface RecipientOption {
  id: string;
  label: string;
  role?: string;
}

/**
 * Colleagues the caller can list as schedule recipients (`ValidateScheduleAsync`: active users of the caller's
 * tenant — or, for a SuperAdmin, of no tenant — whose role may run the report):
 * - TenantAdmin: every active Doctor / Reception user of the tenant (GET /tenant/staff is TenantAdmin-only and
 *   lists Doctor, Reception and Nurse). Nurses are left out: no report definition has a Nurse role scope, so the
 *   backend refuses them (REPORT_RECIPIENT_NOT_ALLOWED).
 * - SuperAdmin: the other active SuperAdmins (GET /admin/superadmins, SuperAdmin policy).
 * Nobody else can list users, so other roles schedule for themselves.
 */
async function loadRecipientColleagues(role: string | null): Promise<RecipientOption[]> {
  const out: RecipientOption[] = [];
  for (let pageNumber = 1; pageNumber <= 20; pageNumber++) {
    if (role === 'TenantAdmin') {
      const page = await tenantStaffApi.listTenantStaff({ pageNumber, pageSize: 50, isActive: true });
      for (const u of page.items ?? []) if (u.role !== 'Nurse') out.push({ id: u.id, label: u.fullName, role: u.role });
      if (pageNumber >= page.totalPages) break;
    } else if (role === 'SuperAdmin') {
      const page = await adminSuperadminApi.listSuperadmins({ pageNumber, pageSize: 50 });
      for (const u of page.items ?? []) {
        if (u.isActive && u.tenantId === null) out.push({ id: u.id, label: u.fullName ?? u.email ?? u.id, role: u.role });
      }
      if (pageNumber >= page.totalPages) break;
    } else {
      break;
    }
  }
  return out;
}

/** Every saved report visible to the caller (the list endpoint's maximum page is 100), to name and pick schedule targets. */
async function loadAllSaved(): Promise<SavedReportResponse[]> {
  const out: SavedReportResponse[] = [];
  for (let pageNumber = 1; pageNumber <= 20; pageNumber++) {
    const page = await reportsApi.listSaved(pageNumber, 100);
    out.push(...(page.items ?? []));
    if (pageNumber >= page.totalPages) break;
  }
  return out;
}

function SchedulesPanel({ timeZone }: { timeZone: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<ReportScheduleResponse | 'new' | null>(null);
  const [toDelete, setToDelete] = useState<ReportScheduleResponse | null>(null);
  const schedules = useQuery({
    queryKey: reportKeys.schedules(page),
    queryFn: () => reportsApi.listSchedules(page),
    placeholderData: keepPreviousData,
  });
  const saved = useQuery({ queryKey: reportKeys.savedForSchedules, queryFn: loadAllSaved });
  const savedById = useMemo(() => new Map((saved.data ?? []).map((s) => [s.id, s])), [saved.data]);
  const ownSaved = useMemo(() => (saved.data ?? []).filter((s) => s.isOwner), [saved.data]);
  const schedulable = ownSaved.filter((s) => s.query.relativePeriod);

  const del = useApiMutation({
    mutationFn: (id: string) => reportsApi.deleteSchedule(id),
    invalidate: [['reports', 'schedules']],
    success: 'reportsExtra.schedules.deleted',
    errorCodes: ERROR_CODES,
    onSuccess: () => setToDelete(null),
  });

  const nameOf = (s: ReportScheduleResponse) =>
    savedById.get(s.savedReportId)?.name ?? (saved.data ? t('reportsExtra.schedules.unknownReport') : '—');
  const whenOf = (s: ReportScheduleResponse) =>
    t(`reportsExtra.schedules.when.${s.frequency}`, {
      time: s.localTime,
      day: s.frequency === 'Weekly' ? t(`reportsExtra.schedules.days.${s.dayOfWeek ?? 0}`) : (s.dayOfMonth ?? ''),
    });
  const statusOf = (s: ReportScheduleResponse) => {
    if (s.isActive) return <StatusBadge tone="success" indicator="dot" label={t('reportsExtra.schedules.active')} />;
    if (s.deactivationReason) {
      return (
        <Tooltip title={t(`reportsExtra.schedules.reasons.${s.deactivationReason}`, { defaultValue: s.deactivationReason })}>
          <span>
            <StatusBadge tone="error" indicator="square" label={t('reportsExtra.schedules.stopped')} />
          </span>
        </Tooltip>
      );
    }
    return <StatusBadge tone="neutral" indicator="ring" label={t('reportsExtra.schedules.paused')} />;
  };

  const columns: Column<ReportScheduleResponse>[] = [
    { id: 'report', header: t('reportsExtra.schedules.columns.report'), render: (s) => <span dir="auto">{nameOf(s)}</span> },
    {
      id: 'when',
      header: t('reportsExtra.schedules.columns.when'),
      render: (s) => (
        <Stack spacing={0}>
          <span>{whenOf(s)}</span>
          <Box component="span" dir="ltr" sx={{ ...numericSx, fontSize: 12, color: 'text.secondary', textAlign: 'start' }}>
            {s.timeZone}
          </Box>
        </Stack>
      ),
    },
    { id: 'format', header: t('reportsExtra.schedules.columns.format'), render: (s) => formatLabel(s.format) },
    {
      id: 'recipients',
      header: t('reportsExtra.schedules.columns.recipients'),
      numeric: true,
      render: (s) => s.recipientUserIds.length,
    },
    { id: 'next', header: t('reportsExtra.schedules.columns.next'), nowrap: true, render: (s) => <Box component="span" sx={numericSx}>{formatDateTime(s.nextRunAtUtc, language)}</Box> },
    {
      id: 'last',
      header: t('reportsExtra.schedules.columns.last'),
      nowrap: true,
      render: (s) => (s.lastRunAtUtc ? <Box component="span" sx={numericSx}>{formatDateTime(s.lastRunAtUtc, language)}</Box> : t('reportsExtra.schedules.never')),
    },
    { id: 'status', header: t('reportsExtra.schedules.columns.status'), render: statusOf },
    {
      id: 'actions',
      header: t('uiBilling.actions'),
      align: 'end',
      render: (s) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Tooltip title={t('reportsExtra.schedules.editAction')}>
            <IconButton size="small" aria-label={t('reportsExtra.schedules.editAction')} onClick={() => setEditing(s)}>
              <EditOutlined fontSize="small" />
            </IconButton>
          </Tooltip>
          <Tooltip title={t('reportsExtra.schedules.deleteAction')}>
            <IconButton size="small" color="error" aria-label={t('reportsExtra.schedules.deleteAction')} onClick={() => setToDelete(s)}>
              <DeleteOutline fontSize="small" />
            </IconButton>
          </Tooltip>
        </Stack>
      ),
    },
  ];

  return (
    <Stack spacing={1.5}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} sx={{ alignItems: { sm: 'center' }, justifyContent: 'space-between' }}>
        <Typography sx={{ fontSize: 13.5, color: 'text.secondary' }}>
          {saved.data && schedulable.length === 0 ? t('reportsExtra.schedules.noOwnSaved') : t('reportsExtra.schedules.needsRelative')}
        </Typography>
        <Button
          variant="contained"
          size="small"
          startIcon={<AddRounded />}
          disabled={!saved.data || schedulable.length === 0}
          onClick={() => setEditing('new')}
          sx={{ flexShrink: 0 }}
        >
          {t('reportsExtra.schedules.add')}
        </Button>
      </Stack>
      {saved.isError && (
        <Alert
          severity="warning"
          action={
            <Button color="inherit" size="small" onClick={() => void saved.refetch()}>
              {t('common.retry')}
            </Button>
          }
        >
          {t('reportsExtra.schedules.savedLoadFailed')} {apiErrorMessage(saved.error, t, ERROR_CODES)}
        </Alert>
      )}
      <DataTable
        columns={columns}
        rows={schedules.data?.items ?? undefined}
        getRowId={(s) => s.id}
        loading={schedules.isPending}
        fetching={schedules.isFetching}
        error={schedules.isError}
        onRetry={() => void schedules.refetch()}
        emptyTitle={t('reportsExtra.schedules.empty')}
        emptyDescription={t('uiBilling.reports.noSchedulesHint')}
        caption={t('reportsExtra.schedules.title')}
        footer={
          schedules.data && schedules.data.totalPages > 1 ? (
            <Pager
              pageNumber={schedules.data.pageNumber}
              totalPages={schedules.data.totalPages}
              totalCount={schedules.data.totalCount}
              onChange={setPage}
            />
          ) : undefined
        }
      />
      <ConfirmDialog
        open={toDelete !== null}
        title={t('reportsExtra.schedules.deleteTitle')}
        message={t('reportsExtra.schedules.deleteConfirm', { name: toDelete ? nameOf(toDelete) : '' })}
        confirmLabel={t('reportsExtra.schedules.deleteAction')}
        destructive
        loading={del.isPending}
        onConfirm={() => toDelete && del.mutate(toDelete.id)}
        onClose={() => !del.isPending && setToDelete(null)}
      />
      {editing && (
        <ScheduleDialog
          schedule={editing === 'new' ? null : editing}
          ownSaved={ownSaved}
          savedName={editing === 'new' ? '' : nameOf(editing)}
          timeZone={editing === 'new' ? timeZone : editing.timeZone}
          onClose={() => setEditing(null)}
        />
      )}
    </Stack>
  );
}

function ScheduleDialog({
  schedule,
  ownSaved,
  savedName,
  timeZone,
  onClose,
}: {
  schedule: ReportScheduleResponse | null;
  ownSaved: SavedReportResponse[];
  savedName: string;
  timeZone: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const { role, profile } = useAccess();
  const isEdit = schedule !== null;
  const [savedReportId, setSavedReportId] = useState(schedule?.savedReportId ?? '');
  const [frequency, setFrequency] = useState<ReportFrequency>(schedule?.frequency ?? 'Daily');
  const [localTime, setLocalTime] = useState(schedule?.localTime ?? '08:00');
  const [dayOfWeek, setDayOfWeek] = useState<number>(schedule?.dayOfWeek ?? 0);
  const [dayOfMonth, setDayOfMonth] = useState<string>(String(schedule?.dayOfMonth ?? 1));
  const [format, setFormat] = useState<ReportFormat>(schedule?.format ?? 'Xlsx');
  const [recipients, setRecipients] = useState<string[]>(schedule?.recipientUserIds ?? (profile ? [profile.userId] : []));
  const [isActive, setIsActive] = useState(schedule?.isActive ?? true);

  // Only a TenantAdmin (GET /tenant/staff) or a SuperAdmin (GET /admin/superadmins) can list colleagues;
  // everyone else schedules for themselves.
  const canPickStaff = role === 'TenantAdmin' || role === 'SuperAdmin';
  const staff = useQuery({
    queryKey: [...reportKeys.scheduleRecipients, role],
    queryFn: () => loadRecipientColleagues(role),
    enabled: canPickStaff,
    staleTime: 5 * 60_000,
  });

  const options = useMemo<RecipientOption[]>(() => {
    const list: RecipientOption[] = [];
    if (profile) list.push({ id: profile.userId, label: t('reportsExtra.schedules.me', { name: profile.fullName }) });
    for (const u of staff.data ?? []) {
      if (u.id !== profile?.userId) list.push(u);
    }
    // Recipients already on the schedule that are not listable here stay selectable by id.
    for (const id of schedule?.recipientUserIds ?? []) {
      if (!list.some((o) => o.id === id)) list.push({ id, label: id });
    }
    return list;
  }, [profile, staff.data, schedule, t]);
  const optionById = useMemo(() => new Map(options.map((o) => [o.id, o])), [options]);

  const dom = Number(dayOfMonth);
  const domValid = Number.isInteger(dom) && dom >= 1 && dom <= 28;
  const timeValid = LOCAL_TIME.test(localTime);
  const recipientsValid = recipients.length >= 1 && recipients.length <= MAX_RECIPIENTS;
  const valid = Boolean(savedReportId) && timeValid && recipientsValid && (frequency !== 'Monthly' || domValid);

  const body = (): ReportScheduleRequest => ({
    savedReportId,
    frequency,
    localTime,
    format,
    recipientUserIds: recipients,
    dayOfWeek: frequency === 'Weekly' ? dayOfWeek : null,
    dayOfMonth: frequency === 'Monthly' ? dom : null,
    isActive: isEdit ? isActive : null,
  });

  const save = useApiMutation({
    mutationFn: () => (schedule ? reportsApi.updateSchedule(schedule.id, body()) : reportsApi.createSchedule(body())),
    invalidate: [['reports', 'schedules']],
    success: isEdit ? 'reportsExtra.schedules.updated' : 'reportsExtra.schedules.created',
    errorCodes: ERROR_CODES,
    onSuccess: onClose,
  });

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={isEdit ? t('reportsExtra.schedules.edit') : t('reportsExtra.schedules.add')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {isEdit ? (
            <TextField
              label={t('reportsExtra.schedules.savedReport')}
              value={savedName}
              disabled
              helperText={t('reportsExtra.schedules.savedReportLocked')}
              slotProps={{ htmlInput: { dir: 'auto' } }}
            />
          ) : (
            <TextField
              select
              required
              label={t('reportsExtra.schedules.savedReport')}
              value={savedReportId}
              onChange={(e) => setSavedReportId(e.target.value)}
              helperText={t('reportsExtra.schedules.needsRelative')}
            >
              {ownSaved.map((s) => (
                <MenuItem key={s.id} value={s.id} disabled={!s.query.relativePeriod}>
                  <ListItemText
                    primary={<span dir="auto">{s.name}</span>}
                    secondary={s.query.relativePeriod ? t(`reports2.periods.${s.query.relativePeriod}`) : t('reports2.custom')}
                  />
                </MenuItem>
              ))}
            </TextField>
          )}
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 6 }}>
              <TextField
                select
                fullWidth
                label={t('reportsExtra.schedules.frequency')}
                value={frequency}
                onChange={(e) => setFrequency(e.target.value as ReportFrequency)}
              >
                {FREQUENCIES.map((f) => (
                  <MenuItem key={f} value={f}>
                    {t(`reportsExtra.schedules.frequencies.${f}`)}
                  </MenuItem>
                ))}
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, sm: 6 }}>
              <TextField
                fullWidth
                required
                type="time"
                label={t('reportsExtra.schedules.time')}
                value={localTime}
                error={!timeValid}
                onChange={(e) => setLocalTime(e.target.value.slice(0, 5))}
                helperText={t('reportsExtra.schedules.timeHint', { tz: timeZone })}
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { step: 60, dir: 'ltr' } }}
              />
            </Grid>
            {frequency === 'Weekly' && (
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  select
                  fullWidth
                  label={t('reportsExtra.schedules.dayOfWeek')}
                  value={dayOfWeek}
                  onChange={(e) => setDayOfWeek(Number(e.target.value))}
                >
                  {[0, 1, 2, 3, 4, 5, 6].map((d) => (
                    <MenuItem key={d} value={d}>
                      {t(`reportsExtra.schedules.days.${d}`)}
                    </MenuItem>
                  ))}
                </TextField>
              </Grid>
            )}
            {frequency === 'Monthly' && (
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  required
                  type="number"
                  label={t('reportsExtra.schedules.dayOfMonth')}
                  value={dayOfMonth}
                  error={!domValid}
                  helperText={t('reportsExtra.schedules.dayOfMonthHint')}
                  onChange={(e) => setDayOfMonth(e.target.value)}
                  slotProps={{ htmlInput: { min: 1, max: 28, step: 1, dir: 'ltr', inputMode: 'numeric' } }}
                />
              </Grid>
            )}
            <Grid size={{ xs: 12, sm: 6 }}>
              <TextField
                select
                fullWidth
                label={t('reportsExtra.schedules.format')}
                value={format}
                onChange={(e) => setFormat(e.target.value as ReportFormat)}
                helperText={format === 'Pdf' ? t('reports2.pdfNote') : undefined}
              >
                {FORMATS.map((f) => (
                  <MenuItem key={f} value={f}>
                    {formatLabel(f)}
                  </MenuItem>
                ))}
              </TextField>
            </Grid>
          </Grid>
          <Autocomplete<string, true>
            multiple
            options={options.map((o) => o.id)}
            value={recipients}
            onChange={(_, v) => setRecipients(v.slice(0, MAX_RECIPIENTS))}
            getOptionLabel={(id) => optionById.get(id)?.label ?? id}
            loading={canPickStaff && staff.isFetching}
            filterSelectedOptions
            renderOption={(props, id) => {
              const o = optionById.get(id);
              const { key, ...rest } = props;
              return (
                <li key={key} {...rest}>
                  <ListItemText
                    primary={<span dir="auto">{o?.label ?? id}</span>}
                    secondary={o?.role ? t(`tenantAdmin.roles.${o.role}`, { defaultValue: o.role }) : undefined}
                  />
                </li>
              );
            }}
            renderInput={(params) => (
              <TextField
                {...params}
                required
                label={t('reportsExtra.schedules.recipients')}
                error={!recipientsValid}
                helperText={
                  role === 'TenantAdmin'
                    ? `${t('reportsExtra.schedules.recipientsHint')} ${t('reportsExtra.schedules.recipientsAdminHint')}`
                    : role === 'SuperAdmin'
                      ? `${t('reportsExtra.schedules.recipientsHint')} ${t('reportsExtra.schedules.recipientsSuperAdminHint')}`
                      : `${t('reportsExtra.schedules.recipientsHint')} ${t('reportsExtra.schedules.recipientsSelfHint')}`
                }
                slotProps={{
                  ...params.slotProps,
                  input: {
                    ...params.slotProps.input,
                    endAdornment: (
                      <>
                        {canPickStaff && staff.isFetching ? <CircularProgress size={18} /> : null}
                        {params.slotProps.input.endAdornment}
                      </>
                    ),
                  },
                }}
              />
            )}
          />
          {canPickStaff && staff.isError && <Alert severity="warning">{apiErrorMessage(staff.error, t)}</Alert>}
          {isEdit && (
            <FormControlLabel
              control={<Switch checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />}
              label={t('reportsExtra.schedules.active')}
            />
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>
          {t('common.cancel')}
        </Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>
          {t('common.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
