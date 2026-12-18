import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { cleanup, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import { directoryApi } from '@/features/hospital-bookings/api/directoryApi';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  HospitalCenterResponse,
  ScheduleSlotResponse,
  VisitReportItemResponse,
  VisitReportQuery,
} from '@/features/hospital-bookings/api/types';
import { ReportsPage } from './ReportsPage';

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

vi.mock('@/features/hospital-bookings/api/directoryApi', () => ({
  directoryApi: {
    listHospitals: vi.fn(),
    listSlots: vi.fn(),
  },
  hospitalBookingsKeys: {
    all: ['hospital-bookings'],
    hospitals: () => ['hospital-bookings', 'hospitals'] as const,
    slots: (query: unknown) => ['hospital-bookings', 'slots', query] as const,
  },
}));

vi.mock('@/features/admin/api/tenantStaffApi', () => ({
  tenantStaffApi: {
    listTenantStaff: vi.fn(),
  },
  resolveTenantStaffListQuery: (query: Record<string, unknown> = {}) => ({
    pageNumber: 1,
    pageSize: 50,
    ...query,
  }),
  tenantStaffKeys: {
    list: ['tenant', 'staff', 'list'] as const,
  },
}));

const mockVisitsApi = vi.mocked(visitsApi);
const mockDirectoryApi = vi.mocked(directoryApi);
const mockTenantStaffApi = vi.mocked(tenantStaffApi);

const TENANT_ID = '11111111-1111-1111-1111-111111111111';
const OTHER_TENANT_ID = '22222222-2222-2222-2222-222222222222';
const HOSPITAL_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const SECOND_HOSPITAL_ID = 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee';
const OTHER_HOSPITAL_ID = 'cccccccc-cccc-cccc-cccc-cccccccccccc';
const DEPT_ID = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const PATIENT_ID = '44444444-4444-4444-4444-444444444444';
const SLOT_ID = 'dddddddd-dddd-dddd-dddd-dddddddddddd';

