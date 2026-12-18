import { useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import FileUploadOutlined from '@mui/icons-material/FileUploadOutlined';
import {
  Box,
  Button,
  Typography,
  Skeleton,
  Stack,
  useMediaQuery,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TableSortLabel,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { EmptyState } from './EmptyState';
import { ErrorState } from './ErrorState';
import { numericAlignSx, numericSx } from '@/shared/theme/theme';

export interface Column<T> {
  id: string;
  header: string;
  render: (row: T) => ReactNode;
  align?: 'start' | 'end' | 'center';
  /** Provide to make the column sortable (client-side, over the loaded rows only). */
  sortValue?: (row: T) => string | number;
  width?: number | string;
  /** Keep the cell on one line (dates, times, IDs). */
  nowrap?: boolean;
  /**
   * A numeric column (amounts, counts, readings): tabular figures, aligned
   * to the PHYSICAL right in both RTL and LTR so the ones digits line up.
   * Overrides `align`.
   */
  numeric?: boolean;
}

interface DataTableProps<T> {
  columns: Column<T>[];
  /** Rows for the CURRENT page only — the backend owns paging; sorting and filtering here never reach the server. */
  rows: T[] | undefined;
  getRowId: (row: T) => string;
  loading?: boolean;
  /** A refetch is in flight — the previous rows stay visible, dimmed. */
  fetching?: boolean;
  error?: boolean;
  onRetry?: () => void;
  emptyTitle?: string;
  emptyDescription?: string;
  /** The next step from an empty table (e.g. "Clear filters" or "Add the first …"). */
  emptyAction?: ReactNode;
  caption?: string;
  onRowClick?: (row: T) => void;
  /** Below the md breakpoint, render each row with this instead of a table row (mobile-friendly list). */
  renderCard?: (row: T) => ReactNode;
  /** Pagination controls (or any footer) rendered under the table. */
  footer?: ReactNode;
  defaultSort?: { id: string; dir: 'asc' | 'desc' };
  /** The row shown as selected (tint + 3px inline-start bar), e.g. the one open in a side panel. */
  selectedRowId?: string | null;
  /**
   * Group key per row (e.g. the local date). A full-width group row is
   * inserted whenever the key changes between consecutive rows, so feed
   * rows already ordered by that key.
   */
  groupRows?: (row: T) => string;
  /** Label of a group row; defaults to the key itself. */
  renderGroupLabel?: (key: string, firstRow: T) => ReactNode;
  /**
   * Card header (reference look): the table's title on the start side,
   * then `toolbar` (search, filters) and an Export button on the end side.
   * Without a title the header shows the row count; `title={false}` hides it.
   */
  title?: ReactNode | false;
  toolbar?: ReactNode;
  /** Shows the "Export" button (CSV of the rows on screen). Default true. */
  exportable?: boolean;
}

/** Writes the visible table as a UTF-8 CSV (with BOM, so Excel reads Arabic) and downloads it. */
function exportTableCsv(table: HTMLTableElement | null, name: string) {
  if (!table) return;
  const esc = (v: string) => (/[",\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v);
  const headCells = [...table.querySelectorAll('thead th')];
  const keep = headCells.map((th) => (th.textContent ?? '').trim() !== '');
  const line = (cells: Element[]) => cells.filter((_, i) => keep[i] !== false).map((c) => esc((c.textContent ?? '').replace(/\s+/g, ' ').trim())).join(',');
  const rows = [line(headCells), ...[...table.querySelectorAll('tbody tr')].filter((tr) => tr.children.length === headCells.length).map((tr) => line([...tr.children]))];
  const blob = new Blob(['\uFEFF' + rows.join('\r\n')], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = `${name.replace(/[\\/:*?"<>|]+/g, '-') || 'export'}.csv`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}

/**
 * 'right /* @noflip *\/' — the comment keeps stylis-plugin-rtl from turning
 * it into 'left' in Arabic. CSS-wise it is plain 'right'; the cast only
 * satisfies the TextAlign type.
 */
const NUMERIC_ALIGN = numericAlignSx.textAlign as unknown as 'right';

type Item<T> = { kind: 'group'; key: string; row: T; index: number } | { kind: 'row'; row: T };

/**
 * The list table of the console, in the instrument look: no box around it
 * — a sunk header with top and bottom rules, 42px rows on hairlines, a
 * selected row with tint + inset bar (theme). Client-side sort over the
 * loaded page only, skeleton rows while loading, an honest empty state,
 * and a footer slot for the page's own prev/next pagination. Server-driven
 * paging stays with the page — this table never pretends to search, sort
 * or page on the server.
 *
 *   <DataTable columns={[…, { id: 'amount', header: t('…'), numeric: true, render: (r) => money(r.amount) }]}
 *              rows={q.data?.items} getRowId={(r) => r.id} selectedRowId={openId}
 *              groupRows={(r) => dayKey(r.at)} renderGroupLabel={(k) => formatDay(k)} />
 */
export function DataTable<T>({
  columns,
  rows,
  getRowId,
  loading,
  fetching,
  error,
  onRetry,
  emptyTitle,
  emptyDescription,
  emptyAction,
  caption,
  onRowClick,
  renderCard,
  footer,
  defaultSort,
  selectedRowId,
  groupRows,
  renderGroupLabel,
  title,
  toolbar,
  exportable = true,
}: DataTableProps<T>) {
  const { t } = useTranslation();
  const tableRef = useRef<HTMLTableElement>(null);
  const heading = title === false ? null : (title ?? null);
  const showHeader = title !== false;
  // Literal query (MUI `down('md')` = max-width 899.95px): the theme
  // callback form needs a ThemeProvider, and pages render in tests
  // without one (renderWithProviders has no theme) — the app uses the
  // default MUI breakpoints, so the literal is equivalent.
  const compact = useMediaQuery('(max-width:899.95px)');
  const [sort, setSort] = useState<{ id: string; dir: 'asc' | 'desc' } | null>(defaultSort ?? null);

  const sorted = useMemo(() => {
    if (!rows) return [];
    const col = columns.find((c) => c.id === sort?.id);
    if (!col?.sortValue || !sort) return rows;
    const get = col.sortValue;
    const mult = sort.dir === 'asc' ? 1 : -1;
    return [...rows].sort((a, b) => (get(a) > get(b) ? 1 : get(a) < get(b) ? -1 : 0) * mult);
  }, [rows, columns, sort]);

  const items = useMemo<Item<T>[]>(() => {
    if (!groupRows) return sorted.map((row) => ({ kind: 'row', row }));
    const out: Item<T>[] = [];
    let last: string | undefined;
    sorted.forEach((row, index) => {
      const key = groupRows(row);
      if (key !== last) out.push({ kind: 'group', key, row, index });
      last = key;
      out.push({ kind: 'row', row });
    });
    return out;
  }, [sorted, groupRows]);

  const toggleSort = (id: string) => {
    setSort((prev) => ({ id, dir: prev?.id === id && prev.dir === 'asc' ? 'desc' : 'asc' }));
  };

  if (error) {
    return (
      <Box sx={{ border: '1px solid', borderColor: 'divider', borderRadius: '4px', overflow: 'hidden', bgcolor: 'background.paper', boxShadow: '0 1px 2px rgba(16, 24, 40, 0.04)' }}>
        <ErrorState onRetry={onRetry} minHeight={180} />
      </Box>
    );
  }

  const useCards = Boolean(renderCard) && compact;
  const sortable = columns.filter((c) => c.sortValue);
  const groupLabel = (it: Extract<Item<T>, { kind: 'group' }>) => (renderGroupLabel ? renderGroupLabel(it.key, it.row) : it.key);

  const cellAlign = (c: Column<T>) => ({
    textAlign: c.numeric ? NUMERIC_ALIGN : (c.align ?? 'start'),
    ...(c.numeric ? numericSx : {}),
  });

  const rowKeyDown = (row: T) => (e: KeyboardEvent<HTMLElement>) => {
    // Only the row itself: Enter on a button inside the row stays that button's.
    if (e.target !== e.currentTarget) return;
    if (e.key === 'Enter' || e.key === ' ') {
      e.preventDefault();
      onRowClick?.(row);
    }
  };

  return (
    <Box className="dt-card" sx={{ minWidth: 0, border: '1px solid', borderColor: 'divider', borderRadius: '4px', overflow: 'hidden', bgcolor: 'background.paper', boxShadow: '0 1px 2px rgba(16, 24, 40, 0.04)', opacity: fetching && !loading ? 0.7 : 1, transition: 'opacity .15s', '@media (prefers-reduced-motion: reduce)': { transition: 'none' } }} aria-busy={Boolean(loading || fetching)}>
      {showHeader && (heading || toolbar || (rows && rows.length > 0)) && (
        <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', gap: { xs: 1, sm: 2.5 }, px: 2, py: 1.25, minHeight: 52, borderBottom: '1px solid', borderColor: 'divider' }}>
          {!heading && rows && rows.length > 0 && (
            <Typography component="span" sx={{ ...numericSx, fontSize: 13, fontWeight: 600, color: 'text.secondary' }}>
              {t('uiCommon.rowsShown', { count: rows.length })}
            </Typography>
          )}
          {heading && (
            <Typography component="h2" sx={{ fontSize: 15, fontWeight: 700, color: 'text.primary', display: 'flex', alignItems: 'baseline', gap: 1 }}>
              {heading}
              {rows && rows.length > 0 && (
                <Box component="span" sx={{ ...numericSx, fontSize: 12, fontWeight: 600, color: 'text.secondary', bgcolor: 'surface.line2', px: 0.75, borderRadius: '10px' }}>
                  {rows.length}
                </Box>
              )}
            </Typography>
          )}
          {toolbar && <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, flexWrap: 'wrap', minWidth: 0 }}>{toolbar}</Box>}
          {exportable && !useCards && sorted.length > 0 && (
            <Button
              variant="text"
              size="small"
              startIcon={<FileUploadOutlined />}
              onClick={() => exportTableCsv(tableRef.current, typeof heading === 'string' ? heading : (caption ?? 'export'))}
              sx={{ marginInlineStart: 'auto', fontWeight: 700 }}
            >
              {t('uiCommon.export')}
            </Button>
          )}
        </Box>
      )}
      {useCards ? (
        <Stack role="list" aria-label={caption} sx={{ gap: 0, borderTop: '1px solid', borderBottom: sorted.length ? '1px solid' : 0, borderColor: 'divider' }}>
          {sortable.length > 0 && !loading && (
            <Box sx={{ px: 2, py: 1, bgcolor: 'surface.sunk', borderBottom: '1px solid', borderColor: 'divider', display: 'flex', gap: 1.5, flexWrap: 'wrap' }}>
              {sortable.map((c) => (
                <TableSortLabel
                  key={c.id}
                  active={sort?.id === c.id}
                  direction={sort?.id === c.id ? sort.dir : 'asc'}
                  onClick={() => toggleSort(c.id)}
                  sx={{ fontSize: 12.5 }}
                >
                  {c.header}
                </TableSortLabel>
              ))}
            </Box>
          )}
          {loading && Array.from({ length: 3 }).map((_, i) => <Skeleton key={i} variant="rounded" height={80} sx={{ m: 1.5 }} />)}
          {!loading &&
            items.map((it) =>
              it.kind === 'group' ? (
                <Box
                  key={`g-${it.key}-${it.index}`}
                  role="presentation"
                  sx={{ px: 2, py: '5px', bgcolor: 'surface.sunk', borderBottom: '1px solid', borderColor: 'divider', fontSize: 12.5, fontWeight: 600, color: 'text.secondary' }}
                >
                  {groupLabel(it)}
                </Box>
              ) : (
                <Box
                  key={getRowId(it.row)}
                  role="listitem"
                  aria-current={selectedRowId != null && getRowId(it.row) === selectedRowId ? 'true' : undefined}
                  sx={(theme) => {
                    const selected = selectedRowId != null && getRowId(it.row) === selectedRowId;
                    return {
                      px: 2,
                      py: 1.5,
                      borderBottom: '1px solid',
                      borderColor: 'surface.line2',
                      '&:last-child': { borderBottom: 0 },
                      ...(selected && {
                        bgcolor: 'action.selected',
                        // Inline-start bar; the RTL style cache mirrors the offset.
                        boxShadow: `inset 3px 0 0 ${theme.palette.primary.main}`,
                      }),
                    };
                  }}
                >
                  {renderCard?.(it.row)}
                </Box>
              ),
            )}
        </Stack>
      ) : (
        <TableContainer>
          <Table ref={tableRef} size="medium" aria-label={caption} sx={{ minWidth: 560 }}>
            <TableHead>
              <TableRow>
                {columns.map((c) => {
                  const canSort = Boolean(c.sortValue);
                  return (
                    <TableCell key={c.id} sx={{ width: c.width, whiteSpace: 'nowrap', ...cellAlign(c) }} sortDirection={sort?.id === c.id ? sort.dir : false}>
                      {canSort ? (
                        <TableSortLabel active={sort?.id === c.id} direction={sort?.id === c.id ? sort.dir : 'asc'} onClick={() => toggleSort(c.id)}>
                          {c.header}
                        </TableSortLabel>
                      ) : (
                        c.header
                      )}
                    </TableCell>
                  );
                })}
              </TableRow>
            </TableHead>
            <TableBody>
              {loading &&
                Array.from({ length: 4 }).map((_, i) => (
                  <TableRow key={i}>
                    {columns.map((c) => (
                      <TableCell key={c.id}>
                        <Skeleton />
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
              {!loading &&
                items.map((it) => {
                  if (it.kind === 'group') {
                    return (
                      <TableRow key={`g-${it.key}-${it.index}`}>
                        <TableCell
                          component="th"
                          scope="colgroup"
                          colSpan={columns.length}
                          sx={{
                            height: 28,
                            py: '4px',
                            bgcolor: 'surface.sunk',
                            borderBottom: '1px solid',
                            borderColor: 'divider',
                            fontSize: 12.5,
                            fontWeight: 600,
                            color: 'text.secondary',
                            textAlign: 'start',
                          }}
                        >
                          {groupLabel(it)}
                        </TableCell>
                      </TableRow>
                    );
                  }
                  const row = it.row;
                  const id = getRowId(row);
                  const selected = selectedRowId != null && id === selectedRowId;
                  return (
                    <TableRow
                      key={id}
                      hover={Boolean(onRowClick)}
                      selected={selected}
                      aria-current={selected ? 'true' : undefined}
                      tabIndex={onRowClick ? 0 : undefined}
                      onClick={onRowClick ? () => onRowClick(row) : undefined}
                      onKeyDown={onRowClick ? rowKeyDown(row) : undefined}
                      sx={(theme) => ({
                        cursor: onRowClick ? 'pointer' : 'default',
                        '&:focus-visible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: -2 },
                      })}
                    >
                      {columns.map((c) => (
                        <TableCell key={c.id} sx={{ ...cellAlign(c), whiteSpace: c.nowrap ? 'nowrap' : undefined }}>
                          {c.render(row)}
                        </TableCell>
                      ))}
                    </TableRow>
                  );
                })}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {!loading && sorted.length === 0 && (
        <Box>
          <EmptyState title={emptyTitle ?? t('uiCommon.emptyTitle')} description={emptyDescription} action={emptyAction} minHeight={260} />
        </Box>
      )}
      {footer && <Box sx={{ px: 2, py: 1.25, borderTop: '1px solid', borderColor: 'divider', fontSize: 12.5, color: 'text.secondary' }}>{footer}</Box>}
    </Box>
  );
}
