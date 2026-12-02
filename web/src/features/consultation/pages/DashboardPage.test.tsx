import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { PharmacistDashboardResponse } from '../api/dashboardApi';
import { DashboardPage } from './DashboardPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function response(overrides: Partial<PharmacistDashboardResponse> = {}): PharmacistDashboardResponse {
  return {
    stats: {
      waiting: 3,
      inProgress: 2,
      awaitingPatient: null,
      completedToday: 1,
      rating: null,
      unreadMessages: 5,
      pendingEarnings: null,
    },
    recentCases: [
      {
        id: 'c1',
        patientId: '44444444-4444-4444-4444-444444444444',
        status: 'ActiveChat',
        requestedAtUtc: '2026-11-30T10:00:00Z',
        chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
      },
    ],
    isAvailableForRequests: true,
    ...overrides,
  };
}

describe('DashboardPage', () => {
  it('shows the real stat numbers from the backend', async () => {
    mockApiFetch.mockResolvedValue(response());
    renderWithProviders(<DashboardPage />);

    // Wait on a stat label (renders only after the query succeeds) —
    // the header renders while still loading, so awaiting it proves
    // nothing about the data.
    expect(await screen.findByText('قيد الانتظار')).toBeTruthy();
    expect(screen.getByText('لوحة التحكم')).toBeTruthy();
    // The four real numbers, each next to its label.
    expect(screen.getByText('3')).toBeTruthy();
    expect(screen.getByText('2')).toBeTruthy();
    expect(screen.getByText('1')).toBeTruthy();
    expect(screen.getByText('5')).toBeTruthy();
  });

  it('renders four equal stat cards', async () => {
    mockApiFetch.mockResolvedValue(response());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('قيد الانتظار')).toBeTruthy();
    // One card per real stat, all sharing the same structure (icon +
    // label on top, big value below) so the values sit on one baseline.
    expect(screen.getAllByTestId('stat-card')).toHaveLength(4);
  });

  it('renders the always-null placeholder stats as dashes with the not-computed note — never as 0', async () => {
    mockApiFetch.mockResolvedValue(response());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('مؤشرات لسه مش متاحة')).toBeTruthy();
    expect(screen.getByText('بانتظار رد المريض')).toBeTruthy();
    expect(screen.getByText('التقييم')).toBeTruthy();
    expect(screen.getByText('أرباح معلّقة')).toBeTruthy();
    // Three dashes, one per placeholder stat.
    expect(screen.getAllByText('—').length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText(/الباك اند لسه مش بيحسب المؤشرات دي/)).toBeTruthy();
    // And no stat is rendered as a fabricated zero in the placeholder card.
    expect(screen.queryByText(/أرباح معلّقة.*0 ج\.م\./)).toBeNull();
  });

  it('shows real placeholder values when the backend ever returns them, and drops the note', async () => {
    mockApiFetch.mockResolvedValue(
      response({
        stats: {
          waiting: 0,
          inProgress: 0,
          awaitingPatient: 2,
          completedToday: 0,
          rating: 4.5,
          unreadMessages: 0,
          pendingEarnings: 250,
        },
      }),
    );
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('4.5')).toBeTruthy();
    expect(screen.getByText(/250 ج\.م\./)).toBeTruthy();
    expect(screen.queryByText(/الباك اند لسه مش بيحسب المؤشرات دي/)).toBeNull();
  });

  it('shows the availability state with a link to the availability page', async () => {
    mockApiFetch.mockResolvedValue(response());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('متاح')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'إدارة التوفر وملف الصيدلي' })).toBeTruthy();
  });

  it('shows offline availability when the dashboard says so', async () => {
    mockApiFetch.mockResolvedValue(response({ isAvailableForRequests: false }));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('غير متصل')).toBeTruthy();
  });

  it('recent cases link to the detail page and show the patient as a shortened id', async () => {
    mockApiFetch.mockResolvedValue(response());
    renderWithProviders(<DashboardPage />);

    const row = await screen.findByRole('link', { name: /صداع مستمر من أسبوع/ });
    expect(row.getAttribute('href')).toBe('/app/consultations/c1');
    expect(screen.getByText(/معرّف المريض: 44444444/)).toBeTruthy();
    expect(screen.queryByText(/Patient 44444444/)).toBeNull();
    expect(screen.getByText('محادثة نشطة')).toBeTruthy();
  });

  it('empty recent cases show the empty state (and a null list is treated as empty)', async () => {
    mockApiFetch.mockResolvedValue(response({ recentCases: null }));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
  });

  it('a 403 (no permission or no profile) shows the honest note with the availability link, not a crash', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(403, 'Forbidden'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText(/لوحة التحكم بتتفتح بعد ما يتوافق على ملف الصيدلي/)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'إدارة التوفر وملف الصيدلي' })).toBeTruthy();
  });

  it('a 404 is handled the same way as 403 (defensive — the endpoint declares no 404)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Not Found'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText(/لوحة التحكم بتتفتح بعد ما يتوافق على ملف الصيدلي/)).toBeTruthy();
  });

  it('a server error shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});