const tenantAdminSession: Session = {
  user: { id: '99999999-9999-9999-9999-999999999999', role: 'TenantAdmin', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

const nurseSession: Session = {
  user: { id: '66666666-6666-6666-6666-666666666666', role: 'Nurse', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

function hospital(overrides: Partial<HospitalCenterResponse> = {}): HospitalCenterResponse {
  return {
    id: HOSPITAL_ID,
    tenantId: TENANT_ID,
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [
      { id: DEPT_ID, hospitalCenterId: HOSPITAL_ID, name: 'Cardiology Clinic', specialty: 'Cardiology', roomNumber: 'C-101', isActive: true },
    ],
    ...overrides,
  };
}

function secondTenantHospital(): HospitalCenterResponse {
  return hospital({
    id: SECOND_HOSPITAL_ID,
    name: 'Second Tenant Hospital',
    address: '9 Second St, Cairo',
    departments: [],
  });
}

function otherTenantHospital(): HospitalCenterResponse {
  return hospital({
    id: OTHER_HOSPITAL_ID,
    tenantId: OTHER_TENANT_ID,
    name: 'Other Tenant Hospital',
    address: '1 Elsewhere St',
    departments: [],
  });
}

function staffDoctor(overrides: Partial<TenantStaffResponse> = {}): TenantStaffResponse {
  return {
    id: DOCTOR_ID,
    tenantId: TENANT_ID,
    email: 'tarek@example.com',
    phoneNumber: '+201001112233',
    fullName: 'Dr. Tarek Mansour, MD',
    role: 'Doctor',
    isActive: true,
    createdAtUtc: '2026-12-01T08:00:00Z',
    ...overrides,
  };
}

function slot(overrides: Partial<ScheduleSlotResponse> = {}): ScheduleSlotResponse {
  return {
    id: SLOT_ID,
    hospitalCenterId: HOSPITAL_ID,
    departmentId: DEPT_ID,
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    startAtUtc: '2026-12-10T09:00:00Z',
    endAtUtc: '2026-12-10T09:30:00Z',
    consultationFee: 150,
    status: 'Available',
    heldUntilUtc: null,
    ...overrides,
  };
}

function row(overrides: Partial<VisitReportItemResponse> = {}): VisitReportItemResponse {
  return {
    bookingId: 'b1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: HOSPITAL_ID,
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: DEPT_ID,
    departmentName: 'Cardiology Clinic',
    patientId: PATIENT_ID,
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

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length, pageSize = 20): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize, totalPages };
}

/**
 * Faithful server simulation for the visits report: filters by
 * `hospitalCenterId` / `doctorUserId` when the query sends them, and
 * pages by `pageNumber` / `pageSize`. If the page ever forgets the
 * hospital filter, rows of the other hospital come back and the
 * scoping assertions below fail — that is the point of the mock.
 */
function mockReportsServer(allRows: VisitReportItemResponse[], hospitalsList: HospitalCenterResponse[]) {
  mockDirectoryApi.listHospitals.mockResolvedValue(
    page(hospitalsList, 1, 1, hospitalsList.length, 100),
  );
  mockTenantStaffApi.listTenantStaff.mockResolvedValue(page([staffDoctor()]));
  mockDirectoryApi.listSlots.mockResolvedValue(page([slot()], 1, 1, 1, 100));
  mockVisitsApi.listVisitReports.mockImplementation(async (query: VisitReportQuery = {}) => {
    let rows = allRows;
    if (query.hospitalCenterId) rows = rows.filter((r) => r.hospitalCenterId === query.hospitalCenterId);
    if (query.doctorUserId) rows = rows.filter((r) => r.doctorUserId === query.doctorUserId);
    const pageSize = query.pageSize ?? 50;
    const pageNumber = query.pageNumber ?? 1;
    const start = (pageNumber - 1) * pageSize;
    const items = rows.slice(start, start + pageSize);
    return page(items, pageNumber, Math.max(1, Math.ceil(rows.length / pageSize)), rows.length, pageSize);
  });
}

beforeEach(async () => {
  await i18n.changeLanguage('en');
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
});

afterEach(() => {
  // Unmount first: clearing the session while the page is still
  // mounted re-renders it with a null tenant (empty hospital list)
  // and trips MUI's out-of-range select warning.
  cleanup();
  useAuthStore.getState().clearSession();
});

describe('ReportsPage', () => {
  it('lists report rows, including a booking with no visit yet', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer(
      [row(), row({ bookingId: 'b2', bookingNumber: 'HB-20261209-B2C3D4E5', visitId: null, diagnosis: null, completedAtUtc: null, status: 'Confirmed' })],
      [hospital()],
    );
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText('HB-20261209-B2C3D4E5')).toBeTruthy();
    expect(screen.getByText('Acute bronchitis')).toBeTruthy();
    // The visit-less booking renders a dash for diagnosis.
    expect(screen.getAllByText('—').length).toBeGreaterThan(0);
    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith({
        pageNumber: 1,
        pageSize: 20,
        from: undefined,
        to: undefined,
        hospitalCenterId: HOSPITAL_ID,
        doctorUserId: undefined,
        specialty: undefined,
        bookingType: undefined,
        status: undefined,
      });
    });
  });

  it('defaults a single-hospital tenant to that hospital and never queries unscoped', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer([row()], [hospital(), otherTenantHospital()]);
    const user = userEvent.setup();
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    // Every report call carries the tenant hospital — none is unscoped.
    expect(mockVisitsApi.listVisitReports.mock.calls.length).toBeGreaterThan(0);
    for (const [query] of mockVisitsApi.listVisitReports.mock.calls) {
      expect((query as VisitReportQuery).hospitalCenterId).toBe(HOSPITAL_ID);
    }
    // No free-text hospital id input anywhere on the page.
    expect(screen.queryByLabelText('Hospital ID')).toBeNull();
    expect(screen.queryByLabelText('Doctor ID')).toBeNull();
    // The hospital dropdown is pinned to the tenant hospital and
    // offers no other tenant's hospital and no "all" option.
    await user.click(screen.getByRole('combobox', { name: 'Hospital' }));
    expect(screen.getByRole('option', { name: 'GreenLife Specialist Hospital' })).toBeTruthy();
    expect(screen.queryByRole('option', { name: 'Other Tenant Hospital' })).toBeNull();
    expect(screen.queryByRole('option', { name: 'All my hospitals' })).toBeNull();
  });

  it('defaults several hospitals to "all my hospitals" via per-hospital fetch and merge', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    const secondRow = row({
      bookingId: 'b2',
      bookingNumber: 'HB-20261209-E5F6A7B8',
      hospitalCenterId: SECOND_HOSPITAL_ID,
      hospitalName: 'Second Tenant Hospital',
      scheduledStartUtc: '2026-12-09T12:00:00Z',
      bookedAtUtc: '2026-12-09T09:00:00Z',
      completedAtUtc: '2026-12-09T12:20:00Z',
    });
    mockReportsServer([row(), secondRow], [hospital(), secondTenantHospital()]);
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText('HB-20261209-E5F6A7B8')).toBeTruthy();
    // One fetch-all per hospital (pageSize 100), both scoped.
    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
        expect.objectContaining({ hospitalCenterId: HOSPITAL_ID, pageSize: 100 }),
      );
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
        expect.objectContaining({ hospitalCenterId: SECOND_HOSPITAL_ID, pageSize: 100 }),
      );
    });
    for (const [query] of mockVisitsApi.listVisitReports.mock.calls) {
      expect((query as VisitReportQuery).hospitalCenterId).not.toBeUndefined();
    }
    // Merged rows stay in scheduledStartUtc desc order: the later
    // second-hospital booking comes first.
    const text = document.body.textContent ?? '';
    expect(text.indexOf('HB-20261209-E5F6A7B8')).toBeLessThan(text.indexOf('HB-20261209-A1B2C3D4'));
  });

  it('offers the doctor dropdown from the staff list and applies it', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer([row()], [hospital()]);
    const user = userEvent.setup();
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(mockTenantStaffApi.listTenantStaff).toHaveBeenCalledWith(
      expect.objectContaining({ role: 'Doctor', isActive: true }),
    );
    await user.click(screen.getByRole('combobox', { name: 'Doctor' }));
    await user.click(screen.getByRole('option', { name: 'Dr. Tarek Mansour, MD' }));
    await user.click(screen.getByRole('button', { name: 'Apply' }));

    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
        expect.objectContaining({ doctorUserId: DOCTOR_ID, hospitalCenterId: HOSPITAL_ID }),
      );
    });
  });

  it('applies the status filter', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer([row()], [hospital()]);
    const user = userEvent.setup();
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    // MUI Select: open it and pick "Completed".
    await user.click(
      screen.getByRole('combobox', { name: 'Status' }),
    );
    await user.click(screen.getByRole('option', { name: 'Completed' }));
    await user.click(screen.getByRole('button', { name: 'Apply' }));

    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
        expect.objectContaining({ status: 'Completed' }),
      );
    });
  });

  it('shows the empty state when there are no rows', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer([], [hospital()]);
    renderWithProviders(<ReportsPage />);

    await screen.findByText('No results');
  });

  it('a tenant with no hospitals makes no report call and shows the empty state', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockReportsServer([row()], [otherTenantHospital()]);
    renderWithProviders(<ReportsPage />);

    await screen.findByText('No results');
    expect(mockVisitsApi.listVisitReports).not.toHaveBeenCalled();
  });

  it('a Nurse never calls the staff list — her doctors come from slots', async () => {
    useAuthStore.getState().setSession(nurseSession);
    mockReportsServer([row()], [hospital(), otherTenantHospital()]);
    const user = userEvent.setup();
    renderWithProviders(<ReportsPage />);

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(mockTenantStaffApi.listTenantStaff).not.toHaveBeenCalled();
    expect(mockDirectoryApi.listSlots).toHaveBeenCalled();
    await waitFor(() => {
      expect(mockVisitsApi.listVisitReports).toHaveBeenCalledWith(
        expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }),
      );
    });
    // The slots-derived doctor dropdown offers the slot's doctor.
    await user.click(screen.getByRole('combobox', { name: 'Doctor' }));
    expect(
      screen.getByRole('option', { name: 'Dr. Tarek Mansour, MD — Cardiology' }),
    ).toBeTruthy();
  });
});
