import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { AdminDashboardResponse } from '../api/adminDashboardApi';
import { AdminDashboardPage } from './AdminDashboardPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

// Every count is distinct across the three groups, so each rendered
// number identifies exactly one row.
const dashboard: AdminDashboardResponse = {
  tenants: { total: 11, active: 7, pending: 2, suspended: 1, expired: 0, expiringWithin30Days: 3 },
  consultants: { total: 23, active: 17, pending: 5, suspended: 4, expired: 6, expiringWithin30Days: 8 },
  activeUsers: {
    totalActive: 40,
    superAdmins: 9,
    tenantAdmins: 12,
    doctors: 25,
    receptionists: 14,
    nurses: 18,
    consultants: 21,
    patients: 30,
  },
  generatedAtUtc: '2026-12-09T01:00:00Z',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('AdminDashboardPage (SuperAdmin platform overview)', () => {
  it('renders all three groups with every count and the snapshot time', async () => {
    mockApiFetch.mockResolvedValue(dashboard);
    renderWithProviders(<AdminDashboardPage />);

    expect(await screen.findByText('لوحة تحكم الأدمن')).toBeTruthy();
    expect(screen.getByText('نظرة عامة على المنصة — المؤسسات والاستشاريون والمستخدمون.')).toBeTruthy();

    // Group titles — await the first one: the query resolves after the
    // header renders (same rule as the history-page tests).
    expect(await screen.findByText('المؤسسات')).toBeTruthy();
    expect(screen.getByText('المستخدمون النشطون')).toBeTruthy();
    // 'الاستشاريون' is both the consultants group title and the
    // consultants row inside Active users.
    expect(screen.getAllByText('الاستشاريون')).toHaveLength(2);

    // Row labels shared by the two subscription groups.
    expect(screen.getAllByText('الإجمالي')).toHaveLength(3);
    expect(screen.getAllByText('نشط')).toHaveLength(2);
    expect(screen.getAllByText('بانتظار')).toHaveLength(2);
    expect(screen.getAllByText('موقوف')).toHaveLength(2);
    expect(screen.getAllByText('منتهي')).toHaveLength(2);
    expect(screen.getAllByText('تنتهي خلال 30 يومًا')).toHaveLength(2);

    // Active-user role rows.
    expect(screen.getByText('سوبر أدمنز')).toBeTruthy();
    expect(screen.getByText('مدراء المؤسسات')).toBeTruthy();
    expect(screen.getByText('أطباء')).toBeTruthy();
    expect(screen.getByText('استقبال')).toBeTruthy();
    expect(screen.getByText('تمريض')).toBeTruthy();
    expect(screen.getByText('مرضى')).toBeTruthy();

    // Every count, by its distinct value.
    for (const n of [11, 7, 2, 1, 0, 3, 23, 17, 5, 4, 6, 8, 40, 9, 12, 25, 14, 18, 21, 30]) {
      expect(screen.getByText(String(n))).toBeTruthy();
    }

    // Snapshot time.
    expect(screen.getByText(/آخر تحديث/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/dashboard');
    expect(mockApiFetch).toHaveBeenCalledTimes(1);
  });

  it('an error shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockRejectedValueOnce(new ApiError(500, 'Server error.'))
      .mockResolvedValueOnce(dashboard);
    renderWithProviders(<AdminDashboardPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('المؤسسات')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });
});
