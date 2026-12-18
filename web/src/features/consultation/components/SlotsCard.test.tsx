import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import type { AvailabilitySlotResponse } from '../api/slotsApi';
import { SlotsCard } from './SlotsCard';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function slot(overrides: Partial<AvailabilitySlotResponse> = {}): AvailabilitySlotResponse {
  return {
    id: 's1',
    consultantProfileId: 'profile-1',
    startAtUtc: '2026-12-13T08:00:00.000Z',
    endAtUtc: '2026-12-13T10:00:00.000Z',
    status: 'Available',
    consultationId: null,
    heldUntilUtc: null,
    ...overrides,
  };
}

beforeEach(() => {
  mockApiFetch.mockReset();
});

describe('SlotsCard', () => {
  it('lists posted slots in Egypt time with a delete button', async () => {
    mockApiFetch.mockResolvedValueOnce({
      items: [slot()],
      pageNumber: 1,
      pageSize: 50,
      totalPages: 1,
      totalCount: 1,
    });
    renderWithProviders(<SlotsCard profileId="profile-1" />);
    // 08:00Z = 10:00 Cairo, 10:00Z = 12:00 Cairo (December, UTC+2) —
    // rendered in Arabic-Indic digits by the ar-EG formatter.
    expect(await screen.findByText(/١٠:٠٠/)).toBeTruthy();
    expect(screen.getByText(/١٢:٠٠/)).toBeTruthy();
    expect(screen.getByText('متاح')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'حذف الموعد' })).toBeTruthy();
  });

  it('shows the empty state when nothing is posted', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], pageNumber: 1, pageSize: 50, totalPages: 1, totalCount: 0 });
    renderWithProviders(<SlotsCard profileId="profile-1" />);
    expect(await screen.findByText('مفيش مواعيد منشورة للـ4 أسابيع الجاية — احفظ الجدول الأسبوعي عشان تنشر مواعيد.')).toBeTruthy();
  });

  it('deletes a slot and shows the confirmation', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation(async (_path: string, options?: { method?: string }) => {
      if (options?.method === 'DELETE') return { id: 's1', deleted: true };
      return { items: [], pageNumber: 1, pageSize: 50, totalPages: 1, totalCount: 0 };
    });
    // First list call returns the slot; the refetch after delete returns empty.
    mockApiFetch.mockResolvedValueOnce({
      items: [slot()],
      pageNumber: 1,
      pageSize: 50,
      totalPages: 1,
      totalCount: 1,
    });
    renderWithProviders(<SlotsCard profileId="profile-1" />);
    await user.click(await screen.findByRole('button', { name: 'حذف الموعد' }));
    // Deleting is destructive: nothing is sent until the dialog is confirmed.
    expect(mockApiFetch.mock.calls.some(([, o]) => (o as { method?: string } | undefined)?.method === 'DELETE')).toBe(false);
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'حذف الموعد' }));
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/slots/s1', { method: 'DELETE' });
    });
    expect(await screen.findByText('تم حذف الموعد')).toBeTruthy();
  });
});
