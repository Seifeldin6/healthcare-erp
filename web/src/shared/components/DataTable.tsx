import { useMemo, useState, type ReactNode } from 'react';
import {
  Box,
  Button,
  Paper,
  Skeleton,
  Stack,
  Typography,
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
  caption?: string;
  onRowClick?: (row: T) => void;
  /** Below the md breakpoint, render each row with this instead of a table row (mobile-friendly list). */
  renderCard?: (row: T) => ReactNode;
  /** Pagination controls (or any footer) rendered under the table. */
  footer?: ReactNode;
  defaultSort?: { id: string; dir: 'asc' | 'desc' };
}

/**
 * Old-project table, trimmed for v2: client-side sort over the loaded
 * page only, skeleton rows while loading, an honest empty state, and a
 * footer slot for the page's own prev/next pagination. Server-driven
 * paging stays with the page — this table never pretends to search, sort
 * or page on the server.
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
  caption,
  onRowClick,
  renderCard,
  footer,
  defaultSort,
}: DataTableProps<T>) {
  const { t } = useTranslation();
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

  const toggleSort = (id: string) => {
    setSort((prev) => ({ id, dir: prev?.id === id && prev.dir === 'asc' ? 'desc' : 'asc' }));
  };

  if (error) {
    return (
      <Paper variant="outlined" sx={{ borderRadius: 3 }}>
        <Stack sx={{ alignItems: 'center', textAlign: 'center', gap: 1.5, px: 3, py: 5 }}>
          <Typography color="text.secondary">{t('errors.generic')}</Typography>
          {onRetry && (
            <Button variant="outlined" size="small" onClick={onRetry}>
              {t('common.retry')}
            </Button>
          )}
        </Stack>
      </Paper>
    );
  }

  const useCards = Boolean(renderCard) && compact;
  const sortable = columns.filter((c) => c.sortValue);

  return (
    <Paper variant="outlined" sx={{ borderRadius: 3, overflow: 'hidden', opacity: fetching && !loading ? 0.7 : 1, transition: 'opacity .15s' }} aria-busy={Boolean(loading || fetching)}>
      {useCards ? (
        <Stack role="list" aria-label={caption} sx={{ gap: 0 }}>
          {sortable.length > 0 && !loading && (
            <Box sx={{ px: 2, py: 1, borderBottom: 1, borderColor: 'divider', display: 'flex', gap: 1, flexWrap: 'wrap' }}>
              {sortable.map((c) => (
                <TableSortLabel
                  key={c.id}
                  active={sort?.id === c.id}
                  direction={sort?.id === c.id ? sort.dir : 'asc'}
                  onClick={() => toggleSort(c.id)}
                  sx={{ fontSize: 13, fontWeight: 600 }}
                >
                  {c.header}
                </TableSortLabel>
              ))}
            </Box>
          )}
          {loading && Array.from({ length: 3 }).map((_, i) => <Skeleton key={i} variant="rounded" height={96} sx={{ m: 1.5 }} />)}
          {!loading &&
            sorted.map((row) => (
              <Box key={getRowId(row)} role="listitem" sx={{ px: 2, py: 1.5, borderBottom: 1, borderColor: 'divider', '&:last-child': { borderBottom: 0 } }}>
                {renderCard?.(row)}
              </Box>
            ))}
        </Stack>
      ) : (
        <TableContainer>
          <Table size="medium" aria-label={caption} sx={{ minWidth: 560 }}>
            <TableHead>
              <TableRow>
                {columns.map((c) => {
                  const canSort = Boolean(c.sortValue);
                  return (
                    <TableCell key={c.id} sx={{ width: c.width, whiteSpace: 'nowrap', textAlign: c.align ?? 'start' }} sortDirection={sort?.id === c.id ? sort.dir : false}>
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
                sorted.map((row) => (
                  <TableRow
                    key={getRowId(row)}
                    hover={Boolean(onRowClick)}
                    onClick={onRowClick ? () => onRowClick(row) : undefined}
                    sx={{ cursor: onRowClick ? 'pointer' : 'default', '&:last-child td': { borderBottom: 0 } }}
                  >
                    {columns.map((c) => (
                      <TableCell key={c.id} sx={{ textAlign: c.align ?? 'start', whiteSpace: c.nowrap ? 'nowrap' : undefined }}>
                        {c.render(row)}
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
      {!loading && sorted.length === 0 && <EmptyState title={emptyTitle ?? ''} description={emptyDescription} minHeight={180} />}
      {footer && <Box sx={{ borderTop: 1, borderColor: 'divider', px: 2, py: 1.5 }}>{footer}</Box>}
    </Paper>
  );
}
