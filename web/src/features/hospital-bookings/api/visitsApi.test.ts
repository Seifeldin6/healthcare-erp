import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { visitsApi } from './visitsApi';
import type { CompleteVisitRequest, PrescriptionItemRequest } from './types';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const prescription = {
  id: 'rx1',
  prescriptionNumber: 'RXH-20261209-A1B2C3D4',
  diagnosisSummary: 'Acute pharyngitis',
  generalInstructions: 'Rest and fluids',
  followUpDateUtc: '2026-12-17T09:00:00.000Z',
  issuedAtUtc: '2026-12-10T09:30:00.000Z',
  items: [
    {
      id: 'item1',
      medicationName: 'Amoxicillin',
      dosage: '500mg',
      frequency: '3 times daily',
      duration: '7 days',
      instructions: 'After meals',
    },
  ],
};

const visit = {
  id: 'v1',
  bookingId: 'b1',
  hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  patientId: '44444444-4444-4444-4444-444444444444',
  doctorUserId: '88888888-8888-8888-8888-888888888888',
  doctorName: 'Dr. Tarek Mansour, MD',
  specialty: 'Cardiology',
  chiefComplaint: 'Sore throat',
  diagnosis: 'Acute pharyngitis',
  clinicalNotes: null,
  vitalsJson: '{"bp":"120/80","tempC":37.0}',
  visitedAtUtc: '2026-12-10T09:30:00.000Z',
  completedAtUtc: '2026-12-10T09:30:00.000Z',
  isCompleted: true,
  prescription,
};

const visitRequest: CompleteVisitRequest = {
  diagnosis: 'Acute pharyngitis',
  chiefComplaint: 'Sore throat',
  vitalsJson: '{"bp":"120/80","tempC":37.0}',
  generalInstructions: 'Rest and fluids',
  followUpDateUtc: '2026-12-17T09:00:00.000Z',
  prescriptionItems: [
    { medicationName: 'Amoxicillin', dosage: '500mg', frequency: '3 times daily', duration: '7 days', instructions: 'After meals' },
  ],
};

const itemRequest: PrescriptionItemRequest = {
  medicationName: 'Paracetamol',
  dosage: '500mg',
  frequency: '3 times daily',
  duration: '5 days',
  instructions: null,
};

describe('visitsApi.completeVisit', () => {
  it('POSTs to /bookings/{id}/visit and returns the visit with its prescription', async () => {
    mockApiFetch.mockResolvedValueOnce(visit);
    await expect(visitsApi.completeVisit('b1', visitRequest)).resolves.toMatchObject({
      id: 'v1',
      isCompleted: true,
      diagnosis: 'Acute pharyngitis',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/visit', {
      method: 'POST',
      body: visitRequest,
    });
  });

  it('a 409 CONFLICT propagates when a visit already exists for the booking', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'A visit already exists for this booking.', {
        code: 'CONFLICT',
        message: 'A visit already exists for this booking.',
      }),
    );
    await expect(visitsApi.completeVisit('b1', visitRequest)).rejects.toMatchObject({
      status: 409,
      code: 'CONFLICT',
    });
  });

  it('a 409 INVALID_STATUS_TRANSITION propagates for a Cancelled/NoShow booking', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'Cannot complete a visit for a cancelled booking.', {
        code: 'INVALID_STATUS_TRANSITION',
        message: 'Cannot complete a visit for a cancelled booking.',
      }),
    );
    await expect(visitsApi.completeVisit('b1', visitRequest)).rejects.toMatchObject({
      status: 409,
      code: 'INVALID_STATUS_TRANSITION',
    });
  });
});

