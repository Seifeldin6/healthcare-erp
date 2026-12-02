import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { chatApi, MAX_MESSAGE_LENGTH, resolveMessageQuery } from './chatApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('MAX_MESSAGE_LENGTH', () => {
  it('is 4000 — the server limit (contract §5.4 rule 6)', () => {
    expect(MAX_MESSAGE_LENGTH).toBe(4000);
  });
});

describe('resolveMessageQuery', () => {
  it('defaults to page 1, size 50', () => {
    expect(resolveMessageQuery()).toEqual({ pageNumber: 1, pageSize: 50 });
  });

  it('clamps pageSize to 1–50 and pageNumber to >= 1', () => {
    expect(resolveMessageQuery({ pageNumber: 0, pageSize: 500 }).pageNumber).toBe(1);
    expect(resolveMessageQuery({ pageNumber: 0, pageSize: 500 }).pageSize).toBe(50);
    expect(resolveMessageQuery({ pageNumber: -3, pageSize: 0 }).pageSize).toBe(1);
  });
});

describe('chatApi', () => {
  it('listMessages sends ONLY pageNumber + pageSize', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await chatApi.listMessages('c1', { pageNumber: 3 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages', {
      query: { pageNumber: 3, pageSize: 50 },
    });
  });

  it('listMessages clamps pageSize to 50 before sending', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await chatApi.listMessages('c1', { pageSize: 999 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages', {
      query: { pageNumber: 1, pageSize: 50 },
    });
  });

  it('markMessagesRead POSTs with no body — never a GET, never a payload', async () => {
    mockApiFetch.mockResolvedValue({ consultationId: 'c1', markedReadCount: 2 });
    await chatApi.markMessagesRead('c1');
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/messages/read', {
      method: 'POST',
    });
    expect(mockApiFetch).toHaveBeenCalledTimes(1);
  });
});
