import { apiFetch } from '@/shared/api/client';
import { fetchSignedLink } from '@/shared/api/media';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/**
 * Reports engine (`ReportEndpoints.cs`, policy ReportsRead =
 * SuperAdmin, TenantAdmin, Reception, Doctor — Nurse is refused). The
 * catalog lists only the reports the caller's role may run; scope
 * (tenant / own doctor rows) is injected by the server. Saved-report and
 * schedule writes are legal-gated (`RequireLegalAcceptance`); none of these
 * endpoints is blocked by a module's read-only state.
 */
export type RelativePeriod =
  | 'Today'
  | 'Yesterday'
  | 'Last7Days'
  | 'Last30Days'
  | 'ThisWeek'
  | 'LastWeek'
  | 'ThisMonth'
  | 'LastMonth'
  | 'ThisYear';
export type ReportCompareTo = 'PreviousPeriod' | 'SamePeriodLastYear';
export type ReportFormat = 'Csv' | 'Xlsx' | 'Pdf';
export type ReportExportStatus = 'Queued' | 'Running' | 'Ready' | 'Failed' | 'Expired';

export const REPORT_ROLES: readonly string[] = ['SuperAdmin', 'TenantAdmin', 'Reception', 'Doctor'];

export interface ReportDimensionInfo {
  key: string;
  label: string;
  isTime: boolean;
}
export interface ReportMeasureInfo {
  key: string;
  label: string;
  kind: string;
  additive: boolean;
  definition: string | null;
}
export interface ReportFilterInfo {
  key: string;
  label: string;
  type: 'Guid' | 'Text' | 'Choice';
  choices: string[] | null;
}
export interface ReportDefinitionResponse {
  key: string;
  module: string;
  title: string;
  description: string;
  scope: string;
  privacyClass: string;
  dimensions: ReportDimensionInfo[];
  measures: ReportMeasureInfo[];
  filters: ReportFilterInfo[];
  defaultGroupBy: string[];
  defaultMeasures: string[];
  requiredDimensions: string[];
  maxDimensions: number;
  maxRangeDays: number;
  alignment: string;
  supportsComparison: boolean;
  supportsDrillDown: boolean;
  dateBasis: string;
}
export interface ReportCatalogResponse {
  timeZone: string;
  currency: string;
  minimumGroupSize: number;
  relativePeriods: RelativePeriod[];
  reports: ReportDefinitionResponse[];
}

export interface ReportQueryInput {
  from?: string | null;
  to?: string | null;
  relativePeriod?: RelativePeriod | null;
  filters?: Record<string, string> | null;
  groupBy?: string[] | null;
  measures?: string[] | null;
  compareTo?: ReportCompareTo | null;
  sortBy?: string | null;
  sortDescending?: boolean | null;
}

export interface ReportColumn {
  key: string;
  label: string;
  kind: string;
  definition: string | null;
}
export interface ReportRow {
  keys: (string | null)[];
  labels: (string | null)[];
  values: (number | null)[];
  previousValues: (number | null)[] | null;
}
export interface ReportRunResponse {
  reportKey: string;
  title: string;
  privacyClass: string;
  fromUtc: string;
  toUtc: string;
  timeZone: string;
  compareTo: ReportCompareTo | null;
  compareFromUtc: string | null;
  compareToUtc: string | null;
  dimensions: ReportColumn[];
  measures: ReportColumn[];
  totals: (number | null)[];
  previousTotals: (number | null)[] | null;
  totalsCoverShownGroupsOnly: boolean;
  minimumGroupSize: number | null;
  suppressedGroups: number;
  currency: string;
  generatedAtUtc: string;
  rows: PagedResult<ReportRow>;
}

export interface ReportExportResponse {
  id: string;
  reportKey: string;
  format: ReportFormat;
  status: ReportExportStatus;
  rowCount: number | null;
  sizeBytes: number | null;
  failureCode: string | null;
  scheduleId: string | null;
  createdAtUtc: string;
  completedAtUtc: string | null;
  expiresAtUtc: string;
}
export interface ReportDownloadResponse {
  url: string;
  method: string;
  expiresAtUtc: string;
  fileName: string | null;
  contentType: string | null;
  sizeBytes: number | null;
}

export interface SavedReportResponse {
  id: string;
  reportKey: string;
  name: string;
  query: ReportQueryInput;
  sharedWithRoles: string[];
  ownerUserId: string;
  isOwner: boolean;
  createdAtUtc: string;
  updatedAtUtc: string;
}

/**
 * `DrillDownRequest`: the run's period and filters, the SAME `groupBy` as the
 * run and one key per grouped dimension (`row.keys`, null = "no value").
 * `measures`, `compareTo` and sorting are not accepted. With `groupBy: []`
 * and `groupKeys: []` it lists every record of the period.
 */
export interface ReportDrillDownRequest {
  from?: string | null;
  to?: string | null;
  relativePeriod?: RelativePeriod | null;
  filters?: Record<string, string> | null;
  groupBy: string[];
  groupKeys: (string | null)[];
  pageNumber?: number;
  pageSize?: number;
}
export interface ReportDrillDownColumn {
  key: string;
  label: string;
}
/** Each row is positional, aligned with `columns` (ids/enums/timestamps as strings, numerics as numbers). */
export interface ReportDrillDownResponse {
  reportKey: string;
  fromUtc: string;
  toUtc: string;
  columns: ReportDrillDownColumn[];
  rows: PagedResult<(string | number | boolean | null)[]>;
}

export interface SaveReportRequest {
  reportKey: string;
  name: string;
  query: ReportQueryInput;
  sharedWithRoles: string[];
}

export type ReportFrequency = 'Daily' | 'Weekly' | 'Monthly';

