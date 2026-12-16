import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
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
  /**
   * Catalog filter only — the prescription picker (`listHerbs`) always
   * forces `true`. `null` means no filter (the server omits the param).
   */
  isApprovedForPrescription?: boolean | null;
}

export interface ResolvedHerbQuery {
  search?: string;
  pageNumber: number;
  pageSize: number;
  isApprovedForPrescription?: boolean;
}

export interface CreateHerbRequest {
  scientificName: string;
  arabicCommonName: string;
  englishCommonName: string;
  activeIngredients?: string | null;
  contraindicationsJson?: string | null;
  standardPreparationForms?: string | null;
  isApprovedForPrescription?: boolean;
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
    // null means "no filter" — undefined, so the param is omitted.
    isApprovedForPrescription: query.isApprovedForPrescription ?? undefined,
  };
}

const base = '/consultations/herbs';

export const herbApi = {
  /**
   * GET /consultations/herbs — search + paging only, always restricted
   * to herbs approved for prescription (the picker must not offer an
   * herb the pharmacist cannot prescribe).
   */
  listHerbs(query: HerbListQuery = {}): Promise<PagedResult<HerbResponse>> {
    const { search, pageNumber, pageSize } = resolveHerbQuery(query);
    return apiFetch<PagedResult<HerbResponse>>(base, {
      query: { pageNumber, pageSize, search, isApprovedForPrescription: true },
    });
  },

  /**
   * GET /consultations/herbs — the management catalog. The approved
   * filter goes through exactly as given: `true` / `false`, or
   * omitted when the caller passes `null` / nothing (all herbs).
   */
  listCatalogHerbs(query: HerbListQuery = {}): Promise<PagedResult<HerbResponse>> {
    const { search, pageNumber, pageSize, isApprovedForPrescription } = resolveHerbQuery(query);
    return apiFetch<PagedResult<HerbResponse>>(base, {
      query: { pageNumber, pageSize, search, isApprovedForPrescription },
    });
  },

  /**
   * GET /consultations/herbs/{id} — any authenticated user (platform
   * reference data, not module-gated). 404 HERB_NOT_FOUND when missing
   * or soft-deleted.
   */
  getHerb(id: string): Promise<HerbResponse> {
    return apiFetch<HerbResponse>(`${base}/${id}`);
  },

  /**
   * POST /consultations/herbs — SuperAdmin only (`Policies.SuperAdmin`
   * in `HerbsEndpoints.cs`: the catalog is platform-wide prescription
   * reference data, so only the platform owner adds entries; every
   * other role gets 403). 201 HerbResponse; blank contraindications
   * default to "[]" server-side; `isApprovedForPrescription` defaults
   * to true. There is no PUT/DELETE endpoint — the catalog is
   * list + view + create only.
   */
  createHerb(body: CreateHerbRequest): Promise<HerbResponse> {
    return apiFetch<HerbResponse>(base, { method: 'POST', body });
  },
};

/**
 * Friendly message key for a failed create. The backend may or may
 * not send the standardized `VALIDATION_ERROR` code (contract §4.5
 * vs guide §7 — unresolved), so a 400 maps by status alone.
 */
export function createHerbErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 400) return 'consultation.herbs.errors.validation';
    if (e.status === 403) return 'consultation.herbs.errors.forbidden';
    if (e.status === 404) return 'consultation.herbs.errors.notFound';
  }
  return null;
}
