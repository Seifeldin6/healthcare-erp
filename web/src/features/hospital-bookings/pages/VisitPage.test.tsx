import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { visitsExtraLocale } from '@/shared/i18n/locales/modules/visitsExtra';
import { thermalPrintLocale } from '@/shared/i18n/locales/modules/thermalPrint';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { visitsApi, type PrintableDocument } from '@/features/hospital-bookings/api/visitsApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import type {
  BookingDetailResponse,
  BookingResponse,
  BookingStatus,
  ClinicalVisitResponse,
  HospitalVisitSummaryResponse,
  VisitPrescriptionDto,
  VisitPrintResponse,
  VisitReportItemResponse,
} from '@/features/hospital-bookings/api/types';
import { VisitPage } from './VisitPage';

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
vi.mock('@/features/reports/api/reportsApi', () => ({ saveBlob: vi.fn() }));
vi.mock('@/features/hospital-bookings/api/bookingsApi', () => ({
  bookingsApi: { getBooking: vi.fn() },
}));

const mockVisitsApi = vi.mocked(visitsApi);
const mockBookingsApi = vi.mocked(bookingsApi);
const mockSaveBlob = vi.mocked(saveBlob);

const BOOKING_ID = 'b1';
const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const OTHER_DOCTOR_ID = '99999999-9999-9999-9999-999999999999';

function session(role: string, id: string = DOCTOR_ID): Session {
  return {
    user: { id, role, tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };
}

function bookingDetail(
  status: BookingStatus = 'CheckedIn',
  overrides: Partial<BookingResponse> = {},
): BookingDetailResponse {
  return {
    booking: {
      id: BOOKING_ID,
      bookingNumber: 'HB-20261209-A1B2C3D4',
      hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      hospitalName: 'GreenLife Specialist Hospital',
      departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
      departmentName: 'Cardiology Clinic',
      scheduleSlotId: null,
      patientId: '44444444-4444-4444-4444-444444444444',
      patientName: 'Ahmed Ali',
      doctorUserId: '88888888-8888-8888-8888-888888888888',
      doctorName: 'Dr. Tarek Mansour, MD',
      specialty: 'Cardiology',
      bookingType: 'WalkIn',
      priority: 'Normal',
      status,
      paymentMethod: 'Cash',
      paymentStatus: 'Paid',
      paidAmount: 150,
      currency: 'EGP',
      paidAtUtc: '2026-12-09T09:00:00Z',
      scheduledStartUtc: '2026-12-09T10:00:00Z',
      scheduledEndUtc: '2026-12-09T10:30:00Z',
      bookedAtUtc: '2026-12-09T08:00:00Z',
      arrivedAtUtc: '2026-12-09T09:55:00Z',
      queueNumber: 1,
      referralSourceType: null,
      referralReferenceId: null,
      referralNotes: null,
      cancellationReason: null,
      cancelledAtUtc: null,
      ...overrides,
    },
    history: [],
  };
}

function prescription(items: VisitPrescriptionDto['items'] = []): VisitPrescriptionDto {
  return {
    id: 'rx1',
    prescriptionNumber: 'RXH-20261209-A1B2C3D4',
    diagnosisSummary: 'Acute bronchitis',
    generalInstructions: 'Rest and fluids',
    followUpDateUtc: '2026-12-16T10:00:00Z',
    issuedAtUtc: '2026-12-09T10:20:00Z',
    items,
  };
}

function visit(overrides: Partial<ClinicalVisitResponse> = {}): ClinicalVisitResponse {
  return {
    id: 'v1',
    bookingId: BOOKING_ID,
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    patientId: '44444444-4444-4444-4444-444444444444',
    doctorUserId: '88888888-8888-8888-8888-888888888888',
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    chiefComplaint: 'Cough for 3 days',
    diagnosis: 'Acute bronchitis',
    clinicalNotes: 'Chest clear',
    vitalsJson: '{"bp":"120/80","pulseBpm":72,"tempC":37}',
    visitedAtUtc: '2026-12-09T10:20:00Z',
    completedAtUtc: '2026-12-09T10:20:00Z',
    isCompleted: true,
    prescription: prescription(),
    ...overrides,
  };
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
    patientId: '44444444-4444-4444-4444-444444444444',
    patientName: 'Ahmed Ali',
    visitDateUtc: '2026-12-09T10:20:00Z',
    completedAtUtc: '2026-12-09T10:20:00Z',
    chiefComplaint: 'Cough for 3 days',
    diagnosis: 'Acute bronchitis',
    clinicalNotes: 'Chest clear',
    vitalsJson: '{"bp":"120/80","pulseBpm":72,"tempC":37}',
    prescriptionNumber: 'RXH-20261209-A1B2C3D4',
    generalInstructions: 'Rest and fluids',
    followUpDateUtc: '2026-12-16T10:00:00Z',
    prescriptionItems: [
      {
        id: 'i1',
        medicationName: 'Amoxicillin',
        dosage: '500mg',
        frequency: '3x daily',
        duration: '7 days',
        instructions: 'After meals',
      },
    ],
  };
}

