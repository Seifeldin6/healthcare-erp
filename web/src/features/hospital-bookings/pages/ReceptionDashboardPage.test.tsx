import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { directoryApi } from '@/features/hospital-bookings/api/directoryApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { BookingListQuery, BookingResponse, HospitalCenterResponse } from '@/features/hospital-bookings/api/types';
import { ReceptionDashboardPage } from './ReceptionDashboardPage';
import { cairoTodayBounds } from './TenantDashboardPage';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';

/**
 * The page reads the session branch from useAccess().profile. These tests
 * run without a branch (profile null), i.e. the tenant-wide view.
 */
const noBranchAccess: AccessContextValue = {
  status: 'ready',
  entitlements: undefined,
  role: 'Reception',
  refresh: async () => {},
  check: () => ({ allowed: true }) as ReturnType<AccessContextValue['check']>,
  hasModule: () => true,
  can: () => true,
  profile: null,
};

function renderPage() {
  return renderWithProviders(
    <AccessContext.Provider value={noBranchAccess}>
      <ReceptionDashboardPage />
    </AccessContext.Provider>,
  );
}

vi.mock('@/features/hospital-bookings/api/directoryApi', () => ({
  directoryApi: {
    listHospitals: vi.fn(),
    createHospital: vi.fn(),
    updateHospitalSettings: vi.fn(),
    createDepartment: vi.fn(),
    listSlots: vi.fn(),
    createSlot: vi.fn(),
    deleteSlot: vi.fn(),
  },
  hospitalBookingsKeys: {
    all: ['hospital-bookings'],
    hospitals: () => ['hospital-bookings', 'hospitals'],
    hospital: (id: string) => ['hospital-bookings', 'hospitals', id],
    slots: (query: unknown) => ['hospital-bookings', 'slots', query],
    bookings: () => ['hospital-bookings', 'bookings'],
    booking: (id: string) => ['hospital-bookings', 'bookings', id],
  },
}));

vi.mock('@/features/hospital-bookings/api/bookingsApi', () => ({
  bookingsApi: {
    createWalkIn: vi.fn(),
    listBookings: vi.fn(),
    getBooking: vi.fn(),
    checkIn: vi.fn(),
    noShow: vi.fn(),
    cancelBooking: vi.fn(),
    rescheduleBooking: vi.fn(),
    swapBookings: vi.fn(),
  },
}));

const mockDirectoryApi = vi.mocked(directoryApi);
const mockBookingsApi = vi.mocked(bookingsApi);

const TENANT_ID = '11111111-1111-1111-1111-111111111111';
const OTHER_TENANT_ID = '22222222-2222-2222-2222-222222222222';
const HOSPITAL_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const OTHER_HOSPITAL_ID = 'cccccccc-cccc-cccc-cccc-cccccccccccc';

const receptionSession: Session = {
  user: { id: '99999999-9999-9999-9999-999999999999', role: 'Reception', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

function booking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'b-1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: HOSPITAL_ID,
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    departmentName: 'Cardiology Clinic',
    scheduleSlotId: 's1',
    patientId: '44444444-4444-4444-4444-444444444444',
    patientName: 'Ahmed Ali',
    doctorUserId: '88888888-8888-8888-8888-888888888888',
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    bookingType: 'WalkIn',
    priority: 'Normal',
    status: 'Confirmed',
    paymentMethod: 'Cash',
    paymentStatus: 'Paid',
    paidAmount: 150,
    currency: 'EGP',
    paidAtUtc: '2026-12-09T08:00:00Z',
    scheduledStartUtc: '2026-12-09T10:00:00Z',
    scheduledEndUtc: '2026-12-09T10:30:00Z',
    bookedAtUtc: '2026-12-09T08:00:00Z',
    arrivedAtUtc: '2026-12-09T08:00:00Z',
    queueNumber: 1,
    referralSourceType: null,
    referralReferenceId: null,
    referralNotes: null,
    cancellationReason: null,
    cancelledAtUtc: null,
    ...overrides,
  };
}

function hospital(): HospitalCenterResponse {
  return {
    id: HOSPITAL_ID,
    tenantId: TENANT_ID,
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [],
  };
}

