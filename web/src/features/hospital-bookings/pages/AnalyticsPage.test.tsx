import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { ApiError } from '@/shared/api/errors';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import type { ResearchAnalyticsResponse } from '@/features/hospital-bookings/api/types';
import { AnalyticsPage } from './AnalyticsPage';

vi.mock('@/features/hospital-bookings/api/visitsApi', () => ({
  visitsApi: {
    completeVisit: vi.fn(),
    addPrescriptionItem: vi.fn(),
    updatePrescriptionItem: vi.fn(),
    deletePrescriptionItem: vi.fn(),
    printVisit: vi.fn(),
    listPatientVisits: vi.fn(),
    listVisitReports: vi.fn(),
    getResearchAnalytics: vi.fn(),
  },
}));

const mockVisitsApi = vi.mocked(visitsApi);

/** Shaped like the backend `ResearchAnalyticsResponse` (HospitalBookingsDtos.cs). */
function analytics(overrides: Partial<ResearchAnalyticsResponse> = {}): ResearchAnalyticsResponse {
  return {
    fromUtc: '2026-11-10T00:00:00Z',
    toUtc: '2026-12-09T23:59:59Z',
    minimumGroupSize: 5,
    totalBookings: 12,
    onlineBookingsCount: 7,
    walkInBookingsCount: 5,
    completedVisitsCount: 9,
    cancelledCount: null,
    noShowCount: null,
    bySpecialty: [
      { specialty: 'Cardiology', bookingsCount: 8, completedVisitsCount: 6, onlineCount: 5, walkInCount: null },
    ],
    byDiagnosis: [{ diagnosisCode: 'J20.9', count: 6, percentage: 66.67 }],
    byStatus: [{ status: 'Completed', count: 9 }],
    dailyTrends: [{ date: '2026-12-09', bookingsCount: 7, completedVisitsCount: 6, onlineCount: 5, walkInCount: null }],
    suppressedGroupsCount: 2,
    ...overrides,
  };
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
});

afterEach(() => {
  cleanup();
});

describe('AnalyticsPage', () => {
  it('shows the aggregate figures, the breakdowns and the privacy note', async () => {
    mockVisitsApi.getResearchAnalytics.mockResolvedValue(analytics());
    renderWithProviders(<AnalyticsPage />);

    await screen.findByText('Total bookings');
    expect(screen.getByText('12')).toBeTruthy();
    expect(screen.getByText('Cardiology')).toBeTruthy();
    expect(screen.getByText('J20.9')).toBeTruthy();
    expect(screen.getByText('66.67%')).toBeTruthy();
    // Suppressed counts (null) say so instead of showing 0.
    expect(screen.getAllByText('Hidden').length).toBeGreaterThan(0);
    expect(screen.getByText(/2 small groups were omitted for privacy\./)).toBeTruthy();
    // The backend requires both dates; the page always sends them.
    expect(mockVisitsApi.getResearchAnalytics).toHaveBeenCalledWith(
      expect.objectContaining({ from: expect.stringMatching(/T00:00:00\.000Z$/), to: expect.stringMatching(/T23:59:59\.999Z$/) }),
    );
  });

  it('refuses a range that ends before it starts', async () => {
    const user = userEvent.setup();
    mockVisitsApi.getResearchAnalytics.mockResolvedValue(analytics());
    renderWithProviders(<AnalyticsPage />);
    await screen.findByText('Total bookings');

    const from = screen.getByLabelText('From') as HTMLInputElement;
    await user.clear(from);
    await user.type(from, '2099-01-01');

    expect(await screen.findByText('Choose a start date before the end date.')).toBeTruthy();
    expect((screen.getByRole('button', { name: 'Apply' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('applies a new range', async () => {
    const user = userEvent.setup();
    mockVisitsApi.getResearchAnalytics.mockResolvedValue(analytics());
    renderWithProviders(<AnalyticsPage />);
    await screen.findByText('Total bookings');

    const from = screen.getByLabelText('From') as HTMLInputElement;
    await user.clear(from);
    await user.type(from, '2026-01-01');
    await user.click(screen.getByRole('button', { name: 'Apply' }));

    await waitFor(() =>
      expect(mockVisitsApi.getResearchAnalytics).toHaveBeenLastCalledWith(
        expect.objectContaining({ from: '2026-01-01T00:00:00.000Z' }),
      ),
    );
  });

  it('a server error shows the error state with retry', async () => {
    mockVisitsApi.getResearchAnalytics.mockRejectedValue(new ApiError(403, 'You do not have permission.', { code: 'FORBIDDEN' }));
    renderWithProviders(<AnalyticsPage />);

    expect(await screen.findByRole('button', { name: 'Retry' })).toBeTruthy();
  });
});
