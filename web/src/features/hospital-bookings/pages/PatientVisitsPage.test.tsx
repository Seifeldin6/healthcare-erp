import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { visitsExtraLocale } from '@/shared/i18n/locales/modules/visitsExtra';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingResponse,
  HospitalVisitSummaryResponse,
  VisitPrintResponse,
  VisitReportItemResponse,
} from '@/features/hospital-bookings/api/types';
import { PatientVisitsPage } from './PatientVisitsPage';

vi.mock('@/features/hospital-bookings/api/bookingsApi', () => ({
  bookingsApi: {
    listBookings: vi.fn(),
  },
}));

vi.mock('@/features/hospital-bookings/api/visitsApi', () => ({
  visitsApi: {
    completeVisit: vi.fn(),
    addPrescriptionItem: vi.fn(),
    updatePrescriptionItem: vi.fn(),
    deletePrescriptionItem: vi.fn(),
    printVisit: vi.fn(),
    printVisitPdf: vi.fn(),
    printPrescription: vi.fn(),
    printPrescriptionPdf: vi.fn(),
    listPatientVisits: vi.fn(),
    listVisitReports: vi.fn(),
    getResearchAnalytics: vi.fn(),
  },
}));

const mockBookingsApi = vi.mocked(bookingsApi);
const mockVisitsApi = vi.mocked(visitsApi);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';

const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const OTHER_DOCTOR_ID = '99999999-9999-9999-9999-999999999999';
const PATIENT_A_ID = '11111111-1111-1111-1111-111111111111';
const PATIENT_B_ID = '22222222-2222-2222-2222-222222222222';

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

// GET /patients/{id}/visits is HospitalClinicalRead (Doctor / Nurse):
// the free-text lookup is the Nurse's view.
const nurseSession: Session = {
  user: { id: 'nurse-1', role: 'Nurse', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

function booking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'b1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
    departmentName: 'Cardiology Clinic',
    scheduleSlotId: null,
    patientId: PATIENT_A_ID,
    patientName: 'Ahmed Ali',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    bookingType: 'WalkIn',
    priority: 'Normal',
    status: 'Confirmed',
    paymentMethod: 'Cash',
    paymentStatus: 'Paid',
    paidAmount: 0,
    currency: 'EGP',
    paidAtUtc: '2026-12-09T10:00:00Z',
    scheduledStartUtc: '2026-12-09T10:00:00Z',
    scheduledEndUtc: '2026-12-09T10:30:00Z',
    bookedAtUtc: '2026-12-09T09:00:00Z',
    arrivedAtUtc: null,
    queueNumber: 1,
    referralSourceType: null,
    referralReferenceId: null,
    referralNotes: null,
    cancellationReason: null,
    cancelledAtUtc: null,
    ...overrides,
  };
}

function reportRow(overrides: Partial<VisitReportItemResponse> = {}): VisitReportItemResponse {
  return {
    bookingId: 'b1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
    departmentName: 'Cardiology Clinic',
    patientId: PATIENT_A_ID,
    patientName: 'Ahmed Ali',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    bookingType: 'WalkIn',
    priority: 'Normal',
    status: 'Completed',
    paymentMethod: 'Cash',
    paymentStatus: 'Paid',
    paidAmount: 0,
    scheduledStartUtc: '2026-12-09T10:00:00Z',
    bookedAtUtc: '2026-12-09T09:00:00Z',
    visitId: 'v1',
    diagnosis: 'Acute bronchitis',
    completedAtUtc: '2026-12-09T10:20:00Z',
    ...overrides,
  };
}

function summary(overrides: Partial<HospitalVisitSummaryResponse> = {}): HospitalVisitSummaryResponse {
  return {
    visitId: 'v1',
    bookingId: 'b1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    visitDateUtc: '2026-12-09T10:20:00Z',
    completedAtUtc: '2026-12-09T10:20:00Z',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentName: 'Cardiology Clinic',
    doctorUserId: '88888888-8888-8888-8888-888888888888',
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    diagnosis: 'Acute bronchitis',
    clinicalNotes: 'Chest clear',
    prescription: {
      id: 'rx1',
      prescriptionNumber: 'RXH-20261209-A1B2C3D4',
      diagnosisSummary: 'Acute bronchitis',
      generalInstructions: 'Rest and fluids',
      followUpDateUtc: '2026-12-16T10:00:00Z',
      issuedAtUtc: '2026-12-09T10:20:00Z',
      items: [],
    },
    ...overrides,
  };
}