function otherTenantHospital(): HospitalCenterResponse {
  return {
    id: OTHER_HOSPITAL_ID,
    tenantId: OTHER_TENANT_ID,
    name: 'Other Tenant Hospital',
    centerType: 'Hospital',
    address: '1 Elsewhere St',
    phone: '+20225550200',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [],
  };
}

function page<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(receptionSession);
  mockDirectoryApi.listHospitals.mockResolvedValue(page([hospital(), otherTenantHospital()]));
});

afterEach(() => {
  useAuthStore.getState().clearSession();
});

describe('ReceptionDashboardPage', () => {
  it('shows only the tenant hospitals today queue: counts are filtered lengths, other tenants excluded', async () => {
    mockBookingsApi.listBookings.mockImplementation(async (query: BookingListQuery = {}) => {
      if (query.status === 'Confirmed') {
        return page(
          [
            booking({ id: 'b-ci-1', bookingNumber: 'HB-20261209-CHECKIN1' }),
            booking({ id: 'b-ci-2', bookingNumber: 'HB-20261209-CHECKIN2', priority: 'Urgent' }),
          ],
          2,
        );
      }
      if (query.status === 'NoShow') {
        return page([booking({ id: 'b-ns-1', bookingNumber: 'HB-20261209-NOSHOW1', status: 'NoShow' })], 1);
      }
      // Today, unfiltered: the server page mixes in another tenant's
      // booking and totalCount (3) counts every tenant — the cards
      // must show only mine (2).
      return page(
        [
          booking({ id: 'b-today-1', bookingNumber: 'HB-20261209-TODAY001' }),
          booking({ id: 'b-today-2', bookingNumber: 'HB-20261209-TODAY002' }),
          booking({
            id: 'b-today-other',
            bookingNumber: 'HB-20261209-OTHER001',
            hospitalCenterId: OTHER_HOSPITAL_ID,
            hospitalName: 'Other Tenant Hospital',
          }),
        ],
        3,
      );
    });
    renderPage();

    await screen.findByText('HB-20261209-CHECKIN1');
    expect(screen.getByText('HB-20261209-CHECKIN2')).toBeTruthy();
    expect(screen.getByText('HB-20261209-TODAY001')).toBeTruthy();
    expect(screen.queryByText('HB-20261209-OTHER001')).toBeNull();

    // Stat cards, in order: today's bookings, pending check-ins, no-shows.
    // Counts are the filtered lengths, NOT the server totalCount.
    const cards = screen.getAllByTestId('stat-card');
    expect(cards).toHaveLength(3);
    expect(cards[0]?.textContent).toContain('2');
    expect(cards[1]?.textContent).toContain('2');
    expect(cards[2]?.textContent).toContain('1');

    // The stale "server returns every tenant's bookings" note is gone:
    // the backend scopes the list to the caller's tenant.
    expect(screen.queryByText(/every tenant's bookings/)).toBeNull();

    // Walk-in quick action links to the bookings page (the dialog lives there).
    const walkIn = screen.getByTestId('reception-walk-in');
    expect(walkIn.getAttribute('href')).toBe('/app/hospital-bookings/bookings');

    const { from, to } = cairoTodayBounds();
    await waitFor(() => {
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        from,
        to,
        pageNumber: 1,
        pageSize: 100,
      });
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        from,
        to,
        status: 'Confirmed',
        pageNumber: 1,
        pageSize: 100,
      });
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        from,
        to,
        status: 'NoShow',
        pageNumber: 1,
        pageSize: 100,
      });
    });
  });

  it('shows empty states when there is nothing today', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderPage();

    await screen.findByText('No pending check-ins today.');
    expect(screen.getByText('No bookings today.')).toBeTruthy();
    const cards = screen.getAllByTestId('stat-card');
    expect(cards).toHaveLength(3);
    for (const card of cards) expect(card.textContent).toContain('0');
  });

  it('shows the no-tenant note and makes no bookings call when the session has no tenant', async () => {
    useAuthStore.getState().clearSession();
    renderPage();

    expect(
      await screen.findByText('This session has no tenant attached, so your hospital bookings cannot be shown.'),
    ).toBeTruthy();
    expect(mockBookingsApi.listBookings).not.toHaveBeenCalled();
    expect(mockDirectoryApi.listHospitals).not.toHaveBeenCalled();
  });
});