describe('visitsApi prescription items', () => {
  it('addPrescriptionItem POSTs and returns the full refreshed prescription', async () => {
    const refreshed = { ...prescription, items: [...prescription.items, { ...itemRequest, id: 'item2' }] };
    mockApiFetch.mockResolvedValueOnce(refreshed);
    await expect(visitsApi.addPrescriptionItem('v1', itemRequest)).resolves.toEqual(refreshed);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/visits/v1/prescription/items', {
      method: 'POST',
      body: itemRequest,
    });
  });

  it('updatePrescriptionItem PUTs a full replace and returns the refreshed prescription', async () => {
    const updated = { ...itemRequest, dosage: '1000mg' };
    mockApiFetch.mockResolvedValueOnce({ ...prescription, items: [{ ...updated, id: 'item1' }] });
    await expect(visitsApi.updatePrescriptionItem('v1', 'item1', updated)).resolves.toMatchObject({
      items: [{ id: 'item1', dosage: '1000mg' }],
    });
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/visits/v1/prescription/items/item1',
      { method: 'PUT', body: updated },
    );
  });

  it('deletePrescriptionItem DELETEs and returns the refreshed prescription', async () => {
    mockApiFetch.mockResolvedValueOnce({ ...prescription, items: [] });
    await expect(visitsApi.deletePrescriptionItem('v1', 'item1')).resolves.toMatchObject({
      items: [],
    });
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/visits/v1/prescription/items/item1',
      { method: 'DELETE' },
    );
  });

  it('a 404 RESOURCE_NOT_FOUND propagates when the prescription or item is missing', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'Prescription item could not be found.', {
        code: 'RESOURCE_NOT_FOUND',
        message: 'Prescription item could not be found.',
      }),
    );
    await expect(visitsApi.updatePrescriptionItem('v1', 'missing', itemRequest)).rejects.toMatchObject({
      status: 404,
      code: 'RESOURCE_NOT_FOUND',
    });
  });

  it('a 404 VISIT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'Visit not found.', {
        code: 'VISIT_NOT_FOUND',
        message: 'Visit not found.',
      }),
    );
    await expect(visitsApi.deletePrescriptionItem('missing', 'item1')).rejects.toMatchObject({
      status: 404,
      code: 'VISIT_NOT_FOUND',
    });
  });
});

describe('visitsApi.printVisit', () => {
  it('GETs the print payload for the visit', async () => {
    const print = {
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
      patientName: 'Test Patient',
      visitDateUtc: '2026-12-10T09:30:00.000Z',
      completedAtUtc: '2026-12-10T09:30:00.000Z',
      chiefComplaint: 'Sore throat',
      diagnosis: 'Acute pharyngitis',
      clinicalNotes: null,
      vitalsJson: '{"bp":"120/80","tempC":37.0}',
      prescriptionNumber: 'RXH-20261209-A1B2C3D4',
      generalInstructions: 'Rest and fluids',
      followUpDateUtc: '2026-12-17T09:00:00.000Z',
      prescriptionItems: prescription.items,
    };
    mockApiFetch.mockResolvedValueOnce(print);
    await expect(visitsApi.printVisit('v1')).resolves.toMatchObject({
      visitId: 'v1',
      prescriptionNumber: 'RXH-20261209-A1B2C3D4',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/visits/v1/print');
  });

  it('a 403 FORBIDDEN propagates for roles outside the print allow-list', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'You do not have permission to print this visit.', {
        code: 'FORBIDDEN',
        message: 'You do not have permission to print this visit.',
      }),
    );
    await expect(visitsApi.printVisit('v1')).rejects.toMatchObject({
      status: 403,
      code: 'FORBIDDEN',
    });
  });
});

