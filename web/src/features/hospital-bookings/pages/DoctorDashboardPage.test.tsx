import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest';
import { act, screen, waitFor } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { directoryApi } from '@/features/hospital-bookings/api/directoryApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import { consultationApi } from '@/features/consultation/api/consultationApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingResponse,
  ScheduleSlotResponse,
  VisitReportItemResponse,
} from '@/features/hospital-bookings/api/types';
import { DoctorDashboardPage } from './DoctorDashboardPage';
import { cairoTodayBounds } from './TenantDashboardPage';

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

// The page must never call the consultations endpoint: `GET
// /api/consultations` 404s with CONSULTANT_NOT_FOUND for a doctor
// with no consultant profile, so cases were removed from this
// dashboard entirely. The mock stays so the test below can prove
// the page never touches it — even when it would 404.
vi.mock('@/features/consultation/api/consultationApi', () => ({
  consultationApi: {
    listConsultations: vi.fn(),
    getConsultation: vi.fn(),
    acceptConsultation: vi.fn(),
    rejectConsultation: vi.fn(),
  },
  hasNextPage: (page: { pageNumber: number; totalPages: number }) => page.pageNumber < page.totalPages,
  hasPreviousPage: (page: { pageNumber: number; totalPages: number }) => page.pageNumber > 1,
}));

const mockDirectoryApi = vi.mocked(directoryApi);
const mockBookingsApi = vi.mocked(bookingsApi);
const mockVisitsApi = vi.mocked(visitsApi);
const mockConsultationApi = vi.mocked(consultationApi);

const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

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
    doctorUserId: DOCTOR_ID,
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

function visitReport(overrides: Partial<VisitReportItemResponse> = {}): VisitReportItemResponse {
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

function slot(overrides: Partial<ScheduleSlotResponse> = {}): ScheduleSlotResponse {
  return {
    id: 's-1',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    startAtUtc: '2026-12-09T14:00:00Z',
    endAtUtc: '2026-12-09T14:30:00Z',
    consultationFee: 150,
    status: 'Available',
    heldUntilUtc: null,
    ...overrides,
  };
}

function page<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  // The banner prefix (and date formatting) read the uiStore
  // language, not i18n directly — keep the store in sync, as the
  // real language toggle does (uiStore.setLanguage).
  useUiStore.getState().setLanguage('en');
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(doctorSession);
});

afterEach(() => {
  useAuthStore.getState().clearSession();
  vi.useRealTimers();
});

/**
 * Pump fake time in small steps until the text renders. One long
 * `advanceTimersByTimeAsync` does NOT flush React Query's chains:
 * each step needs its own `act` exit to flush, so advance 100ms at
 * a time.
 */
async function waitForText(text: string) {
  for (let i = 0; i < 20 && !screen.queryByText(text); i++) {
    await act(async () => {
      await vi.advanceTimersByTimeAsync(100);
    });
  }
  expect(screen.queryByText(text)).toBeTruthy();
}

