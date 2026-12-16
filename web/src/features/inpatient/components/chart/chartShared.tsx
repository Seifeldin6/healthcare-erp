import type { ReactNode } from 'react';
import { Alert, Box, Stack, Typography } from '@mui/material';
import { useQuery, type QueryKey } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { tokens } from '@/shared/theme/theme';

/**
 * One section of the chart's white work surface: a heading row (title,
 * optional count/meta and action) over the content. Sections are separated
 * by a hairline rule, not boxed in cards.
 */
export function ChartSection({ title, meta, action, children, first }: {
  title: string;
  /** A quiet note or badge beside the title (e.g. "5 readings since yesterday"). */
  meta?: ReactNode;
  action?: ReactNode;
  children: ReactNode;
  /** Drop the top rule (the first section on the surface). */
  first?: boolean;
}) {
  return (
    <Box
      component="section"
      sx={{
        pt: first ? 0 : '14px',
        borderTop: first ? 0 : '1px solid',
        borderColor: 'divider',
      }}
    >
      <Stack direction="row" sx={{ alignItems: 'center', justifyContent: 'space-between', gap: 1, flexWrap: 'wrap', minHeight: 34, mb: '8px' }}>
        <Stack direction="row" sx={{ alignItems: 'center', gap: 1.25, flexWrap: 'wrap', minWidth: 0 }}>
          <Typography component="h2" sx={{ fontSize: 16, fontWeight: 600, lineHeight: 1.4 }}>{title}</Typography>
          {meta && <Box sx={{ fontSize: 12.5, color: 'text.secondary' }}>{meta}</Box>}
        </Stack>
        {action}
      </Stack>
      {children}
    </Box>
  );
}

/** A chart read; 403 means the caller is not on the care team (or outside the read window). */
export function useChartQuery<T>(key: QueryKey, fn: () => Promise<T>, enabled = true) {
  return useQuery({ queryKey: key, queryFn: fn, enabled, retry: (n, e) => !(e instanceof ApiError && e.status < 500) && n < 2 });
}

/** Renders loading / error / forbidden states for a chart query, else its children. */
export function ChartQueryState({ query, children }: { query: { isPending: boolean; isError: boolean; error: unknown; refetch: () => unknown }; children: () => ReactNode }) {
  const { t } = useTranslation();
  if (query.isPending) return <LoadingState />;
  if (query.isError) {
    if (query.error instanceof ApiError && query.error.status === 403)
      return <Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>{t('inpatient.errors.FORBIDDEN')}</Alert>;
    return <ErrorState minHeight={140} onRetry={() => void query.refetch()} />;
  }
  return <>{children()}</>;
}

/** A quiet empty line inside a section; `action` is the next step (e.g. "Record vitals"). */
export function Empty({ text, action }: { text: string; action?: ReactNode }) {
  return (
    <Box sx={{ py: 3, display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1.25, textAlign: 'center', color: 'text.secondary', borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'surface.line2' }}>
      <Typography variant="body2">{text}</Typography>
      {action}
    </Box>
  );
}

/** Correction marker shared by vitals / notes / procedures. */
export function CorrectionTag({ superseded, kind }: { superseded: boolean; kind: string | null }) {
  const { t } = useTranslation();
  const sx = { display: 'inline-block', fontSize: 12, fontWeight: 600, lineHeight: 1.4 } as const;
  if (kind === 'EnteredInError') return <Typography component="span" sx={{ ...sx, color: 'status.alarm' }}>{t('inpatient.common.enteredInError')}</Typography>;
  if (superseded) return <Typography component="span" sx={{ ...sx, color: 'status.warn' }}>{t('inpatient.common.superseded')}</Typography>;
  if (kind) return <Typography component="span" sx={{ ...sx, color: 'primary.main' }}>{t('inpatient.common.correction')}</Typography>;
  return null;
}
