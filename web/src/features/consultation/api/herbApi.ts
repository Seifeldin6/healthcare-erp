import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from './consultationApi';

/**
 * Herbs catalog — API_CONTRACT.md §3.8, live swagger: `HerbResponse` /
 * `HerbResponsePagedResult`.
 *
 * Any authenticated user sees the whole catalog (herbs have no tenant).
 * The prescription picker only offers herbs approved for prescription
 * (`isApprovedForPrescription: true`) — the server search is
 * case-insensitive over scientific / Arabic / English names.
 */
export interface HerbResponse {
  id: string;
  scientificName: string | null;
  arabicCommonName: string | null;
  englishCommonName: string | null;
  activeIngredients: string | null;
  /** Stringified JSON array — display only, never parsed for logic. */
  contraindicationsJson: string | null;
  standardPreparationForms: string | null;
  isApprovedForPrescription: boolean;
}

export interface HerbListQuery {
  search?: string;
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedHerbQuery {
  search?: string;
  pageNumber: number;
  pageSize: number;
}

/**
 * Same normalization as the other lists (contract §4.4): pageNumber
 * >= 1, pageSize clamped 1–50. Default pageSize is 20 — the picker
 * searches server-side, so one page is plenty.
 */
export function resolveHerbQuery(query: HerbListQuery = {}): ResolvedHerbQuery {
  const search = query.search?.trim() || undefined;
  return {
    search,
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
  };
}

const base = '/telepharmacy/herbs';

export const herbApi = {
  /**
   * GET /telepharmacy/herbs — search + paging only, always restricted
   * to herbs approved for prescription (the picker must not offer an
   * herb the pharmacist cannot prescribe).
   */
  listHerbs(query: HerbListQuery = {}): Promise<PagedResult<HerbResponse>> {
    const { search, pageNumber, pageSize } = resolveHerbQuery(query);
    return apiFetch<PagedResult<HerbResponse>>(base, {
      query: { pageNumber, pageSize, search, isApprovedForPrescription: true },
    });
  },
};