function reportRow(): VisitReportItemResponse {
  return {
    bookingId: BOOKING_ID,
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
  };
}

function historySummary(
  overrides: Partial<HospitalVisitSummaryResponse> = {},
): HospitalVisitSummaryResponse {
  return {
    visitId: 'v1',
    bookingId: BOOKING_ID,
    bookingNumber: 'HB-20261209-A1B2C3D4',
    visitDateUtc: '2026-12-09T10:20:00Z',
    completedAtUtc: '2026-12-09T10:20:00Z',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    hospitalName: 'GreenLife Specialist Hospital',
    departmentName: 'Cardiology Clinic',
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    diagnosis: 'Acute bronchitis',
    clinicalNotes: 'Chest clear',
    prescription: prescription(),
    ...overrides,
  };
}

function prescriptionDocument(): PrintableDocument {
  return {
    documentType: 'Prescription',
    documentNumber: 'RXH-20261209-A1B2C3D4',
    title: 'Prescription',
    issuedAtUtc: '2026-12-09T10:20:00Z',
    organizationName: 'GreenLife Specialist Hospital',
    organizationAddress: '15 El-Tahrir St, Cairo',
    organizationPhone: '+20225550100',
    sections: [
      {
        heading: null,
        fields: [
          { label: 'Patient', value: 'Ahmed Ali' },
          { label: 'Doctor', value: 'Dr. Tarek Mansour, MD - Cardiology' },
          { label: 'Diagnosis', value: 'Acute bronchitis' },
        ],
      },
      {
        heading: 'Prescription',
        fields: [{ label: 'Amoxicillin', value: '500mg, 3x daily, 7 days, After meals' }],
      },
    ],
    footerText: 'Rest and fluids',
    thermalColumns: 48,
    thermalLines: [
      { text: 'GreenLife Specialist Hospital', align: 'center', bold: true },
      { text: 'No: RXH-20261209-A1B2C3D4', align: 'center', bold: false },
    ],
    letterhead: null,
  };
}

beforeEach(async () => {
  // English in tests: shared keys (common.*) and the
  // hospitalBookings.* keys render English. The visitsExtra module is
  // registered by the app's locale files; add it here so the test does
  // not depend on that wiring.
  // The shared PrintableDocument preview uses the thermalPrint module.
  i18n.addResourceBundle(
    'en',
    'translation',
    { visitsExtra: visitsExtraLocale.en, thermalPrint: thermalPrintLocale.en },
    true,
    true,
  );
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  mockBookingsApi.getBooking.mockResolvedValue(bookingDetail());
  // The backend admits only the booking's own doctor (HospitalClinicalWrite).
  useAuthStore.getState().setSession(session('Doctor'));
});

async function completeVisitFlow(user: ReturnType<typeof userEvent.setup>) {
  await screen.findByText('Record visit');
  await user.type(screen.getByLabelText(/Diagnosis/), 'Acute bronchitis');
  await user.click(screen.getByRole('button', { name: 'Complete visit' }));
  await screen.findByText('Recorded visit');
}

function renderVisit() {
  return renderWithProviders(
    <Routes>
      <Route path="/app/hospital-bookings/bookings/:id/visit" element={<VisitPage />} />
    </Routes>,
    { route: `/app/hospital-bookings/bookings/${BOOKING_ID}/visit` },
  );
}