function page<T>(items: T[]): PagedResult<T> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

function printPayload(): VisitPrintResponse {
  return {
    visitId: 'v1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalName: 'GreenLife Specialist Hospital',
    hospitalAddress: '15 El-Tahrir St, Cairo',
    hospitalPhone: '+20225550100',
    departmentName: 'Cardiology Clinic',
    roomNumber: 'C-101',
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    patientId: PATIENT_ID,
    patientName: 'Ahmed Ali',
    visitDateUtc: '2026-12-09T10:20:00Z',
    completedAtUtc: '2026-12-09T10:20:00Z',
    chiefComplaint: 'Cough for 3 days',
    diagnosis: 'Acute bronchitis',
    clinicalNotes: 'Chest clear',
    vitalsJson: null,
    prescriptionNumber: 'RXH-20261209-A1B2C3D4',
    generalInstructions: 'Rest and fluids',
    followUpDateUtc: '2026-12-16T10:00:00Z',
    prescriptionItems: [],
  };
}

beforeEach(async () => {
  i18n.addResourceBundle('en', 'translation', { visitsExtra: visitsExtraLocale.en }, true, true);
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  useAuthStore.getState().setSession(nurseSession);
});

describe('PatientVisitsPage', () => {
  it('lists a patient visits after entering the patient id', async () => {
    mockVisitsApi.listPatientVisits.mockResolvedValue(page([summary()]));
    const user = userEvent.setup();
    renderWithProviders(<PatientVisitsPage />);

    expect(screen.getByText('Enter the patient ID (patient profile ID) to list their visits.')).toBeTruthy();
    await user.type(
      screen.getByLabelText('Patient ID'),
      PATIENT_ID,
    );
    await user.click(screen.getByRole('button', { name: 'Search' }));

    await waitFor(() => {
      expect(mockVisitsApi.listPatientVisits).toHaveBeenCalledWith(PATIENT_ID, {
        pageNumber: 1,
        pageSize: 20,
      });
    });
    await screen.findByText('Acute bronchitis');
    expect(screen.getByText('HB-20261209-A1B2C3D4')).toBeTruthy();
    expect(screen.getByText('RXH-20261209-A1B2C3D4')).toBeTruthy();
  });

  it('prefills the field and auto-runs the search from the patientId query parameter', async () => {
    mockVisitsApi.listPatientVisits.mockResolvedValue(page([summary()]));
    renderWithProviders(<PatientVisitsPage />, {
      route: `/app/hospital-bookings/patient-visits?patientId=${PATIENT_ID}`,
    });

    // No typing needed: the deep link runs the search on load.
    await waitFor(() => {
      expect(mockVisitsApi.listPatientVisits).toHaveBeenCalledWith(PATIENT_ID, {
        pageNumber: 1,
        pageSize: 20,
      });
    });
    await screen.findByText('Acute bronchitis');
    const input = screen.getByLabelText(
      'Patient ID',
    ) as HTMLInputElement;
    expect(input.value).toBe(PATIENT_ID);
  });

  it('shows the empty state when the patient has no visits', async () => {
    mockVisitsApi.listPatientVisits.mockResolvedValue(page([]));
    const user = userEvent.setup();
    renderWithProviders(<PatientVisitsPage />);

    await user.type(
      screen.getByLabelText('Patient ID'),
      PATIENT_ID,
    );
    await user.click(screen.getByRole('button', { name: 'Search' }));

    await screen.findByText('No visits');
  });

  it('a Nurse (outside HospitalVisitPrint) gets no print column', async () => {
    mockVisitsApi.listPatientVisits.mockResolvedValue(page([summary()]));
    const user = userEvent.setup();
    renderWithProviders(<PatientVisitsPage />);

    await user.type(screen.getByLabelText('Patient ID'), PATIENT_ID);
    await user.click(screen.getByRole('button', { name: 'Search' }));
    await screen.findByText('Acute bronchitis');

    expect(screen.queryByRole('button', { name: 'Print' })).toBeNull();
    expect(screen.queryByRole('columnheader', { name: 'Print' })).toBeNull();
  });

  it('explains a 403 (no active care relationship) instead of a generic error', async () => {
    mockVisitsApi.listPatientVisits.mockRejectedValue(
      new ApiError(403, 'Clinical history is available only to the doctor or nurse handling an active booking for this patient.', {
        code: 'FORBIDDEN',
      }),
    );
    const user = userEvent.setup();
    renderWithProviders(<PatientVisitsPage />);

    await user.type(screen.getByLabelText('Patient ID'), PATIENT_ID);
    await user.click(screen.getByRole('button', { name: 'Search' }));

    await screen.findByText(
      'Clinical history is available only to the doctor or nurse handling an active booking for this patient (until 30 days after the visit).',
    );
  });

  it('a 403 that is not the care-relationship check keeps its own message', async () => {
    mockVisitsApi.listPatientVisits.mockRejectedValue(
      new ApiError(403, 'Subscription inactive', { code: 'SUBSCRIPTION_INACTIVE' }),
    );
    const user = userEvent.setup();
    renderWithProviders(<PatientVisitsPage />);

    await user.type(screen.getByLabelText('Patient ID'), PATIENT_ID);
    await user.click(screen.getByRole('button', { name: 'Search' }));

    await screen.findByText(i18n.t('ui.errors.subscriptionInactive'));
    expect(
      screen.queryByText(
        'Clinical history is available only to the doctor or nurse handling an active booking for this patient (until 30 days after the visit).',
      ),
    ).toBeNull();
  });

  it('a Doctor whose patient list fails to load sees the error and can retry', async () => {
    mockBookingsApi.listBookings.mockRejectedValueOnce(new ApiError(500, 'Server error'));
    mockBookingsApi.listBookings.mockResolvedValue(page([booking()]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([reportRow()]));
    const user = userEvent.setup();
    useAuthStore.getState().setSession(doctorSession);
    renderWithProviders(<PatientVisitsPage />);

    await screen.findByText(/Your patient list could not be loaded\./);
    await user.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => {
      expect(screen.queryByText(/Your patient list could not be loaded\./)).toBeNull();
    });
    await user.click(screen.getByRole('combobox'));
    expect(await screen.findByText('Ahmed Ali')).toBeTruthy();
  });

  it('a Doctor prints his own visit from its row', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([booking()]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([reportRow()]));
    mockVisitsApi.listPatientVisits.mockResolvedValue(page([summary({ doctorUserId: DOCTOR_ID })]));
    mockVisitsApi.printVisit.mockResolvedValue(printPayload());
    const user = userEvent.setup();
    useAuthStore.getState().setSession(doctorSession);
    renderWithProviders(<PatientVisitsPage />);

    await user.click(screen.getByRole('combobox'));
    await user.click(await screen.findByText('Ahmed Ali'));
    await screen.findByText('Acute bronchitis');

    await user.click(screen.getByRole('button', { name: 'Print' }));
    // The visit has a prescription: all four print actions are offered.
    expect(await screen.findByRole('menuitem', { name: 'Print prescription' })).toBeTruthy();
    expect(screen.getByRole('menuitem', { name: 'Download prescription (PDF)' })).toBeTruthy();
    expect(screen.getByRole('menuitem', { name: 'Download visit report (PDF)' })).toBeTruthy();
    await user.click(screen.getByRole('menuitem', { name: 'Print visit report' }));
    expect(mockVisitsApi.printVisit).toHaveBeenCalledWith('v1');
    await screen.findByText('Print visit');
    // The prescription number now appears twice: the table row and the print sheet.
    expect(screen.getAllByText('RXH-20261209-A1B2C3D4').length).toBe(2);
  });

  it('a Doctor picks only from his own patients (picker is scoped by doctorUserId)', async () => {
    // The mocks simulate the server: a doctorUserId-scoped query returns
    // only that doctor's rows, so the picker can only ever list his
    // patients. A cancelled booking still counts as his patient.
    mockBookingsApi.listBookings.mockImplementation((query) =>
      Promise.resolve(
        page(
          query?.doctorUserId === DOCTOR_ID
            ? [
                booking({ id: 'b-a', patientId: PATIENT_A_ID, patientName: 'Ahmed Ali' }),
                booking({
                  id: 'b-a2',
                  patientId: PATIENT_A_ID,
                  patientName: 'Ahmed Ali',
                  status: 'Cancelled',
                  bookingNumber: 'HB-20261209-XXXXXXX1',
                }),
              ]
            : [booking({ id: 'b-b', patientId: PATIENT_B_ID, patientName: 'Sara Hassan' })],
        ),
      ),
    );
    mockVisitsApi.listVisitReports.mockImplementation((query) =>
      Promise.resolve(
        page(
          query?.doctorUserId === DOCTOR_ID
            ? [reportRow({ patientId: PATIENT_A_ID, patientName: 'Ahmed Ali' })]
            : [reportRow({ patientId: PATIENT_B_ID, patientName: 'Sara Hassan' })],
        ),
      ),
    );
    const user = userEvent.setup();
    useAuthStore.getState().setSession(doctorSession);
    renderWithProviders(<PatientVisitsPage />);

    // No free-text patient ID for the Doctor — the picker replaces it.
    expect(screen.queryByLabelText('Patient ID')).toBeNull();
    expect(screen.getByText('You only see your own patients and their visits with you.')).toBeTruthy();
    await user.click(screen.getByRole('combobox'));
    await screen.findByText('Ahmed Ali');
    expect(screen.queryByText('Sara Hassan')).toBeNull();
    expect(mockBookingsApi.listBookings).toHaveBeenCalledWith(
      expect.objectContaining({ doctorUserId: DOCTOR_ID, pageSize: 100 }),
    );
    expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
      expect.objectContaining({ doctorUserId: DOCTOR_ID, status: 'Completed', pageSize: 100 }),
    );
  });

  it('a Doctor sees only his own visits for a picked patient', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([booking()]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([reportRow()]));
    mockVisitsApi.listPatientVisits.mockResolvedValue(
      page([
        summary(),
        summary({
          visitId: 'v-other',
          bookingId: 'b-other',
          bookingNumber: 'HB-20261209-OTHERDOC',
          doctorUserId: OTHER_DOCTOR_ID,
          doctorName: 'Dr. Other',
          diagnosis: 'Other doctor diagnosis',
        }),
      ]),
    );
    const user = userEvent.setup();
    useAuthStore.getState().setSession(doctorSession);
    renderWithProviders(<PatientVisitsPage />);

    await user.click(screen.getByRole('combobox'));
    await user.click(await screen.findByText('Ahmed Ali'));

    await waitFor(() => {
      expect(mockVisitsApi.listPatientVisits).toHaveBeenCalledWith(PATIENT_A_ID, {
        pageNumber: 1,
        pageSize: 100,
      });
    });
    await screen.findByText('Acute bronchitis');
    expect(screen.queryByText('Other doctor diagnosis')).toBeNull();
    expect(screen.queryByText('HB-20261209-OTHERDOC')).toBeNull();
  });

  it('a Doctor deep-linking a non-patient sees the empty state, never another doctor’s data', async () => {
    mockBookingsApi.listBookings.mockResolvedValue(page([booking()]));
    mockVisitsApi.listVisitReports.mockResolvedValue(page([reportRow()]));
    mockVisitsApi.listPatientVisits.mockResolvedValue(
      page([
        summary({
          visitId: 'v-other',
          bookingId: 'b-other',
          bookingNumber: 'HB-20261209-OTHERDOC',
          doctorUserId: OTHER_DOCTOR_ID,
          doctorName: 'Dr. Other',
          diagnosis: 'Other doctor diagnosis',
        }),
      ]),
    );
    useAuthStore.getState().setSession(doctorSession);
    renderWithProviders(<PatientVisitsPage />, {
      route: `/app/hospital-bookings/patient-visits?patientId=${PATIENT_B_ID}`,
    });

    await waitFor(() => {
      expect(mockVisitsApi.listPatientVisits).toHaveBeenCalledWith(PATIENT_B_ID, {
        pageNumber: 1,
        pageSize: 100,
      });
    });
    await screen.findByText('No visits with you');
    expect(screen.queryByText('Other doctor diagnosis')).toBeNull();
    expect(screen.queryByText('HB-20261209-OTHERDOC')).toBeNull();
    // The deep-linked id is not his patient, so it never joins the
    // picker: the picker shows no selection for it.
    expect((screen.getByRole('combobox') as HTMLInputElement).value).toBe('');
  });
});
