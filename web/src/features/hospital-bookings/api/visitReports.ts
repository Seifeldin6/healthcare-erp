import { visitsApi } from './visitsApi';
import type { VisitReportItemResponse, VisitReportQuery } from './types';

/** Backend `MaxPageSize` — the visits report clamps anything larger to 100. */
const REPORT_PAGE_SIZE = 100;

/** Reads every page of `GET /reports/visits` for an export or a client summary. */
export async function fetchAllVisitReports(query: VisitReportQuery): Promise<VisitReportItemResponse[]> {
  const rows: VisitReportItemResponse[] = [];
  let pageNumber = 1;
  let totalPages = 1;
  let totalCount = 0;
  do {
    const page = await visitsApi.listVisitReports({ ...query, pageNumber, pageSize: REPORT_PAGE_SIZE });
    rows.push(...(page.items ?? []));
    totalPages = page.totalPages;
    totalCount = page.totalCount;
    pageNumber += 1;
  } while (pageNumber <= totalPages && rows.length < totalCount);
  return rows;
}