describe('VisitPage', () => {
  it('completes a checked-in visit with no prescription items (A19) and shows the visit', async () => {
    mockVisitsApi.completeVisit.mockResolvedValue(visit());
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText('Record visit');
    await user.type(
      screen.getByLabelText(/Diagnosis/),
      'Acute bronchitis',
    );
    await user.type(screen.getByLabelText(/Blood pressure/), '120/80');
    await user.click(screen.getByRole('button', { name: 'Complete visit' }));

    await waitFor(() => {
      expect(mockVisitsApi.completeVisit).toHaveBeenCalledWith(BOOKING_ID, {
        diagnosis: 'Acute bronchitis',
        chiefComplaint: null,
        clinicalNotes: null,
        vitalsJson: '{"bp":"120/80"}',
        generalInstructions: null,
        followUpDateUtc: null,
        prescriptionItems: [],
      });
    });
    await screen.findByText('Recorded visit');
    expect(screen.getByText('Acute bronchitis')).toBeTruthy();
  });

  it('gates the form on booking status: a Confirmed online booking must check in first', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(bookingDetail('Confirmed', { bookingType: 'Online' }));
    renderVisit();

    await screen.findByText('The patient must be checked in before the visit can be completed.');
    expect(
      screen.queryByRole('button', { name: 'Complete visit' }),
    ).toBeNull();
    expect(mockVisitsApi.completeVisit).not.toHaveBeenCalled();
  });

  it('maps a 409 CONFLICT to the already-recorded message', async () => {
    mockVisitsApi.completeVisit.mockRejectedValue(
      new ApiError(409, 'Visit already exists', { code: 'CONFLICT' }),
    );
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText('Record visit');
    await user.type(
      screen.getByLabelText(/Diagnosis/),
      'Acute bronchitis',
    );
    await user.click(screen.getByRole('button', { name: 'Complete visit' }));

    await screen.findByText('A visit has already been recorded for this booking.');
  });

  it('adds and deletes prescription items on the created visit', async () => {
    mockVisitsApi.completeVisit.mockResolvedValue(visit());
    mockVisitsApi.addPrescriptionItem.mockResolvedValue(
      prescription([
        {
          id: 'i1',
          medicationName: 'Amoxicillin',
          dosage: '500mg',
          frequency: '3x daily',
          duration: '7 days',
          instructions: 'After meals',
        },
      ]),
    );
    mockVisitsApi.deletePrescriptionItem.mockResolvedValue(prescription([]));
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText('Record visit');
    await user.type(
      screen.getByLabelText(/Diagnosis/),
      'Acute bronchitis',
    );
    await user.click(screen.getByRole('button', { name: 'Complete visit' }));
    await screen.findByText('Recorded visit');

    // Add an item.
    await user.click(screen.getByRole('button', { name: 'Add medicine' }));
    // The dialog title collides with the add button text now that the
    // keys resolve — assert on the dialog heading instead.
    await screen.findByRole('heading', { name: 'Add medicine' });
    await user.type(
      screen.getByLabelText(/Medicine name/),
      'Amoxicillin',
    );
    await user.type(screen.getByLabelText(/Dosage/), '500mg');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => {
      expect(mockVisitsApi.addPrescriptionItem).toHaveBeenCalledWith('v1', {
        medicationName: 'Amoxicillin',
        dosage: '500mg',
        frequency: null,
        duration: null,
        instructions: null,
      });
    });
    await screen.findByText('Amoxicillin');

    // Delete it (confirm dialog).
    await user.click(screen.getByRole('button', { name: 'Delete' }));
    // Same collision as the add title: the confirm title is a heading.
    await screen.findByRole('heading', { name: 'Delete medicine' });
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => {
      expect(mockVisitsApi.deletePrescriptionItem).toHaveBeenCalledWith('v1', 'i1');
    });
  });

  it('loads the print payload and shows the print sheet', async () => {
    mockVisitsApi.completeVisit.mockResolvedValue(visit());
    mockVisitsApi.printVisit.mockResolvedValue(printPayload());
    const user = userEvent.setup();
    renderVisit();
    await completeVisitFlow(user);

    await user.click(screen.getByRole('button', { name: 'Print' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Print visit report' }));
    await screen.findByText('Print visit');
    expect(mockVisitsApi.printVisit).toHaveBeenCalledWith('v1');
    // The prescription number appears twice: the completed-visit card and the print sheet.
    expect(screen.getAllByText('RXH-20261209-A1B2C3D4').length).toBe(2);
    // The visit fixture's prescription has no items — the item comes only
    // from the print payload, rendered as one joined line per item.
    expect(screen.getByText(/Amoxicillin/)).toBeTruthy();
  });

  it('a Confirmed walk-in already paid at the desk can be completed (handler rule)', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(
      bookingDetail('Confirmed', { bookingType: 'WalkIn', paymentStatus: 'Paid' }),
    );
    renderVisit();

    await screen.findByText('Record visit');
    expect(screen.getByRole('button', { name: 'Complete visit' })).toBeTruthy();
  });

  it('a Confirmed walk-in not yet paid must check in first', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(
      bookingDetail('Confirmed', { bookingType: 'WalkIn', paymentStatus: 'Pending' }),
    );
    renderVisit();

    await screen.findByText('The patient must be checked in before the visit can be completed.');
    expect(screen.queryByRole('button', { name: 'Complete visit' })).toBeNull();
  });

  it('another doctor sees no form and no print action (only the treating doctor may act)', async () => {
    useAuthStore.getState().setSession(session('Doctor', OTHER_DOCTOR_ID));
    renderVisit();

    await screen.findByText(
      'Only the treating doctor of this booking can record its visit, edit its prescription or print it.',
    );
    expect(screen.queryByText('Record visit')).toBeNull();
    expect(screen.queryByRole('button', { name: 'Complete visit' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Print' })).toBeNull();
  });

  it('a TenantAdmin (outside HospitalClinicalWrite) sees no form', async () => {
    useAuthStore.getState().setSession(session('TenantAdmin', 'admin-1'));
    renderVisit();

    await screen.findByText(
      'Only the treating doctor of this booking can record its visit, edit its prescription or print it.',
    );
    expect(screen.queryByRole('button', { name: 'Complete visit' })).toBeNull();
  });

  it('prints the prescription document on screen, A4 page and thermal layouts', async () => {
    mockVisitsApi.completeVisit.mockResolvedValue(visit());
    mockVisitsApi.printPrescription.mockResolvedValue(prescriptionDocument());
    const user = userEvent.setup();
    renderVisit();
    await completeVisitFlow(user);

    await user.click(screen.getByRole('button', { name: 'Print' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Print prescription' }));
    await screen.findByRole('heading', { name: /Print preview/ });
    // 80 mm paper = 48 characters per thermal line.
    expect(mockVisitsApi.printPrescription).toHaveBeenCalledWith('v1', 48);
    // A4 page: the sections as the server sent them, medicines as entered
    // (the dialog also mounts a print-only copy, hence getAll).
    expect((await screen.findAllByText('Amoxicillin')).length).toBeGreaterThan(0);
    expect(screen.getAllByText('500mg, 3x daily, 7 days, After meals').length).toBeGreaterThan(0);
    expect(screen.getAllByText('Rest and fluids').length).toBeGreaterThan(0);

    // Thermal roll: the server's ready lines; 58 mm paper asks for 32 columns.
    await user.click(screen.getByRole('button', { name: 'Thermal roll' }));
    expect((await screen.findAllByText('No: RXH-20261209-A1B2C3D4')).length).toBeGreaterThan(0);
    await user.click(screen.getByRole('button', { name: '58 mm' }));
    await waitFor(() => {
      expect(mockVisitsApi.printPrescription).toHaveBeenCalledWith('v1', 32);
    });
  });

  it('downloads the visit and prescription PDFs from the server', async () => {
    const visitBlob = new Blob(['%PDF-visit'], { type: 'application/pdf' });
    const rxBlob = new Blob(['%PDF-rx'], { type: 'application/pdf' });
    mockVisitsApi.completeVisit.mockResolvedValue(visit());
    mockVisitsApi.printVisitPdf.mockResolvedValue(visitBlob);
    mockVisitsApi.printPrescriptionPdf.mockResolvedValue(rxBlob);
    const user = userEvent.setup();
    renderVisit();
    await completeVisitFlow(user);

    await user.click(screen.getByRole('button', { name: 'Print' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Download visit report (PDF)' }));
    await waitFor(() => {
      expect(mockSaveBlob).toHaveBeenCalledWith(visitBlob, 'visit-report-HB-20261209-A1B2C3D4.pdf');
    });
    expect(mockVisitsApi.printVisitPdf).toHaveBeenCalledWith('v1');

    await user.click(screen.getByRole('button', { name: 'Print' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Download prescription (PDF)' }));
    await waitFor(() => {
      expect(mockSaveBlob).toHaveBeenCalledWith(rxBlob, 'prescription-RXH-20261209-A1B2C3D4.pdf');
    });
  });

  it('a completed booking past the history window: the visit is found in the report and can only be printed', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(bookingDetail('Completed'));
    // The care relationship ended: the clinical history answers 403.
    mockVisitsApi.listPatientVisits.mockRejectedValue(
      new ApiError(403, 'Clinical history is available only to the doctor or nurse handling an active booking for this patient.', {
        code: 'FORBIDDEN',
      }),
    );
    mockVisitsApi.listVisitReports.mockResolvedValue({
      items: [reportRow()],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    });
    mockVisitsApi.printVisit.mockResolvedValue(printPayload());
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText(/you can only print the visit report and the prescription/);
    expect(mockVisitsApi.listPatientVisits).toHaveBeenCalledWith('44444444-4444-4444-4444-444444444444', {
      pageNumber: 1,
      pageSize: 100,
    });
    expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
      expect.objectContaining({
        doctorUserId: DOCTOR_ID,
        status: 'Completed',
        from: '2026-12-09T09:59:00.000Z',
        to: '2026-12-09T10:01:00.000Z',
      }),
    );
    expect(screen.queryByRole('button', { name: 'Complete visit' })).toBeNull();
    // No item list is reachable, so no prescription editing is offered.
    expect(screen.queryByRole('button', { name: 'Add medicine' })).toBeNull();

    await user.click(screen.getByRole('button', { name: 'Print' }));
    await user.click(await screen.findByRole('menuitem', { name: 'Print visit report' }));
    await screen.findByText('Print visit');
    expect(mockVisitsApi.printVisit).toHaveBeenCalledWith('v1');
  });

  it('a completed booking within the history window: the treating doctor amends its prescription and prints it', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(bookingDetail('Completed'));
    const amoxicillin = {
      id: 'i1',
      medicationName: 'Amoxicillin',
      dosage: '500mg',
      frequency: '3x daily',
      duration: '7 days',
      instructions: 'After meals',
    };
    mockVisitsApi.listPatientVisits.mockResolvedValue({
      items: [
        historySummary({ visitId: 'v-old', bookingId: 'b-old', bookingNumber: 'HB-20261101-OLD00001' }),
        historySummary({ prescription: prescription([amoxicillin]) }),
      ],
      totalCount: 2,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    });
    mockVisitsApi.updatePrescriptionItem.mockResolvedValue(
      prescription([{ ...amoxicillin, dosage: '250mg' }]),
    );
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText('Recorded visit');
    expect(mockVisitsApi.listVisitReports).not.toHaveBeenCalled();
    expect(screen.getByText('Acute bronchitis')).toBeTruthy();
    expect(screen.getByText('Amoxicillin')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'Edit' }));
    const dosage = await screen.findByLabelText(/Dosage/);
    await user.clear(dosage);
    await user.type(dosage, '250mg');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => {
      expect(mockVisitsApi.updatePrescriptionItem).toHaveBeenCalledWith('v1', 'i1', {
        medicationName: 'Amoxicillin',
        dosage: '250mg',
        frequency: '3x daily',
        duration: '7 days',
        instructions: 'After meals',
      });
    });
    await screen.findByText(/250mg/);
    expect(screen.getByRole('button', { name: 'Print' })).toBeTruthy();
  });

  it('a failed prescription item update shows the error and no success toast', async () => {
    mockBookingsApi.getBooking.mockResolvedValue(bookingDetail('Completed'));
    const item = {
      id: 'i1',
      medicationName: 'Amoxicillin',
      dosage: '500mg',
      frequency: null,
      duration: null,
      instructions: null,
    };
    mockVisitsApi.listPatientVisits.mockResolvedValue({
      items: [historySummary({ prescription: prescription([item]) })],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    });
    mockVisitsApi.deletePrescriptionItem.mockRejectedValue(
      new ApiError(404, 'Prescription item could not be found.', { code: 'RESOURCE_NOT_FOUND' }),
    );
    const user = userEvent.setup();
    renderVisit();

    await screen.findByText('Amoxicillin');
    await user.click(screen.getByRole('button', { name: 'Delete' }));
    await screen.findByRole('heading', { name: 'Delete medicine' });
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(mockVisitsApi.deletePrescriptionItem).toHaveBeenCalledWith('v1', 'i1'));

    await screen.findByText(
      'The prescription or this medicine could not be found. Reload the page and try again.',
    );
    expect(screen.queryByText('Medicine deleted.')).toBeNull();
    // The item stays listed: nothing changed on the server.
    expect(screen.getAllByText('Amoxicillin').length).toBeGreaterThan(0);
  });
});