describe('visitsApi print documents (HospitalVisitPrint)', () => {
  it('printVisitPdf GETs the server-rendered visit report PDF as a blob', async () => {
    const pdf = new Blob(['%PDF'], { type: 'application/pdf' });
    mockApiFetch.mockResolvedValueOnce(pdf);
    await expect(visitsApi.printVisitPdf('v1')).resolves.toBe(pdf);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/visits/v1/print.pdf', {
      responseType: 'blob',
    });
  });

  it('printPrescription GETs the PrintableDocument, passing the thermal columns', async () => {
    const doc = {
      documentType: 'Prescription',
      documentNumber: 'RXH-20261209-A1B2C3D4',
      title: 'Prescription',
      issuedAtUtc: '2026-12-10T09:30:00.000Z',
      organizationName: 'GreenLife Specialist Hospital',
      organizationAddress: null,
      organizationPhone: null,
      sections: [{ heading: 'Prescription', fields: [{ label: 'Amoxicillin', value: '500mg' }] }],
      footerText: 'Rest and fluids',
      thermalColumns: 32,
      thermalLines: [{ text: 'GreenLife Specialist Hospital', align: 'center', bold: true }],
      letterhead: null,
    };
    mockApiFetch.mockResolvedValueOnce(doc);
    await expect(visitsApi.printPrescription('v1', 32)).resolves.toMatchObject({
      documentNumber: 'RXH-20261209-A1B2C3D4',
      thermalColumns: 32,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/visits/v1/prescription/print', {
      query: { columns: 32 },
    });
  });

  it('printPrescription without columns lets the server default apply', async () => {
    mockApiFetch.mockResolvedValueOnce({});
    await visitsApi.printPrescription('v1');
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/visits/v1/prescription/print', {});
  });

  it('a 404 RESOURCE_NOT_FOUND propagates when the visit has no prescription', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'Prescription could not be found for this visit.', {
        code: 'RESOURCE_NOT_FOUND',
        message: 'Prescription could not be found for this visit.',
      }),
    );
    await expect(visitsApi.printPrescription('v1')).rejects.toMatchObject({
      status: 404,
      code: 'RESOURCE_NOT_FOUND',
    });
  });

  it('printPrescriptionPdf GETs the server-rendered prescription PDF as a blob', async () => {
    const pdf = new Blob(['%PDF'], { type: 'application/pdf' });
    mockApiFetch.mockResolvedValueOnce(pdf);
    await expect(visitsApi.printPrescriptionPdf('v1')).resolves.toBe(pdf);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/visits/v1/prescription/print.pdf',
      { responseType: 'blob' },
    );
  });
});

describe('visitsApi.listPatientVisits', () => {
  it('GETs the patient visits page with paging params', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await visitsApi.listPatientVisits('44444444-4444-4444-4444-444444444444', { pageNumber: 2 });
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/patients/44444444-4444-4444-4444-444444444444/visits',
      { query: { pageNumber: 2, pageSize: 50 } },
    );
  });
});

describe('visitsApi.listVisitReports', () => {
  it('passes filters + paging as query params', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await visitsApi.listVisitReports({
      hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      specialty: 'Cardiology',
      status: 'Completed',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/reports/visits', {
      query: {
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        specialty: 'Cardiology',
        status: 'Completed',
        pageNumber: 1,
        pageSize: 50,
      },
    });
  });
});

describe('visitsApi.getResearchAnalytics', () => {
  it('GETs the aggregate object with the query filters', async () => {
    const analytics = {
      fromUtc: '2026-12-01T00:00:00.000Z',
      toUtc: '2026-12-09T00:00:00.000Z',
      totalBookings: 12,
      onlineBookingsCount: 5,
      walkInBookingsCount: 7,
      completedVisitsCount: 9,
      cancelledCount: 2,
      noShowCount: 1,
      totalPaidRevenue: 1350,
      bySpecialty: [],
      byDiagnosis: [],
      byStatus: [],
      dailyTrends: [],
    };
    mockApiFetch.mockResolvedValueOnce(analytics);
    await expect(
      visitsApi.getResearchAnalytics({ from: '2026-12-01T00:00:00.000Z', to: '2026-12-09T00:00:00.000Z' }),
    ).resolves.toMatchObject({ totalBookings: 12, totalPaidRevenue: 1350 });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/analytics/research', {
      query: { from: '2026-12-01T00:00:00.000Z', to: '2026-12-09T00:00:00.000Z' },
    });
  });
});