describe('DoctorDashboardPage', () => {
  it('shows the doctor own day: today bookings, completed visits and upcoming slots', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(
      page([booking({ id: 'b-today-1', bookingNumber: 'HB-20261209-TODAY001' })], 1),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitReport()], 4));
    mockDirectoryApi.listSlots.mockResolvedValue(page([slot()], 1));
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('HB-20261209-TODAY001');

    // Stat cards, in order: today's bookings, completed visits, upcoming slots.
    const cards = screen.getAllByTestId('stat-card');
    expect(cards).toHaveLength(3);
    expect(cards[0]?.textContent).toContain('1');
    expect(cards[1]?.textContent).toContain('4');
    expect(cards[2]?.textContent).toContain('1');

    const { from, to } = cairoTodayBounds();
    await waitFor(() => {
      expect(mockBookingsApi.listBookings).toHaveBeenCalledWith({
        doctorUserId: DOCTOR_ID,
        from,
        to,
        pageNumber: 1,
        pageSize: 5,
      });
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith({
        doctorUserId: DOCTOR_ID,
        status: 'Completed',
        pageNumber: 1,
        pageSize: 1,
      });
      expect(mockDirectoryApi.listSlots).toHaveBeenCalledWith(
        expect.objectContaining({
          doctorUserId: DOCTOR_ID,
          pageNumber: 1,
          pageSize: 5,
        }),
      );
      const slotsCall = mockDirectoryApi.listSlots.mock.calls[0]?.[0];
      expect(typeof slotsCall?.from).toBe('string');
    });
  });

  it('renders fine for a doctor with no consultant profile: never calls /api/consultations', async () => {
    // The seeded doctor has no consultant profile, so the backend
    // answers GET /api/consultations with 404 CONSULTANT_NOT_FOUND.
    // The page must not call it at all, so it renders regardless.
    mockConsultationApi.listConsultations.mockRejectedValue(
      new ApiError(404, 'Consultant profile not found.', { code: 'CONSULTANT_NOT_FOUND' }),
    );
    mockBookingsApi.listBookings.mockResolvedValue(
      page([booking({ id: 'b-today-1', bookingNumber: 'HB-20261209-TODAY001' })], 1),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitReport()], 4));
    mockDirectoryApi.listSlots.mockResolvedValue(page([slot()], 1));
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('HB-20261209-TODAY001');
    expect(screen.getByText('My upcoming slots')).toBeTruthy();
    expect(mockConsultationApi.listConsultations).not.toHaveBeenCalled();
  });

  it('shows empty states when the doctor has nothing yet', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([], 0));
    mockDirectoryApi.listSlots.mockResolvedValue(page([]));
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('No bookings for you today.');
    expect(screen.getByText('No upcoming available slots.')).toBeTruthy();
  });

  it('shows the no-session state and calls no API when nobody is signed in', async () => {
    useAuthStore.getState().clearSession();
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('Sign in to view the dashboard.');
    expect(mockBookingsApi.listBookings).not.toHaveBeenCalled();
    expect(mockConsultationApi.listConsultations).not.toHaveBeenCalled();
    expect(mockVisitsApi.listVisitReports).not.toHaveBeenCalled();
    expect(mockDirectoryApi.listSlots).not.toHaveBeenCalled();
  });

  it('surfaces the server error code and message on failure', async () => {
    mockBookingsApi.listBookings.mockRejectedValue(
      new ApiError(403, 'Access denied.', { code: 'FORBIDDEN' }),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue(page([], 0));
    mockDirectoryApi.listSlots.mockResolvedValue(page([]));
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('FORBIDDEN — Access denied.');
    expect(screen.getByRole('button', { name: 'Retry' })).toBeTruthy();
  });

  it("today's bookings refetch every 30s so Reception's changes show up live; completed visits and upcoming slots do not poll", async () => {
    vi.useFakeTimers();
    mockBookingsApi.listBookings.mockResolvedValue(
      page([booking({ id: 'b-today-1', bookingNumber: 'HB-20261209-TODAY001' })], 1),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitReport()], 4));
    mockDirectoryApi.listSlots.mockResolvedValue(page([slot()], 1));
    renderWithProviders(<DoctorDashboardPage />);

    await waitForText('HB-20261209-TODAY001');
    expect(mockBookingsApi.listBookings).toHaveBeenCalledTimes(1);
    expect(mockVisitsApi.listVisitReports).toHaveBeenCalledTimes(1);
    expect(mockDirectoryApi.listSlots).toHaveBeenCalledTimes(1);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(mockBookingsApi.listBookings).toHaveBeenCalledTimes(2);
    expect(mockVisitsApi.listVisitReports).toHaveBeenCalledTimes(1);
    expect(mockDirectoryApi.listSlots).toHaveBeenCalledTimes(1);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(mockBookingsApi.listBookings).toHaveBeenCalledTimes(3);
    expect(mockVisitsApi.listVisitReports).toHaveBeenCalledTimes(1);
    expect(mockDirectoryApi.listSlots).toHaveBeenCalledTimes(1);
  });

  it('shows the doctor banner with his stored name (Dr. prefix, never doubled)', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([booking()], 1));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([visitReport()], 4));
    mockDirectoryApi.listSlots.mockResolvedValue(page([slot()], 1));
    renderWithProviders(<DoctorDashboardPage />);

    // The banner is the testid — the booking row shows the same name
    // text, so a bare text query would be ambiguous.
    const banner = await screen.findByTestId('doctor-banner-name');
    expect(banner.textContent).toBe('Dr. Tarek Mansour, MD');
  });

  it('a bare stored name gets the Dr. prefix on the banner', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(
      page([booking({ doctorName: 'Tarek Mansour' })], 1),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue(page([], 0));
    mockDirectoryApi.listSlots.mockResolvedValue(page([]));
    renderWithProviders(<DoctorDashboardPage />);

    const banner = await screen.findByTestId('doctor-banner-name');
    expect(banner.textContent).toBe('Dr. Tarek Mansour');
  });

  it('no banner when the doctor has no bookings or slots to take a name from', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([], 0));
    mockDirectoryApi.listSlots.mockResolvedValue(page([]));
    renderWithProviders(<DoctorDashboardPage />);

    await screen.findByText('No bookings for you today.');
    expect(screen.queryByTestId('doctor-banner-name')).toBeNull();
  });
});
