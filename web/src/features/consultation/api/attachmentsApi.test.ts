import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { attachmentsApi, resolveAttachmentQuery } from './attachmentsApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('resolveAttachmentQuery', () => {
  it('defaults to page 1, size 20 (the server default)', () => {
    expect(resolveAttachmentQuery()).toEqual({ pageNumber: 1, pageSize: 20 });
  });

  it('clamps pageSize to 1–100 (PagedRequest.MaxPageSize) and pageNumber to >= 1', () => {
    expect(resolveAttachmentQuery({ pageNumber: 0, pageSize: 500 })).toEqual({ pageNumber: 1, pageSize: 100 });
    expect(resolveAttachmentQuery({ pageNumber: -2, pageSize: 0 })).toEqual({ pageNumber: 1, pageSize: 1 });
  });
});

describe('attachmentsApi.listAttachments', () => {
  it('GETs /consultations/{id}/attachments with pageNumber + pageSize only', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 2, pageSize: 20, totalPages: 0 });
    await attachmentsApi.listAttachments('c1', { pageNumber: 2 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments', {
      query: { pageNumber: 2, pageSize: 20 },
    });
  });
});

describe('attachmentsApi.saveToDocuments', () => {
  it('POSTs the save-to-documents route with the dependent document id and returns the dependent copy', async () => {
    const saved = { id: 'd1', dependentCopy: { id: 'd2' } };
    mockApiFetch.mockResolvedValueOnce(saved);
    await expect(
      attachmentsApi.saveToDocuments('c1', 'f1', { title: 'Scan', documentId: 'd1', dependentDocumentId: 'd2' }),
    ).resolves.toEqual(saved);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/attachments/f1/save-to-documents', {
      method: 'POST',
      body: { title: 'Scan', documentId: 'd1', dependentDocumentId: 'd2' },
    });
  });
});
