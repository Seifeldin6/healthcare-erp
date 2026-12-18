import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { directoryApi } from '@/features/hospital-bookings/api/directoryApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { tenantPaymentApi } from '@/features/admin/api/tenantPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingListQuery,
  BookingResponse,
  HospitalCenterResponse,
} from '@/features/hospital-bookings/api/types';
import { TenantDashboardPage, cairoTodayBounds } from './TenantDashboardPage';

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

vi.mock('@/features/admin/api/tenantStaffApi', () => ({
  tenantStaffApi: {
    listTenantStaff: vi.fn(),
    createTenantStaff: vi.fn(),
    updateTenantStaffStatus: vi.fn(),
  },
  tenantStaffKeys: {
    list: ['tenant', 'staff', 'list'],
  },
}));

vi.mock('@/features/admin/api/tenantPaymentApi', () => ({
  tenantPaymentApi: {
    listPayments: vi.fn(),
    approveRefund: vi.fn(),
  },
  tenantPaymentKeys: {
    all: ['tenant', 'payments'],
    list: (query: unknown) => ['tenant', 'payments', 'list', query],
  },
}));

const mockDirectoryApi = vi.mocked(directoryApi);
const mockBookingsApi = vi.mocked(bookingsApi);
const mockTenantStaffApi = vi.mocked(tenantStaffApi);
const mockTenantPaymentApi = vi.mocked(tenantPaymentApi);

const TENANT_ID = '11111111-1111-1111-1111-111111111111';
const OTHER_TENANT_ID = '22222222-2222-2222-2222-222222222222';

const tenantSession: Session = {
  user: { id: '66666666-6666-6666-6666-666666666666', role: 'TenantAdmin', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

function hospital(overrides: Partial<HospitalCenterResponse> = {}): HospitalCenterResponse {
  return {
    id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantId: TENANT_ID,
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [
      {
        id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        name: 'Cardiology Clinic',
        specialty: 'Cardiology',
        roomNumber: 'C-101',
        isActive: true,
      },
    ],
    ...overrides,
  };
}

function booking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'b-1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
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

function page<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(tenantSession);
});

afterEach(() => {
  useAuthStore.getState().clearSession();
});

