import { useCallback, useMemo, useState } from 'react';
import { useSearchParams } from 'react-router-dom';

/**
 * useUrlFilters — keeps a page's filter state in the URL query string, so
 * a filtered view can be shared, bookmarked and survives a reload.
 *
 *   const { filters, setFilter, clear, activeCount } = useUrlFilters({ status: 'all', ward: '' }, { resetOnChange: ['page'] });
 *   <FilterChip selected={filters.status === 'free'} onClick={() => setFilter('status', 'free')} … />
 *   <FilterBar onClear={clear} canClear={activeCount > 0}>…</FilterBar>
 *
 * The type of each default decides how its param is read back: string,
 * number, boolean or string[] (repeated param: ?ward=a&ward=b). A value
 * equal to its default is removed from the URL, so the clean URL is the
 * default view. Unrelated params are kept. Updates replace the history
 * entry (no back-button spam). Keep paging out of the defaults (it is not
 * a filter); list it in `resetOnChange` so changing a filter drops it.
 */
export type UrlFilterValue = string | number | boolean | string[];
export type UrlFilterDefaults = Record<string, UrlFilterValue>;

interface UseUrlFiltersOptions {
  /** Params removed whenever a filter changes (e.g. ['page']). Filter keys themselves are not reset. */
  resetOnChange?: string[];
  /** Push a history entry instead of replacing (default false). */
  push?: boolean;
}

function same(a: UrlFilterValue, b: UrlFilterValue): boolean {
  if (Array.isArray(a) || Array.isArray(b)) {
    if (!Array.isArray(a) || !Array.isArray(b) || a.length !== b.length) return false;
    return a.every((v, i) => v === b[i]);
  }
  return a === b;
}

function read(params: URLSearchParams, key: string, def: UrlFilterValue): UrlFilterValue {
  if (!params.has(key)) return def;
  if (Array.isArray(def)) return params.getAll(key).filter((v) => v !== '');
  const raw = params.get(key) ?? '';
  if (typeof def === 'number') {
    const n = Number(raw);
    return raw.trim() !== '' && Number.isFinite(n) ? n : def;
  }
  if (typeof def === 'boolean') {
    if (raw === 'true' || raw === '1') return true;
    if (raw === 'false' || raw === '0') return false;
    return def;
  }
  return raw;
}

function write(params: URLSearchParams, key: string, value: UrlFilterValue, def: UrlFilterValue) {
  params.delete(key);
  if (same(value, def)) return;
  if (Array.isArray(value)) value.forEach((v) => params.append(key, v));
  else params.set(key, String(value));
}

export function useUrlFilters<T extends UrlFilterDefaults>(defaults: T, options: UseUrlFiltersOptions = {}) {
  const [params, setParams] = useSearchParams();
  // First-render defaults: callers usually pass an inline object literal.
  const [defs] = useState(defaults);
  const { resetOnChange, push } = options;
  const resetKey = (resetOnChange ?? []).join('\u0000');

  const filters = useMemo(() => {
    const out: Record<string, UrlFilterValue> = {};
    for (const key of Object.keys(defs)) out[key] = read(params, key, defs[key] as UrlFilterValue);
    return out as T;
  }, [params, defs]);

  const setFilters = useCallback(
    (patch: Partial<T>) => {
      setParams(
        (prev) => {
          const next = new URLSearchParams(prev);
          for (const [key, value] of Object.entries(patch)) {
            if (value === undefined || !(key in defs)) continue;
            write(next, key, value as UrlFilterValue, defs[key] as UrlFilterValue);
          }
          for (const key of resetKey ? resetKey.split('\u0000') : []) if (!(key in patch)) next.delete(key);
          return next;
        },
        { replace: !push },
      );
    },
    [setParams, defs, resetKey, push],
  );

  const setFilter = useCallback(<K extends keyof T>(key: K, value: T[K]) => setFilters({ [key]: value } as unknown as Partial<T>), [setFilters]);

  const clear = useCallback(() => {
    setParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        for (const key of Object.keys(defs)) next.delete(key);
        for (const key of resetKey ? resetKey.split('\u0000') : []) next.delete(key);
        return next;
      },
      { replace: !push },
    );
  }, [setParams, defs, resetKey, push]);

  const activeCount = useMemo(
    () => Object.keys(defs).filter((k) => !same(filters[k] as UrlFilterValue, defs[k] as UrlFilterValue)).length,
    [filters, defs],
  );

  return { filters, setFilter, setFilters, clear, activeCount, isDefault: activeCount === 0 };
}
