import { useCallback, useMemo, type ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { Box, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useAuthStore } from '@/app/store/authStore';
import { directoryApi, hospitalBookingsKeys } from '@/features/hospital-bookings/api/directoryApi';
import { tenantHospitals } from '@/features/hospital-bookings/api/hospitalScope';
import { numericSx } from '@/shared/theme/theme';
import { billingApi, billingKeys, type PayerResponse } from '../api/billingApi';

/**
 * One headed section of a billing / reports work surface: a 15/600 heading
 * with an optional note and actions, and a hairline rule above every
 * section after the first. No card, no shadow.
 */
export function Section({ id, title, note, actions, children }: {
  id?: string; title: ReactNode; note?: ReactNode; actions?: ReactNode; children: ReactNode;
}) {
  const headingId = id ? `${id}-heading` : undefined;
  return (
    <Box
      component="section"
      id={id}
      aria-labelledby={headingId}
      sx={{ minWidth: 0, '& + section': { mt: '20px', pt: '16px', borderTop: 1, borderColor: 'divider' } }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', columnGap: 1.25, rowGap: 0.5, minHeight: 36, mb: 1.5 }}>
        <Typography id={headingId} component="h2" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4, color: 'text.primary', textWrap: 'balance' }}>
          {title}
        </Typography>
        {note && <Typography component="span" sx={{ fontSize: 12.5, color: 'text.secondary', lineHeight: 1.4 }}>{note}</Typography>}
        {actions && <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', marginInlineStart: 'auto' }}>{actions}</Box>}
      </Box>
      {children}
    </Box>
  );
}

/** A service / payer code: Archivo tabular figures, LTR-isolated, no monospace and no letter-spacing. */
export function Code({ children, strong }: { children: ReactNode; strong?: boolean }) {
  return (
    <Box component="span" dir="ltr" sx={{ ...numericSx, unicodeBidi: 'isolate', fontWeight: strong ? 600 : 500, whiteSpace: 'nowrap' }}>
      {children}
    </Box>
  );
}

/** Label over value pairs on hairlines (a `<dl>`), for read-only facts inside dialogs. */
export function FactList({ items }: { items: { label: ReactNode; value: ReactNode }[] }) {
  return (
    <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0,1fr))' }, columnGap: 3, borderTop: 1, borderColor: 'divider' }}>
      {items.map((it, i) => (
        <Box key={i} sx={{ py: 1, borderBottom: 1, borderColor: 'surface.line2', minWidth: 0 }}>
          <Box component="dt" sx={{ fontSize: 12.5, color: 'text.secondary', lineHeight: 1.4 }}>{it.label}</Box>
          <Box component="dd" sx={{ m: 0, mt: '2px', fontSize: 14, fontWeight: 500, color: 'text.primary', overflowWrap: 'anywhere' }}>{it.value}</Box>
        </Box>
      ))}
    </Box>
  );
}

export interface Option { id: string; label: string }

/**
 * Departments of the caller's tenant. `GET /hospital-bookings/hospitals`
 * embeds departments but has no tenant filter, so the list is scoped
 * client-side (fail-closed on a missing tenant id).
 */
export function useDepartmentOptions(enabled = true): { options: Option[]; isLoading: boolean; isError: boolean } {
  const tenantId = useAuthStore((s) => s.user?.tenantId ?? null);
  const q = useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
    staleTime: 5 * 60_000,
    enabled,
  });
  const options = useMemo<Option[]>(
    () => tenantHospitals(q.data?.items ?? [], tenantId).flatMap((h) => h.departments.map((d) => ({ id: d.id, label: `${d.name} · ${h.name}` }))),
    [q.data, tenantId],
  );
  return { options, isLoading: q.isLoading, isError: q.isError };
}

/** Every payer of the tenant (all pages, active and inactive) — for names and the payer pickers. */
export function useAllPayers(enabled = true) {
  return useQuery({
    queryKey: billingKeys.payers({ all: true }),
    queryFn: async () => {
      const out: PayerResponse[] = [];
      for (let pageNumber = 1; ; pageNumber += 1) {
        const page = await billingApi.listPayers({ pageNumber, pageSize: 100 });
        out.push(...(page.items ?? []));
        if (pageNumber >= page.totalPages) break;
      }
      return out;
    },
    enabled,
    staleTime: 60_000,
  });
}

/** The `page` URL param (1 when absent); setting 1 removes it. Filters reset it through useUrlFilters' resetOnChange. */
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
    [key, setParams],
  );
  return [page, setPage];
}
