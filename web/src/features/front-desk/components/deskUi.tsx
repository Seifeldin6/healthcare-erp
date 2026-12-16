import { useCallback, type ReactNode } from 'react';
import { Box, Typography } from '@mui/material';
import StorefrontOutlined from '@mui/icons-material/StorefrontOutlined';
import { useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { EmptyState } from '@/shared/components/EmptyState';

/**
 * Work-surface section of the front-desk pages: a 15/600 heading row
 * (with an optional quiet note and actions at the inline end), then the
 * content. Consecutive sections are divided by one hairline rule, never
 * boxed in cards.
 */
export function DeskSection({
  title,
  note,
  actions,
  children,
  id,
}: {
  title: ReactNode;
  note?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  id?: string;
}) {
  const headingId = id ? `${id}-heading` : undefined;
  return (
    <Box
      component="section"
      aria-labelledby={headingId}
      sx={{
        minWidth: 0,
        '& + section': { mt: '20px', pt: '16px', borderTop: 1, borderColor: 'divider' },
      }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', columnGap: 1.25, rowGap: 0.5, minHeight: 36, mb: 1.5 }}>
        <Typography id={headingId} component="h2" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4, color: 'text.primary' }}>
          {title}
        </Typography>
        {note && (
          <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary', lineHeight: 1.4 }}>
            {note}
          </Typography>
        )}
        {actions && (
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', marginInlineStart: 'auto' }}>{actions}</Box>
        )}
      </Box>
      {children}
    </Box>
  );
}

/** Empty state shown when the session has no branch: says what to do next. */
export function NoBranchState() {
  const { t } = useTranslation();
  return <EmptyState icon={<StorefrontOutlined />} title={t('uiDesk.noBranchTitle')} description={t('frontDesk.common.noBranch')} minHeight={200} />;
}

/** The current list page, kept in the URL (`?page=2`) so a paged view survives reload and can be shared. */
export function useUrlPage(key = 'page'): [number, (page: number) => void] {
  const [params, setParams] = useSearchParams();
  const raw = Number(params.get(key));
  const page = Number.isInteger(raw) && raw > 1 ? raw : 1;
  const setPage = useCallback(
    (next: number) =>
      setParams(
        (prev) => {
          const p = new URLSearchParams(prev);
          if (next > 1) p.set(key, String(next));
          else p.delete(key);
          return p;
        },
        { replace: true },
      ),
    [setParams, key],
  );
  return [page, setPage];
}

const DATE_RE = /^\d{4}-\d{2}-\d{2}$/;

/** Local start of a yyyy-MM-dd day as an ISO instant (undefined when empty/invalid). */
export function dayStartIso(day: string): string | undefined {
  if (!DATE_RE.test(day)) return undefined;
  const d = new Date(`${day}T00:00:00`);
  return Number.isNaN(d.getTime()) ? undefined : d.toISOString();
}

/** Local end (23:59:59.999) of a yyyy-MM-dd day as an ISO instant. */
export function dayEndIso(day: string): string | undefined {
  if (!DATE_RE.test(day)) return undefined;
  const d = new Date(`${day}T23:59:59.999`);
  return Number.isNaN(d.getTime()) ? undefined : d.toISOString();
}

/** Local exclusive end of a yyyy-MM-dd day (start of the next day), for "< to" filters. */
export function nextDayStartIso(day: string): string | undefined {
  if (!DATE_RE.test(day)) return undefined;
  const d = new Date(`${day}T00:00:00`);
  if (Number.isNaN(d.getTime())) return undefined;
  d.setDate(d.getDate() + 1);
  return d.toISOString();
}

/** Today's local date as yyyy-MM-dd. */
export function todayLocal(): string {
  const d = new Date();
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}
