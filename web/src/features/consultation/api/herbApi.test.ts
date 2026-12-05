import { describe, expect, it, vi, beforeEach } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { herbApi, resolveHerbQuery } from './herbApi';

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
});

describe('herbApi.listHerbs', () => {
  it('sends search + paging and always restricts to approved-for-prescription herbs', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await herbApi.listHerbs({ search: 'ginger', pageSize: 20 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: 'ginger', isApprovedForPrescription: true },
    });
  });

  it('omits the search param when there is no search text', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await herbApi.listHerbs();
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: true },
    });
  });
});