/**
 * `ReportScheduleRequest` (`ReportScheduleRequestValidator`): own saved report
 * with a relativePeriod; `localTime` "HH:mm" in the reporting time zone;
 * 1..20 recipients; `dayOfWeek` 0 (Sunday)..6 only for Weekly; `dayOfMonth`
 * 1..28 only for Monthly; `isActive` is read on PUT only.
 */
export interface ReportScheduleRequest {
  savedReportId: string;
  frequency: ReportFrequency;
  localTime: string;
  format: ReportFormat;
  recipientUserIds: string[];
  dayOfWeek: number | null;
  dayOfMonth: number | null;
  isActive?: boolean | null;
}
export interface ReportScheduleResponse {
  id: string;
  savedReportId: string;
  frequency: ReportFrequency;
  localTime: string;
  timeZone: string;
  dayOfWeek: number | null;
  dayOfMonth: number | null;
  format: ReportFormat;
  recipientUserIds: string[];
  nextRunAtUtc: string;
  lastRunAtUtc: string | null;
  isActive: boolean;
  /** Set by the worker when it stops a schedule: SAVED_REPORT_NOT_FOUND | FORBIDDEN | REPORT_NOT_FOUND. */
  deactivationReason: string | null;
}

export const reportKeys = {
  all: ['reports'] as const,
  catalog: ['reports', 'catalog'] as const,
  run: (key: string, query: ReportQueryInput, page: number) => ['reports', 'run', key, query, page] as const,
  drillDown: (key: string, body: ReportDrillDownRequest) => ['reports', 'drill-down', key, body] as const,
  exports: (page: number) => ['reports', 'exports', page] as const,
  exportOne: (id: string) => ['reports', 'exports', 'one', id] as const,
  saved: (page: number) => ['reports', 'saved', page] as const,
  savedOne: (id: string) => ['reports', 'saved', 'one', id] as const,
  /** Every saved report visible to the caller (read page by page), used to name and pick schedule targets. */
  savedForSchedules: ['reports', 'saved', 'for-schedules'] as const,
  schedules: (page: number) => ['reports', 'schedules', page] as const,
  scheduleRecipients: ['reports', 'schedule-recipients'] as const,
};

export const reportsApi = {
  catalog: () => apiFetch<ReportCatalogResponse>('/reports/catalog'),
  run: (key: string, query: ReportQueryInput, pageNumber = 1, pageSize = 50) =>
    apiFetch<ReportRunResponse>(`/reports/${encodeURIComponent(key)}/run`, {
      method: 'POST',
      body: { ...query, pageNumber, pageSize },
      // A read: replaying a stored response would show stale figures.
      idempotencyKey: false,
    }),
  createExport: (key: string, query: ReportQueryInput, format: ReportFormat) =>
    apiFetch<ReportExportResponse>(`/reports/${encodeURIComponent(key)}/exports`, {
      method: 'POST',
      body: { query, format },
    }),
  listExports: (pageNumber = 1, pageSize = 10) =>
    apiFetch<PagedResult<ReportExportResponse>>('/reports/exports', { query: { pageNumber, pageSize } }),
  /** Status of one of the caller's exports (poll until Ready / Failed / Expired). */
  getExport: (id: string) => apiFetch<ReportExportResponse>(`/reports/exports/${id}`),
  /** Fresh short-lived link, then an anonymous GET of the file. */
  async downloadExport(id: string): Promise<{ blob: Blob; fileName: string }> {
    const link = await apiFetch<ReportDownloadResponse>(`/reports/exports/${id}/download`);
    const blob = await fetchSignedLink(link.url);
    return { blob, fileName: link.fileName ?? `report-${id}` };
  },
  listSaved: (pageNumber = 1, pageSize = 50) =>
    apiFetch<PagedResult<SavedReportResponse>>('/reports/saved', { query: { pageNumber, pageSize } }),
  /** Owned or shared-with-my-role saved report; 404 SAVED_REPORT_NOT_FOUND otherwise. */
  getSaved: (id: string) => apiFetch<SavedReportResponse>(`/reports/saved/${id}`),
  saveReport: (body: SaveReportRequest) => apiFetch<SavedReportResponse>('/reports/saved', { method: 'POST', body }),
  /** Owner only; `reportKey` must stay the stored one (else 400 REPORT_QUERY_INVALID). Replaces name, query and sharing. */
  updateSaved: (id: string, body: SaveReportRequest) =>
    apiFetch<SavedReportResponse>(`/reports/saved/${id}`, { method: 'PUT', body }),
  deleteSaved: (id: string) => apiFetch<void>(`/reports/saved/${id}`, { method: 'DELETE' }),
  drillDown: (key: string, body: ReportDrillDownRequest) =>
    apiFetch<ReportDrillDownResponse>(`/reports/${encodeURIComponent(key)}/drill-down`, {
      method: 'POST',
      body,
      // A read, like run.
      idempotencyKey: false,
    }),
  /** The caller's own schedules, ordered by next run. */
  listSchedules: (pageNumber = 1, pageSize = 20) =>
    apiFetch<PagedResult<ReportScheduleResponse>>('/reports/schedules', { query: { pageNumber, pageSize } }),
  createSchedule: (body: ReportScheduleRequest) =>
    apiFetch<ReportScheduleResponse>('/reports/schedules', { method: 'POST', body: { ...body, isActive: null } }),
  /** Owner only; `savedReportId` must stay the schedule's own. */
  updateSchedule: (id: string, body: ReportScheduleRequest) =>
    apiFetch<ReportScheduleResponse>(`/reports/schedules/${id}`, { method: 'PUT', body }),
  deleteSchedule: (id: string) => apiFetch<void>(`/reports/schedules/${id}`, { method: 'DELETE' }),
};

/** Saves a Blob through a temporary object URL. */
export function saveBlob(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}
