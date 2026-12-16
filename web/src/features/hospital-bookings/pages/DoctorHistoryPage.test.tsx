import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingResponse,
  VisitReportItemResponse,
} from '@/features/hospital-bookings/api/types';
import { DoctorHistoryPage } from './DoctorHistoryPage';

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

const mockVisitsApi = vi.mocked(visitsApi);
const mockBookingsApi = vi.mocked(bookingsApi);

const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

function visitRow(overrides: Partial<VisitReportItemResponse> = {}): VisitReportItemResponse {
  return {
    bookingId: 'b-visit-1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    departmentName: 'Cardiology Clinic',
    patientId: '44444444-4444-4444-4444-444444444444',
    patientName: 'Ahmed Ali',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    bookingType: 'WalkIn',
    priority: 'Normal',
    status: 'Completed',
    paymentMethod: 'Cash',
    paymentStatus: 'Paid',
    paidAmount: 150,
    scheduledStartUtc: '2026-12-09T10:00:00Z',
    bookedAtUtc: '2026-12-09T08:00:00Z',
    visitId: 'v1',
    diagnosis: 'Acute bronchitis',
    completedAtUtc: '2026-12-09T10:20:00Z',
    ...overrides,
  };
}

function cancelledBooking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'b-cancelled-1',
    bookingNumber: 'HB-20261208-C3D4E5F6',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    departmentName: 'Cardiology Clinic',
    scheduleSlotId: 's1',
    patientId: '44444444-4444-4444-4444-444444444444',
    patientName: 'Mona Ali',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    bookingType: 'Online',
    priority: 'Normal',
    status: 'Cancelled',
    paymentMethod: 'OnlineGateway',
    paymentStatus: 'RefundPending',
    paidAmount: 200,
    currency: 'EGP',
    paidAtUtc: '2026-12-08T09:00:00Z',
    scheduledStartUtc: '2026-12-08T11:00:00Z',
    scheduledEndUtc: '2026-12-08T11:30:00Z',
    bookedAtUtc: '2026-12-08T08:30:00Z',
    arrivedAtUtc: null,
    queueNumber: 3,
    referralSourceType: null,
    referralReferenceId: null,
    referralNotes: null,
    cancellationReason: 'Patient request',
    cancelledAtUtc: '2026-12-08T09:30:00Z',
    ...overrides,
  };
}

function page<T>(items: T[]): PagedResult<T> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(doctorSession);
});

afterEach(() => {
  useAuthStore.getState().clearSession();
});

describe('DoctorHistoryPage', () => {
  it('merges completed visits and cancelled bookings, newest close first, scoped to the session doctor', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitRow()]));
    mockBookingsApi.listBookings.mockResolvedValue(page([cancelledBooking()]));
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText('HB-20261208-C3D4E5F6')).toBeTruthy();
    expect(screen.getByText('Acute bronchitis')).toBeTruthy();
    // The visit (closed 2026-12-09) sorts before the cancelled booking (closed 2026-12-08).
    const rows = screen.getAllByRole('row').slice(1);
    expect(rows[0]?.textContent).toContain('HB-20261209-A1B2C3D4');
    expect(rows[1]?.textContent).toContain('HB-20261208-C3D4E5F6');

    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith({
        doctorUserId: DOCTOR_ID,
        status: 'Completed',
        pageNumber: 1,
        pageSize: 20,
      });
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        doctorUserId: DOCTOR_ID,
        status: 'Cancelled',
        pageNumber: 1,
        pageSize: 20,
      });
    });
  });

  it('drops a Completed report row with no visit attached', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(
      page([visitRow({ visitId: null, diagnosis: null, completedAtUtc: null })]),
    );
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('No closed work yet');
    expect(screen.queryByText('HB-20261209-A1B2C3D4')).toBeNull();
  });

  it('completed filter shows only visits', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitRow()]));
    mockBookingsApi.listBookings.mockResolvedValue(page([cancelledBooking()]));
    const user = userEvent.setup();
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('doctor-history-filter-visit'));

    await waitFor(() => {
      expect(screen.queryByText('HB-20261208-C3D4E5F6')).toBeNull();
    });
    expect(screen.getByText('HB-20261209-A1B2C3D4')).toBeTruthy();
  });

  it('cancelled filter shows only cancelled bookings', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitRow()]));
    mockBookingsApi.listBookings.mockResolvedValue(page([cancelledBooking()]));
    const user = userEvent.setup();
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('doctor-history-filter-cancelled'));

    await waitFor(() => {
      expect(screen.queryByText('HB-20261209-A1B2C3D4')).toBeNull();
    });
    expect(screen.getByText('HB-20261208-C3D4E5F6')).toBeTruthy();
  });

  it('links each row to the booking detail', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitRow()]));
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<DoctorHistoryPage />);

    const link = await screen.findByRole('link', {
      name: 'Open booking HB-20261209-A1B2C3D4',
    });
    expect(link.getAttribute('href')).toBe('/app/hospital-bookings/bookings/b-visit-1');
  });

  it('shows the empty state when the doctor has no closed work', async () => {
    mockVisitsApi.listVisitReports.mockResolvedValue(page([]));
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('No closed work yet');
    expect(screen.getByText('You have no completed visits and no cancelled bookings yet.')).toBeTruthy();
  });

  it('surfaces the server error code and message on failure', async () => {
    mockVisitsApi.listVisitReports.mockRejectedValue(
      new ApiError(404, 'Booking could not be found.', { code: 'RESOURCE_NOT_FOUND' }),
    );
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('RESOURCE_NOT_FOUND — Booking could not be found.');
    expect(screen.getByRole('button', { name: 'Retry' })).toBeTruthy();
  });

  it('shows the no-session state when nobody is signed in', async () => {
    useAuthStore.getState().clearSession();
    renderWithProviders(<DoctorHistoryPage />);

    await screen.findByText('Sign in to view your history.');
    expect(mockVisitsApi.listVisitReports).not.toHaveBeenCalled();
    expect(mockBookingsApi.listBookings).not.toHaveBeenCalled();
  });
});
