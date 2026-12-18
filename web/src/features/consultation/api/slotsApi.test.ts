import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { slotsApi } from './slotsApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

describe('slotsApi', () => {
  it('creates one slot per range — no slotDurationMinutes is sent', async () => {
    mockApiFetch.mockResolvedValueOnce([{ id: 's1' }]);
    await slotsApi.createSlot({ startAtUtc: '2026-12-13T08:00:00.000Z', endAtUtc: '2026-12-13T10:00:00.000Z' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/slots', {
      method: 'POST',
      body: { startAtUtc: '2026-12-13T08:00:00.000Z', endAtUtc: '2026-12-13T10:00:00.000Z' },
    });
  });

  it('lists a consultant’s slots for a window, paged', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], pageNumber: 1, pageSize: 50, totalPages: 1, totalCount: 0 });
    await slotsApi.listSlots('profile-1', { from: '2026-12-09T00:00:00.000Z', to: '2027-01-06T00:00:00.000Z' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/profile-1/slots', {
      query: { from: '2026-12-09T00:00:00.000Z', to: '2027-01-06T00:00:00.000Z', pageNumber: 1, pageSize: 50 },
    });
  });

  it('listAllSlots follows every page', async () => {
    const page1 = { items: [{ id: 's1' }], pageNumber: 1, pageSize: 50, totalPages: 2, totalCount: 2 };
    const page2 = { items: [{ id: 's2' }], pageNumber: 2, pageSize: 50, totalPages: 2, totalCount: 2 };
    mockApiFetch.mockResolvedValueOnce(page1).mockResolvedValueOnce(page2);
    await expect(slotsApi.listAllSlots('profile-1', '2026-12-09T00:00:00.000Z', '2027-01-06T00:00:00.000Z')).resolves.toEqual([
      { id: 's1' },
      { id: 's2' },
    ]);
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('deletes one slot with DELETE', async () => {
    mockApiFetch.mockResolvedValueOnce({ id: 's1', deleted: true });
    await expect(slotsApi.deleteSlot('s1')).resolves.toEqual({ id: 's1', deleted: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/slots/s1', { method: 'DELETE' });
  });
});