describe('TenantDashboardPage', () => {
  it('shows only the session tenant hospitals, staff, refunds and today bookings (client-side A8 filtering)', async () => {
    mockDirectoryApi.listHospitals.mockResolvedValue(
      page([
        hospital(),
        hospital({ id: 'dddddddd-dddd-dddd-dddd-dddddddddddd', tenantId: OTHER_TENANT_ID, name: 'Other Tenant Hospital' }),
        hospital({ id: 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee', tenantId: null, name: 'Tenant-less Hospital' }),
      ]),
    );
    mockTenantStaffApi.listTenantStaff.mockResolvedValue(page([], 3));
    mockTenantPaymentApi.listPayments.mockResolvedValue(page([], 2));
    mockBookingsApi.listBookings.mockImplementation(async (query: BookingListQuery = {}) => {
      if (query.from) {
        // Today: 2 mine + 1 other tenant (server totalCount counts all tenants).
        return page(
          [
            booking({ id: 'b-today-1', bookingNumber: 'HB-20261209-TODAY001' }),
            booking({ id: 'b-today-2', bookingNumber: 'HB-20261209-TODAY002' }),
            booking({
              id: 'b-today-other',
              bookingNumber: 'HB-20261209-OTHER001',
              hospitalCenterId: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
              hospitalName: 'Other Tenant Hospital',
            }),
          ],
          3,
        );
      }
      // Recent: newest first by bookedAtUtc (client-side sort).
      return page([
        booking({ id: 'b-recent-new', bookingNumber: 'HB-20261209-RECENT2', bookedAtUtc: '2026-12-09T09:00:00Z' }),
        booking({ id: 'b-recent-old', bookingNumber: 'HB-20261209-RECENT1', bookedAtUtc: '2026-12-09T08:00:00Z' }),
        booking({
          id: 'b-recent-other',
          bookingNumber: 'HB-20261209-RECENT9',
          hospitalCenterId: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
          hospitalName: 'Other Tenant Hospital',
          bookedAtUtc: '2026-12-09T10:00:00Z',
        }),
      ]);
    });
    renderWithProviders(<TenantDashboardPage />);

    await screen.findByText('GreenLife Specialist Hospital');
    expect(screen.queryByText('Other Tenant Hospital')).toBeNull();
    expect(screen.queryByText('Tenant-less Hospital')).toBeNull();

    // Stat cards, in order: hospitals, active staff, today's bookings, pending refunds.
    const cards = screen.getAllByTestId('stat-card');
    expect(cards).toHaveLength(4);
    expect(cards[0]?.textContent).toContain('1');
    expect(cards[1]?.textContent).toContain('3');
    // Today's count is the filtered length (2), NOT the server totalCount (3).
    expect(cards[2]?.textContent).toContain('2');
    expect(cards[3]?.textContent).toContain('2');

    // Today's bookings: mine only, server order kept.
    expect(screen.getByText('HB-20261209-TODAY001')).toBeTruthy();
    expect(screen.getByText('HB-20261209-TODAY002')).toBeTruthy();
    expect(screen.queryByText('HB-20261209-OTHER001')).toBeNull();

    // Recent bookings: newest booked first, other tenant excluded.
    const recentNew = screen.getByText('HB-20261209-RECENT2');
    const recentOld = screen.getByText('HB-20261209-RECENT1');
    expect(recentNew.compareDocumentPosition(recentOld) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.queryByText('HB-20261209-RECENT9')).toBeNull();

    const { from, to } = cairoTodayBounds();
    await waitFor(() => {
      expect(mockDirectoryApi.listHospitals).toHaveBeenCalledWith({ pageNumber: 1, pageSize: 100 });
      expect(mockTenantStaffApi.listTenantStaff).toHaveBeenCalledWith({
        isActive: true,
        pageNumber: 1,
        pageSize: 1,
      });
      expect(mockTenantPaymentApi.listPayments).toHaveBeenCalledWith({
        statusFilter: 'RefundPending',
        pageNumber: 1,
        pageSize: 1,
      });
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        from,
        to,
        pageNumber: 1,
        pageSize: 100,
      });
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({ pageNumber: 1, pageSize: 50 });
    });
  });

  it('shows empty states when the tenant has nothing yet', async () => {
    mockDirectoryApi.listHospitals.mockResolvedValue(page([]));
    mockTenantStaffApi.listTenantStaff.mockResolvedValue(page([], 0));
    mockTenantPaymentApi.listPayments.mockResolvedValue(page([], 0));
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<TenantDashboardPage />);

    await screen.findByText('No hospitals belong to your organization yet.');
    expect(screen.getByText('No bookings today at your hospitals yet.')).toBeTruthy();
    expect(screen.getByText('No bookings at your hospitals yet.')).toBeTruthy();
    const cards = screen.getAllByTestId('stat-card');
    expect(cards).toHaveLength(4);
    for (const card of cards) expect(card.textContent).toContain('0');
  });

  it('shows the no-tenant state and calls no API when the session has no tenant', async () => {
    useAuthStore.getState().setSession({
      user: { id: '99999999-9999-9999-9999-999999999999', role: 'SuperAdmin', tenantId: null, patientId: null },
      accessToken: 'token',
      refreshToken: null,
      expiresAt: null,
    });
    renderWithProviders(<TenantDashboardPage />);

    await screen.findByText('This session has no tenant attached, so the dashboard cannot be shown.');
    expect(mockDirectoryApi.listHospitals).not.toHaveBeenCalled();
    expect(mockTenantStaffApi.listTenantStaff).not.toHaveBeenCalled();
    expect(mockTenantPaymentApi.listPayments).not.toHaveBeenCalled();
    expect(mockBookingsApi.listBookings).not.toHaveBeenCalled();
  });

  it('surfaces the server error code and message on failure', async () => {
    mockDirectoryApi.listHospitals.mockRejectedValue(
      new ApiError(403, 'You do not have permission.', { code: 'FORBIDDEN' }),
    );
    mockTenantStaffApi.listTenantStaff.mockResolvedValue(page([], 0));
    mockTenantPaymentApi.listPayments.mockResolvedValue(page([], 0));
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<TenantDashboardPage />);

    await screen.findByText('FORBIDDEN — You do not have permission.');
    expect(screen.getByRole('button', { name: 'Retry' })).toBeTruthy();
  });
});
