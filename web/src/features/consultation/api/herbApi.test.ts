import { describe, expect, it, vi, beforeEach } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { createHerbErrorKey, herbApi, resolveHerbQuery, type CreateHerbRequest } from './herbApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('resolveHerbQuery', () => {
  it('defaults to page 1 / size 20 and trims the search', () => {
    expect(resolveHerbQuery()).toEqual({ search: undefined, pageNumber: 1, pageSize: 20 });
    expect(resolveHerbQuery({ search: '  زنجبيل  ', pageSize: 500 })).toEqual({
      search: 'زنجبيل',
      pageNumber: 1,
      pageSize: 50,
    });
    expect(resolveHerbQuery({ pageNumber: 0, pageSize: 0 })).toEqual({
      search: undefined,
      pageNumber: 1,
      pageSize: 1,
    });
  });

  it('passes the approved filter through, and null means no filter', () => {
    expect(resolveHerbQuery({ isApprovedForPrescription: true })).toEqual({
      search: undefined,
      pageNumber: 1,
      pageSize: 20,
      isApprovedForPrescription: true,
    });
    expect(resolveHerbQuery({ isApprovedForPrescription: false })).toEqual({
      search: undefined,
      pageNumber: 1,
      pageSize: 20,
      isApprovedForPrescription: false,
    });
    expect(resolveHerbQuery({ isApprovedForPrescription: null })).toEqual({
      search: undefined,
      pageNumber: 1,
      pageSize: 20,
      isApprovedForPrescription: undefined,
    });
  });
});

describe('herbApi.listHerbs', () => {
  it('sends search + paging and always restricts to approved-for-prescription herbs', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await herbApi.listHerbs({ search: 'ginger', pageSize: 20 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: 'ginger', isApprovedForPrescription: true },
    });
  });

  it('omits the search param when there is no search text', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await herbApi.listHerbs();
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: true },
    });
  });
});

describe('herbApi.listCatalogHerbs', () => {
  const emptyPage = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 };

  it('omits the approved filter when no filter is given (all herbs)', async () => {
    mockApiFetch.mockResolvedValue(emptyPage);
    await herbApi.listCatalogHerbs({ search: 'ginger' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: 'ginger', isApprovedForPrescription: undefined },
    });
  });

  it('sends isApprovedForPrescription: true for the approved-only filter', async () => {
    mockApiFetch.mockResolvedValue(emptyPage);
    await herbApi.listCatalogHerbs({ isApprovedForPrescription: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: true },
    });
  });

  it('sends isApprovedForPrescription: false for the not-approved filter', async () => {
    mockApiFetch.mockResolvedValue(emptyPage);
    await herbApi.listCatalogHerbs({ isApprovedForPrescription: false });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: false },
    });
  });

  it('a null filter omits the param, like no filter', async () => {
    mockApiFetch.mockResolvedValue(emptyPage);
    await herbApi.listCatalogHerbs({ isApprovedForPrescription: null });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: undefined },
    });
  });
});

describe('herbApi.getHerb', () => {
  it('fetches one herb by id', async () => {
    const herb = { id: 'herb-1', scientificName: 'Zingiber officinale' };
    mockApiFetch.mockResolvedValue(herb);
    await expect(herbApi.getHerb('herb-1')).resolves.toEqual(herb);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs/herb-1');
  });
});

describe('herbApi.createHerb', () => {
  it('posts the exact camelCase body', async () => {
    const body: CreateHerbRequest = {
      scientificName: 'Zingiber officinale',
      arabicCommonName: 'زنجبيل',
      englishCommonName: 'Ginger',
      activeIngredients: 'Gingerol',
      contraindicationsJson: JSON.stringify(['Pregnancy']),
      standardPreparationForms: 'Tea',
      isApprovedForPrescription: true,
    };
    mockApiFetch.mockResolvedValue({ ...body, id: 'herb-1' });
    await herbApi.createHerb(body);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      method: 'POST',
      body,
    });
  });

  it('posts optional fields as null when omitted', async () => {
    const body: CreateHerbRequest = {
      scientificName: 'Matricaria chamomilla',
      arabicCommonName: 'بابونج',
      englishCommonName: 'Chamomile',
      activeIngredients: null,
      contraindicationsJson: null,
      standardPreparationForms: null,
      isApprovedForPrescription: true,
    };
    mockApiFetch.mockResolvedValue({ ...body, id: 'herb-2' });
    await herbApi.createHerb(body);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      method: 'POST',
      body,
    });
  });
});

describe('createHerbErrorKey', () => {
  it('maps 400 → validation, 403 → forbidden, 404 → notFound', () => {
    expect(createHerbErrorKey(new ApiError(400, 'Bad request', { code: 'VALIDATION_ERROR' }))).toBe(
      'consultation.herbs.errors.validation',
    );
    expect(createHerbErrorKey(new ApiError(400, 'Bad request'))).toBe(
      'consultation.herbs.errors.validation',
    );
    expect(createHerbErrorKey(new ApiError(403, 'Forbidden'))).toBe(
      'consultation.herbs.errors.forbidden',
    );
    expect(createHerbErrorKey(new ApiError(404, 'Not found', { code: 'HERB_NOT_FOUND' }))).toBe(
      'consultation.herbs.errors.notFound',
    );
  });

  it('returns null for unmapped errors', () => {
    expect(createHerbErrorKey(new ApiError(500, 'Server error'))).toBeNull();
    expect(createHerbErrorKey(new Error('boom'))).toBeNull();
    expect(createHerbErrorKey(null)).toBeNull();
  });
});
