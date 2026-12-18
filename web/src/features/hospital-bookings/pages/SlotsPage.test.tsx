import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import type {
  BookingResponse,
  DepartmentResponse,
  HospitalCenterResponse,
  ScheduleSlotResponse,
} from '../api/types';
import { SlotsPage } from './SlotsPage';


/**
 * SlotsPage reads the session profile (name, branch) from useAccess(). The
 * tests run without a profile: the name and hospital come from the rows.
 */
const noProfileAccess: AccessContextValue = {
  status: 'ready',
  entitlements: undefined,
  role: null,
  refresh: async () => {},
  check: () => ({ allowed: true }) as ReturnType<AccessContextValue['check']>,
  hasModule: () => true,
  can: () => true,
  profile: null,
};

function renderSlots() {
  return renderWithProviders(
    <AccessContext.Provider value={noProfileAccess}>
      <SlotsPage />
    </AccessContext.Provider>,
  );
}

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const TENANT_ID = 'tenant-1';
const OTHER_TENANT_ID = 'tenant-2';
const HOSPITAL_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const SECOND_HOSPITAL_ID = '22222222-2222-2222-2222-222222222222';
const OTHER_HOSPITAL_ID = 'dddddddd-dddd-dddd-dddd-dddddddddddd';
const DEPARTMENT_ID = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
const SECOND_DEPARTMENT_ID = '33333333-3333-3333-3333-333333333333';
const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const SLOT_ID = 'cccccccc-cccc-cccc-cccc-cccccccccccc';

const tenantAdminSession: Session = {
  user: { id: 'admin-1', role: 'TenantAdmin', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const receptionSession: Session = {
  user: { id: 'reception-1', role: 'Reception', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const OTHER_DOCTOR_ID = '99999999-9999-9999-9999-999999999999';

function department(overrides: Partial<DepartmentResponse> = {}): DepartmentResponse {
  return {
    id: DEPARTMENT_ID,
    hospitalCenterId: HOSPITAL_ID,
    name: 'Cardiology Clinic',
    specialty: 'Cardiology',
    roomNumber: 'C-101',
    isActive: true,
    ...overrides,
  };
}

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
    departments: [department()],
    ...overrides,
  };
}

/** A second hospital belonging to the same tenant. */
function secondTenantHospital(): HospitalCenterResponse {
  return hospital({
    id: SECOND_HOSPITAL_ID,
    name: 'Second Tenant Hospital',
    departments: [
      department({
        id: SECOND_DEPARTMENT_ID,
        hospitalCenterId: SECOND_HOSPITAL_ID,
        name: 'Pediatrics Clinic',
        specialty: 'Pediatrics',
      }),
    ],
  });
}

/** A hospital belonging to a different tenant — a Doctor must never see it. */
function otherTenantHospital(): HospitalCenterResponse {
  return hospital({
    id: OTHER_HOSPITAL_ID,
    tenantId: OTHER_TENANT_ID,
    name: 'Other Tenant Hospital',
    departments: [
      department({
        id: 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee',
        hospitalCenterId: OTHER_HOSPITAL_ID,
        name: 'Pediatrics Clinic',
        specialty: 'Pediatrics',
      }),
    ],
  });
}

function staff(overrides: Partial<TenantStaffResponse> = {}): TenantStaffResponse {
  return {
    id: DOCTOR_ID,
    tenantId: TENANT_ID,
    email: 'doctor@erp.local',
    phoneNumber: '+201234567890',
    fullName: 'Dr. Tarek Mansour, MD',
    role: 'Doctor',
    isActive: true,
    createdAtUtc: '2026-01-01T00:00:00Z',
    ...overrides,
  };
}

function slot(overrides: Partial<ScheduleSlotResponse> = {}): ScheduleSlotResponse {
  return {
    id: SLOT_ID,
    hospitalCenterId: HOSPITAL_ID,
    departmentId: DEPARTMENT_ID,
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    startAtUtc: '2030-06-01T06:00:00.000Z',
    endAtUtc: '2030-06-01T07:00:00.000Z',
    consultationFee: 150,
    status: 'Available',
    heldUntilUtc: null,
    ...overrides,
  };
}

function page<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return {
    items,
    totalCount,
    pageNumber: 1,
    pageSize: 20,
    totalPages: Math.max(1, Math.ceil(totalCount / 20)),
  };
}

function booking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'bbbbbbbb-0000-4000-8000-000000000001',
    bookingNumber: 'HB-20261209-00000001',
    hospitalCenterId: HOSPITAL_ID,
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: DEPARTMENT_ID,
    departmentName: 'Cardiology Clinic',
    scheduleSlotId: SLOT_ID,
    patientId: '44444444-4444-4444-4444-444444444444',
    patientName: 'Ahmed Mahmoud',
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
    paidAtUtc: '2030-06-01T05:00:00.000Z',
    scheduledStartUtc: '2030-06-01T08:00:00.000Z',
    scheduledEndUtc: '2030-06-01T09:00:00.000Z',
    bookedAtUtc: '2030-06-01T05:00:00.000Z',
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

function setSession(session: Session) {
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(session);
}

/** Default mock: hospitals + doctors + one slot. */
function mockDefault() {
  mockApiFetch.mockImplementation((path: string) => {
    if (path === '/hospital-bookings/hospitals') return Promise.resolve(page([hospital()], 1));
    if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
    if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([slot()], 1));
    if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
    if (path.startsWith('/hospital-bookings/schedules/slots/')) {
      return Promise.resolve({ id: SLOT_ID, deleted: true });
    }
    return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
  });
}

/** Mock for Doctor batch tests: the visible slot is on 2030-06-02 so a 2030-06-01 window never trips the overlap pre-check. */
function mockDoctorBatch() {
  mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
    if (path === '/hospital-bookings/hospitals') {
      return Promise.resolve(page([hospital()], 1));
    }
    if (options?.method === 'POST') return Promise.resolve([slot()]);
    if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
    if (path === '/hospital-bookings/schedules/slots') {
      return Promise.resolve(
        page(
          [slot({ startAtUtc: '2030-06-02T06:00:00.000Z', endAtUtc: '2030-06-02T07:00:00.000Z' })],
          1,
        ),
      );
    }
    return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
  });
}

/** Opens the Doctor's batch dialog with hospital + department picked. */
async function openDoctorBatch(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
  const dialog = await screen.findByRole('dialog');
  expect(
    await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
  ).toBeTruthy();
  // His hospital is locked to his slots' hospital (§20.4) when he
  // has slots — the combobox is disabled and already shows it, so
  // there is nothing to pick. With no slots yet the dropdown stays
  // and GreenLife is picked (his first slot defines it).
  const hospitalBox = within(dialog).getByRole('combobox', { name: 'المستشفى' });
  if (hospitalBox.getAttribute('aria-disabled') !== 'true') {
    await user.click(hospitalBox);
    await user.click(screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }));
  }
  // The department is free text now (§20.4, third addition) — he
  // types the name, and the specialty is free text too. Both are
  // required before submit.
  await user.type(
    within(dialog).getByRole('textbox', { name: 'القسم' }),
    'Cardiology Clinic',
  );
  await user.type(within(dialog).getByRole('textbox', { name: 'التخصص' }), 'Cardiology');
  return dialog;
}

/** Default mock for Reception: two tenant hospitals (one foreign), two doctors' slots. */
function mockReception() {
  mockApiFetch.mockImplementation((path: string) => {
    if (path === '/hospital-bookings/hospitals') {
      return Promise.resolve(page([hospital(), otherTenantHospital()], 2));
    }
    if (path === '/tenant/staff') {
      return Promise.reject(new ApiError(403, 'Forbidden.', { code: 'FORBIDDEN' }));
    }
    if (path === '/hospital-bookings/schedules/slots') {
      return Promise.resolve(
        page(
          [
            slot(),
            slot({
              id: 'ffffffff-ffff-ffff-ffff-ffffffffffff',
              doctorUserId: OTHER_DOCTOR_ID,
              doctorName: 'Dr. Sara Ali',
              specialty: 'Pediatrics',
              startAtUtc: '2030-06-01T08:00:00.000Z',
              endAtUtc: '2030-06-01T09:00:00.000Z',
            }),
          ],
          2,
        ),
      );
    }
    if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
    if (path.startsWith('/hospital-bookings/schedules/slots/')) {
      return Promise.resolve({ id: SLOT_ID, deleted: true });
    }
    return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
  });
}

/**
 * Default mock for a TenantAdmin with two hospitals: the slots mock
 * answers per hospitalCenterId, so the "all my hospitals" merge can
 * be told apart from a single unscoped call.
 */
function mockTenantAdminMultiHospital() {
  mockApiFetch.mockImplementation(
    (
      path: string,
      options?: { query?: Record<string, string | number | boolean | undefined> },
    ) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(
          page([hospital(), secondTenantHospital(), otherTenantHospital()], 3),
        );
      }
      if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
      if (path === '/hospital-bookings/schedules/slots') {
        if (options?.query?.hospitalCenterId === SECOND_HOSPITAL_ID) {
          return Promise.resolve(
            page(
              [
                slot({
                  id: '77777777-7777-7777-7777-777777777777',
                  hospitalCenterId: SECOND_HOSPITAL_ID,
                  departmentId: SECOND_DEPARTMENT_ID,
                  doctorUserId: OTHER_DOCTOR_ID,
                  doctorName: 'Dr. Sara Ali',
                  specialty: 'Pediatrics',
                  startAtUtc: '2030-06-01T08:00:00.000Z',
                  endAtUtc: '2030-06-01T09:00:00.000Z',
                }),
              ],
              1,
            ),
          );
        }
        return Promise.resolve(page([slot()], 1));
      }
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    },
  );
}

/** Every slots-list call made so far, with its query. */
function slotsCalls() {
  return mockApiFetch.mock.calls.filter(
    ([p]) => p === '/hospital-bookings/schedules/slots',
  );
}

/** Every bookings-list call made so far, with its query. */
function bookingsCalls() {
  return mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/bookings');
}

/** No bookings call may run without a hospital of the caller's tenant. */
function expectAllBookingsCallsScoped(hospitalIds: string[]) {
  const calls = bookingsCalls();
  expect(calls.length).toBeGreaterThan(0);
  for (const [, options] of calls) {
    const query = (
      options as { query?: { hospitalCenterId?: string } } | undefined
    )?.query;
    expect(hospitalIds).toContain(query?.hospitalCenterId);
  }
}

/** Mock with explicit slots + bookings (both lists answer per call).
 * Server-faithful on `doctorUserId`: when the query forces a doctor,
 * only that doctor's rows are returned (the backend scopes a Doctor
 * to himself the same way). */
function mockSlotsAndBookings(
  slots: ScheduleSlotResponse[],
  bookings: BookingResponse[],
) {
  mockApiFetch.mockImplementation(
    (
      path: string,
      options?: { query?: Record<string, string | number | boolean | undefined> },
    ) => {
      const doctorUserId = options?.query?.doctorUserId as string | undefined;
      const byDoctor = <T extends { doctorUserId: string }>(rows: T[]) =>
        doctorUserId ? rows.filter((r) => r.doctorUserId === doctorUserId) : rows;
      if (path === '/hospital-bookings/hospitals') return Promise.resolve(page([hospital()], 1));
      if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
      if (path === '/hospital-bookings/schedules/slots') {
        const rows = byDoctor(slots);
        return Promise.resolve(page(rows, rows.length));
      }
      if (path === '/hospital-bookings/bookings') {
        const rows = byDoctor(bookings);
        return Promise.resolve(page(rows, rows.length));
      }
      if (path.startsWith('/hospital-bookings/schedules/slots/')) {
        return Promise.resolve({ id: SLOT_ID, deleted: true });
      }
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    },
  );
}

/** No slots call may run without a hospital of the caller's tenant. */
function expectAllSlotsCallsScoped(hospitalIds: string[]) {
  const calls = slotsCalls();
  expect(calls.length).toBeGreaterThan(0);
  for (const [, options] of calls) {
    const query = (
      options as { query?: { hospitalCenterId?: string } } | undefined
    )?.query;
    expect(hospitalIds).toContain(query?.hospitalCenterId);
  }
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  setSession(tenantAdminSession);
});

afterEach(() => {
  vi.useRealTimers();
});

/**
 * Pump fake time in small steps until the text renders. One long
 * `advanceTimersByTimeAsync` does NOT flush React Query's multi-step
 * chains (hospitals resolve → pin effect → list query): each step
 * needs its own `act` exit to flush, so advance 100ms at a time.
 */
async function waitForText(text: string) {
  for (let i = 0; i < 20 && !screen.queryByText(text); i++) {
    await act(async () => {
      await vi.advanceTimersByTimeAsync(100);
    });
  }
  expect(screen.queryByText(text)).toBeTruthy();
}

describe('SlotsPage', () => {
  it('lists Available slots with Cairo times, names and fee', async () => {
    mockDefault();
    renderSlots();

    expect(await screen.findByText('مواعيد الأطباء')).toBeTruthy();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    // The pinned hospital also shows as the filter's selected value,
    // so the name appears twice (filter + table row).
    expect(screen.getAllByText('GreenLife Specialist Hospital').length).toBeGreaterThan(0);
    expect(screen.getByText('Cardiology Clinic')).toBeTruthy();
    expect(screen.getByText('150 ج.م.')).toBeTruthy();
    expect(screen.getByText('متاح')).toBeTruthy();
    // One tenant hospital → pinned to it from the first load, never
    // an unscoped call across tenants. The list is a fetch-all merge
    // (slots + booked rows), so the call carries pageSize 100.
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
      query: { pageNumber: 1, pageSize: 100, hospitalCenterId: HOSPITAL_ID },
    });
    expectAllSlotsCallsScoped([HOSPITAL_ID]);
  });

  it('filtering by hospital sends hospitalCenterId and reset restores the pinned hospital', async () => {
    const user = userEvent.setup();
    mockDefault();
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(screen.getByLabelText('المستشفى'));
    await user.click(screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }));

    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({
          query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }),
        }),
      );
    });

    await user.click(
      screen.getByRole('button', { name: 'إعادة تعيين' }),
    );
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
        query: { pageNumber: 1, pageSize: 100, hospitalCenterId: HOSPITAL_ID },
      });
    });
    expectAllSlotsCallsScoped([HOSPITAL_ID]);
  });

  it('deleting a slot asks for confirmation, then DELETEs and toasts', async () => {
    const user = userEvent.setup();
    mockDefault();
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    const deleteButtons = screen.getAllByRole('button', {
      name: 'حذف',
    });
    await user.click(deleteButtons[0] as HTMLElement);
    expect(await screen.findByText('حذف الموعد؟')).toBeTruthy();

    const confirmButtons = screen.getAllByRole('button', {
      name: 'حذف',
    });
    await user.click(confirmButtons[confirmButtons.length - 1] as HTMLElement);

    expect(mockApiFetch).toHaveBeenCalledWith(
      `/hospital-bookings/schedules/slots/${SLOT_ID}`,
      { method: 'DELETE' },
    );
    expect(await screen.findByText('تم حذف الموعد.')).toBeTruthy();
  });

  it('a 409 on delete (slot got booked) toasts the friendly booked message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/hospital-bookings/hospitals') return Promise.resolve(page([hospital()], 1));
      if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
      if (options?.method === 'DELETE') {
        return Promise.reject(
          new ApiError(409, 'Cannot delete a slot that is currently booked.', {
            code: 'INVALID_STATUS_TRANSITION',
          }),
        );
      }
      return Promise.resolve(page([slot()], 1));
    });
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(
      screen.getAllByRole('button', { name: 'حذف' })[0] as HTMLElement,
    );
    expect(await screen.findByText('حذف الموعد؟')).toBeTruthy();
    const confirmButtons = screen.getAllByRole('button', {
      name: 'حذف',
    });
    await user.click(confirmButtons[confirmButtons.length - 1] as HTMLElement);

    expect(
      await screen.findByText('هذا الموعد محجوز ولا يمكن حذفه.'),
    ).toBeTruthy();
  });

  it('a Doctor can create and delete his own slots', async () => {
    setSession(doctorSession);
    mockDefault();
    renderSlots();

    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(
      screen.getByRole('button', { name: 'إضافة موعد' }),
    ).toBeTruthy();
    expect((await screen.findAllByRole('button', { name: 'حذف' })).length).toBeGreaterThan(0);
  });

  it('a Doctor only sees his own slots, with no doctor picker and no hospital filter', async () => {
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([hospital(), otherTenantHospital()], 2));
      }
      if (path === '/tenant/staff') {
        return Promise.reject(new ApiError(403, 'Forbidden.', { code: 'FORBIDDEN' }));
      }
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([slot()], 1));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    // Forced to self, pinned to the first tenant hospital once loaded.
    // The list is now a fetch-all merge (slots + booked rows), so the
    // doctor-filtered call carries pageSize 100, not the old page 20.
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
        query: {
          pageNumber: 1,
          pageSize: 100,
          hospitalCenterId: HOSPITAL_ID,
          doctorUserId: DOCTOR_ID,
        },
      });
    });

    // No doctor picker and no hospital filter for a Doctor — the
    // query is forced to self and pinned to his first tenant hospital
    // by state, so neither control has anything to change; the staff
    // list is never fetched.
    expect(screen.queryByLabelText('الطبيب')).toBeNull();
    expect(screen.queryByLabelText('المستشفى')).toBeNull();
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
  });

  it('a Doctor creates a slot for himself with no doctor picker and no staff-list dependency, even when it 403s', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([hospital(), otherTenantHospital()], 2));
      }
      if (path === '/tenant/staff') {
        return Promise.reject(new ApiError(403, 'Forbidden.', { code: 'FORBIDDEN' }));
      }
      if (options?.method === 'POST') return Promise.resolve([slot()]);
      // The visible slot is on 2030-06-02 — the 2030-06-01 window
      // below must not trip the overlap pre-check.
      if (path === '/hospital-bookings/schedules/slots') {
        return Promise.resolve(
          page(
            [slot({ startAtUtc: '2030-06-02T06:00:00.000Z', endAtUtc: '2030-06-02T07:00:00.000Z' })],
            1,
          ),
        );
      }
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
    const dialog = await screen.findByRole('dialog');
    // The Doctor's dialog is the batch form: "my periods for the day".
    expect(
      await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
    ).toBeTruthy();

    // No doctor picker in the dialog and no staff-list error.
    expect(within(dialog).queryByRole('combobox', { name: 'الطبيب' })).toBeNull();
    expect(
      screen.queryByText('تعذّر تحميل قائمة الأطباء — إنشاء المواعيد يحتاج قائمة موظفي المؤسسة، وهي متاحة لمسؤول المؤسسة فقط.'),
    ).toBeNull();

    // His hospital is locked to his slots' hospital (§20.4) — no
    // dropdown: the combobox is disabled and shows GreenLife (his
    // tenant's hospital), with the note that the TenantAdmin set
    // it. The other tenant's hospital is never offered.
    const hospitalBox = within(dialog).getByRole('combobox', { name: 'المستشفى' });
    expect(hospitalBox.getAttribute('aria-disabled')).toBe('true');
    expect(within(dialog).getByText('GreenLife Specialist Hospital')).toBeTruthy();
    expect(
      within(dialog).getByText('المستشفى ثابتة — حددها مدير المؤسسة عند إضافتك.'),
    ).toBeTruthy();
    expect(screen.queryByRole('option', { name: 'Other Tenant Hospital' })).toBeNull();
    // The department is free text now (§20.4, third addition) — no
    // dropdown, no lock: he types the name, and it must match a real
    // department in this hospital. The specialty is free text too.
    await user.type(
      within(dialog).getByRole('textbox', { name: 'القسم' }),
      'Cardiology Clinic',
    );
    await user.type(within(dialog).getByRole('textbox', { name: 'التخصص' }), 'Cardiology');

    // His name is prefilled from his slots and read-only; the
    // specialty is free text now, typed above.
    const nameField = within(dialog).getByRole('textbox', { name: 'اسم الطبيب المعروض' });
    expect((nameField as HTMLInputElement).value).toBe('Dr. Tarek Mansour, MD');
    expect((nameField as HTMLInputElement).disabled).toBe(true);
    const specialtyField = within(dialog).getByRole('textbox', { name: 'التخصص' });
    expect((specialtyField as HTMLInputElement).value).toBe('Cardiology');
    expect((specialtyField as HTMLInputElement).disabled).toBe(false);

    // Appointment length and gap default to 30/30 — his choice,
    // not a fixed duration.
    expect(
      (within(dialog).getByRole('spinbutton', { name: 'مدة الموعد (دقيقة)' }) as HTMLInputElement)
        .value,
    ).toBe('30');
    expect(
      (within(dialog).getByRole('spinbutton', { name: 'الفاصل بين المواعيد (دقيقة)' }) as HTMLInputElement)
        .value,
    ).toBe('30');

    // One day, one free window 11:00–12:20: one slot 11:00–11:30 —
    // the trailing 11:30–12:20 cannot fit another 30-minute
    // appointment after the gap, so it is dropped, never a short slot.
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '11:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:20' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (1)')).toBeTruthy();
    expect(within(dialog).getByText('11:00 - 11:30')).toBeTruthy();
    expect(within(dialog).queryByText('12:00 - 12:30')).toBeNull();

    const submit = within(dialog).getByRole('button', { name: 'إضافة المواعيد' });
    expect((submit as HTMLButtonElement).disabled).toBe(false);
    await user.click(submit);

    // 11:00–11:30 on 2030-06-01 in Cairo = 08:00–08:30 UTC.
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          hospitalCenterId: HOSPITAL_ID,
          departmentId: DEPARTMENT_ID,
          doctorUserId: DOCTOR_ID,
          doctorName: 'Dr. Tarek Mansour, MD',
          specialty: 'Cardiology',
          consultationFee: 150,
          startAtUtc: '2030-06-01T08:00:00.000Z',
          endAtUtc: '2030-06-01T08:30:00.000Z',
        }),
      }),
    );
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
    const postCall = mockApiFetch.mock.calls.find(([, o]) => o?.method === 'POST');
    expect(postCall?.[1]?.body).not.toHaveProperty('slotDurationMinutes');
  });

  it('a Doctor creates three slots from one 9–12 window with the 30/30 defaults', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([hospital()], 1));
      }
      if (options?.method === 'POST') return Promise.resolve([slot()]);
      // The visible slot is on 2030-06-02 — the 2030-06-01 window
      // must not trip the overlap pre-check.
      if (path === '/hospital-bookings/schedules/slots') {
        return Promise.resolve(
          page(
            [slot({ startAtUtc: '2030-06-02T06:00:00.000Z', endAtUtc: '2030-06-02T07:00:00.000Z' })],
            1,
          ),
        );
      }
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
    ).toBeTruthy();

    // His hospital is locked to his slots' hospital (§20.4).
    const hospitalBox = within(dialog).getByRole('combobox', { name: 'المستشفى' });
    expect(hospitalBox.getAttribute('aria-disabled')).toBe('true');
    expect(within(dialog).getByText('GreenLife Specialist Hospital')).toBeTruthy();
    // The department is free text now (§20.4, third addition) — no
    // dropdown, no lock: he types the name, and it must match a real
    // department in this hospital. The specialty is free text too.
    await user.type(
      within(dialog).getByRole('textbox', { name: 'القسم' }),
      'Cardiology Clinic',
    );
    await user.type(within(dialog).getByRole('textbox', { name: 'التخصص' }), 'Cardiology');
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });

    // Free window 09:00–12:00, appointment 30, gap 30 (defaults).
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    // The preview matches exactly what will be created.
    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (3)')).toBeTruthy();
    expect(within(dialog).getByText('09:00 - 09:30')).toBeTruthy();
    expect(within(dialog).getByText('10:00 - 10:30')).toBeTruthy();
    expect(within(dialog).getByText('11:00 - 11:30')).toBeTruthy();

    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(3);
    // Same fee, name and specialty on all three.
    expect(posts[0]?.[1]?.body).toEqual(
      expect.objectContaining({
        consultationFee: 150,
        doctorName: 'Dr. Tarek Mansour, MD',
        specialty: 'Cardiology',
        startAtUtc: '2030-06-01T06:00:00.000Z',
        endAtUtc: '2030-06-01T06:30:00.000Z',
      }),
    );
    expect(posts[1]?.[1]?.body).toEqual(
      expect.objectContaining({
        consultationFee: 150,
        startAtUtc: '2030-06-01T07:00:00.000Z',
        endAtUtc: '2030-06-01T07:30:00.000Z',
      }),
    );
    expect(posts[2]?.[1]?.body).toEqual(
      expect.objectContaining({
        consultationFee: 150,
        startAtUtc: '2030-06-01T08:00:00.000Z',
        endAtUtc: '2030-06-01T08:30:00.000Z',
      }),
    );
  });

  it('a batch with one overlapping period keeps the failed slot in the preview and reports the partial failure', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockApiFetch.mockImplementation(
      (path: string, options?: { method?: string; body?: unknown }) => {
        if (path === '/hospital-bookings/hospitals') {
          return Promise.resolve(page([hospital()], 1));
        }
        if (options?.method === 'POST') {
          const body = options.body as { startAtUtc?: string };
          // The 10:00 slot overlaps an existing slot on the server.
          if (body?.startAtUtc === '2030-06-01T07:00:00.000Z') {
            return Promise.reject(new ApiError(409, 'Slot overlaps.', { code: 'SLOT_OVERLAP' }));
          }
          return Promise.resolve([slot()]);
        }
        // The visible slot is on 2030-06-02 — the 2030-06-01 window
        // must not trip the client-side pre-check (the 409 here is
        // the server-side fallback for an invisible overlap).
        if (path === '/hospital-bookings/schedules/slots') {
          return Promise.resolve(
            page(
              [slot({ startAtUtc: '2030-06-02T06:00:00.000Z', endAtUtc: '2030-06-02T07:00:00.000Z' })],
              1,
            ),
          );
        }
        if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
        return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
      },
    );
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
    ).toBeTruthy();

    // His hospital is locked to his slots' hospital (§20.4).
    const hospitalBox = within(dialog).getByRole('combobox', { name: 'المستشفى' });
    expect(hospitalBox.getAttribute('aria-disabled')).toBe('true');
    expect(within(dialog).getByText('GreenLife Specialist Hospital')).toBeTruthy();
    // The department is free text now (§20.4, third addition) — no
    // dropdown, no lock: he types the name, and it must match a real
    // department in this hospital. The specialty is free text too.
    await user.type(
      within(dialog).getByRole('textbox', { name: 'القسم' }),
      'Cardiology Clinic',
    );
    await user.type(within(dialog).getByRole('textbox', { name: 'التخصص' }), 'Cardiology');
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    // The dialog stays open with the partial-failure warning and the
    // overlap message on the failed preview row; the two created
    // slots leave the preview, only the failed one remains.
    expect(
      await within(dialog).findByText(
        'تم إنشاء 2 موعد، وتعذّر إنشاء 1 — صحّح المواعيد المحددة وحاول مجددًا.',
      ),
    ).toBeTruthy();
    expect(
      within(dialog).getByText('هذا الطبيب لديه موعد متداخل في هذا الوقت — غيّر النطاق الزمني.'),
    ).toBeTruthy();
    expect(within(dialog).queryByText('09:00 - 09:30')).toBeNull();
    expect(within(dialog).getByText('10:00 - 10:30')).toBeTruthy();
    expect(within(dialog).queryByText('11:00 - 11:30')).toBeNull();
    expect(screen.queryByRole('dialog')).toBeTruthy();
    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(3);
  });

  it('a Doctor with no slots yet types his own name once (editable fallback), specialty still fixed', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([hospital()], 1));
      }
      if (options?.method === 'POST') return Promise.resolve([slot()]);
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([], 0));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('مواعيدي')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
    ).toBeTruthy();

    // No slots to prefill from — the name field is editable this once.
    const nameField = within(dialog).getByRole('textbox', { name: 'اسم الطبيب المعروض' });
    expect((nameField as HTMLInputElement).disabled).toBe(false);
    await user.type(nameField, 'Dr. Tarek Mansour, MD');

    // No slots to lock the hospital to either — the dropdown stays
    // (his first slot defines it).
    expect(
      within(dialog).getByRole('combobox', { name: 'المستشفى' }).getAttribute('aria-disabled'),
    ).not.toBe('true');

    await user.click(within(dialog).getByRole('combobox', { name: 'المستشفى' }));
    await user.click(screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }));
    // The department is free text now (§20.4, third addition) — he
    // types the name (no dropdown), and the specialty is free text
    // too, not derived from the department.
    const departmentField = within(dialog).getByRole('textbox', { name: 'القسم' });
    expect((departmentField as HTMLInputElement).disabled).toBe(false);
    await user.type(departmentField, 'Cardiology Clinic');
    const specialtyField = within(dialog).getByRole('textbox', { name: 'التخصص' });
    expect((specialtyField as HTMLInputElement).disabled).toBe(false);
    await user.type(specialtyField, 'Cardiology');

    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '11:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (1)')).toBeTruthy();
    expect(within(dialog).getByText('11:00 - 11:30')).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          doctorName: 'Dr. Tarek Mansour, MD',
          specialty: 'Cardiology',
          startAtUtc: '2030-06-01T08:00:00.000Z',
          endAtUtc: '2030-06-01T08:30:00.000Z',
        }),
      }),
    );
  });

  it('a Doctor typing an existing department name submits with that department id', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    const twoDeptHospital = hospital({
      departments: [
        department(),
        department({
          id: SECOND_DEPARTMENT_ID,
          name: 'Orthopedics Clinic',
          specialty: 'Orthopedics',
          roomNumber: 'O-204',
        }),
      ],
    });
    mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([twoDeptHospital], 1));
      }
      if (options?.method === 'POST') return Promise.resolve([slot()]);
      // The visible slot is on 2030-06-02 so a 2030-06-01 window
      // never trips the overlap pre-check.
      if (path === '/hospital-bookings/schedules/slots') {
        return Promise.resolve(
          page(
            [slot({ startAtUtc: '2030-06-02T06:00:00.000Z', endAtUtc: '2030-06-02T07:00:00.000Z' })],
            1,
          ),
        );
      }
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة موعد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      await within(dialog).findByRole('heading', { name: 'مواعيدي في اليوم' }),
    ).toBeTruthy();

    // The department is free text — typing the Orthopedics name
    // resolves to its id, even though his existing slots are
    // Cardiology.
    await user.type(
      within(dialog).getByRole('textbox', { name: 'القسم' }),
      'Orthopedics Clinic',
    );
    await user.type(within(dialog).getByRole('textbox', { name: 'التخصص' }), 'Orthopedics');
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '11:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          departmentId: SECOND_DEPARTMENT_ID,
          specialty: 'Orthopedics',
          startAtUtc: '2030-06-01T08:00:00.000Z',
          endAtUtc: '2030-06-01T08:30:00.000Z',
        }),
      }),
    );
  });

  it('a Doctor typing a department that does not exist is blocked with an inline Arabic error and nothing is posted', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDefault();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    // Overwrite the valid department the helper typed with a name
    // no department in this hospital carries.
    const departmentField = within(dialog).getByRole('textbox', { name: 'القسم' });
    await user.clear(departmentField);
    await user.type(departmentField, 'قسم وهمي');
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '11:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(
      await within(dialog).findByText('القسم ده مش موجود في المستشفى — اكتب اسم قسم موجود.'),
    ).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeTruthy();
    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(0);
  });

  it('the specialty is free text — it is sent verbatim, not the department specialty', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDoctorBatch();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    // The helper typed the department specialty; replace it with
    // the Doctor's own wording — it must reach the backend as typed.
    const specialtyField = within(dialog).getByRole('textbox', { name: 'التخصص' });
    await user.clear(specialtyField);
    await user.type(specialtyField, 'قلب أطفال');
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '11:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          departmentId: DEPARTMENT_ID,
          specialty: 'قلب أطفال',
          startAtUtc: '2030-06-01T08:00:00.000Z',
          endAtUtc: '2030-06-01T08:30:00.000Z',
        }),
      }),
    );
  });

  it('appointment 45 / gap 15 in a 9–12 window generates 9:00–9:45, 10:00–10:45, 11:00–11:45', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDoctorBatch();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    // The examination length is the Doctor's own choice — 45 here,
    // not the 30 default.
    fireEvent.change(within(dialog).getByLabelText(/مدة الموعد/), {
      target: { value: '45' },
    });
    fireEvent.change(within(dialog).getByLabelText(/الفاصل بين المواعيد/), {
      target: { value: '15' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (3)')).toBeTruthy();
    expect(within(dialog).getByText('09:00 - 09:45')).toBeTruthy();
    expect(within(dialog).getByText('10:00 - 10:45')).toBeTruthy();
    expect(within(dialog).getByText('11:00 - 11:45')).toBeTruthy();
    // One week (the default) — no repeat note.
    expect(within(dialog).queryByText(/يتكرر كل أسبوع/)).toBeNull();

    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(3);
    expect(posts[0]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T06:00:00.000Z',
        endAtUtc: '2030-06-01T06:45:00.000Z',
      }),
    );
    expect(posts[1]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T07:00:00.000Z',
        endAtUtc: '2030-06-01T07:45:00.000Z',
      }),
    );
    expect(posts[2]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T08:00:00.000Z',
        endAtUtc: '2030-06-01T08:45:00.000Z',
      }),
    );
  });

  it('appointment 60 / gap 0 generates back-to-back hourly slots', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDoctorBatch();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/مدة الموعد/), {
      target: { value: '60' },
    });
    fireEvent.change(within(dialog).getByLabelText(/الفاصل بين المواعيد/), {
      target: { value: '0' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (3)')).toBeTruthy();
    expect(within(dialog).getByText('09:00 - 10:00')).toBeTruthy();
    expect(within(dialog).getByText('10:00 - 11:00')).toBeTruthy();
    expect(within(dialog).getByText('11:00 - 12:00')).toBeTruthy();

    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(3);
    expect(posts[0]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T06:00:00.000Z',
        endAtUtc: '2030-06-01T07:00:00.000Z',
      }),
    );
    expect(posts[1]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T07:00:00.000Z',
        endAtUtc: '2030-06-01T08:00:00.000Z',
      }),
    );
    expect(posts[2]?.[1]?.body).toEqual(
      expect.objectContaining({
        startAtUtc: '2030-06-01T08:00:00.000Z',
        endAtUtc: '2030-06-01T09:00:00.000Z',
      }),
    );
  });

  it('a window shorter than one appointment shows a validation message and creates nothing', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDefault();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '09:15' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(
      await within(dialog).findByText('فترة الفراغ أقصر من مدة الموعد.'),
    ).toBeTruthy();
    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(0);
  });

  it('a generated slot overlapping a visible slot is blocked before saving, naming the conflicting slot time', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDefault();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '10:00' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    // The conflicting slot's Cairo time is named — in the alert and
    // under the preview row — and nothing is posted.
    expect(
      await within(dialog).findAllByText('متداخل مع موعدك من 09:00 إلى 10:00.'),
    ).toHaveLength(2);
    expect(screen.queryByRole('dialog')).toBeTruthy();
    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(0);
  });

  it('repeat 2 weeks creates the same weekday slots in both weeks', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDoctorBatch();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/التكرار الأسبوعي/), {
      target: { value: '2' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');

    // The preview lists the first week's slots only, and states
    // the repeat.
    expect(within(dialog).getByText('المواعيد التي سيتم إنشاؤها (3)')).toBeTruthy();
    expect(within(dialog).getByText('يتكرر كل أسبوع لمدة 2 أسابيع.')).toBeTruthy();
    expect(within(dialog).getByText('09:00 - 09:30')).toBeTruthy();

    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(6);
    const starts = posts.map(
      ([, o]) => (o?.body as { startAtUtc?: string } | undefined)?.startAtUtc,
    );
    expect(starts).toEqual([
      '2030-06-01T06:00:00.000Z',
      '2030-06-01T07:00:00.000Z',
      '2030-06-01T08:00:00.000Z',
      '2030-06-08T06:00:00.000Z',
      '2030-06-08T07:00:00.000Z',
      '2030-06-08T08:00:00.000Z',
    ]);
  });

  it('repeat beyond 8 weeks is rejected by validation and creates nothing', async () => {
    const user = userEvent.setup();
    setSession(doctorSession);
    mockDoctorBatch();
    renderSlots();
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();

    const dialog = await openDoctorBatch(user);
    fireEvent.change(within(dialog).getByLabelText(/اليوم/), {
      target: { value: '2030-06-01' },
    });
    fireEvent.change(within(dialog).getByLabelText(/البداية/), {
      target: { value: '09:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/النهاية/), {
      target: { value: '12:00' },
    });
    fireEvent.change(within(dialog).getByLabelText(/التكرار الأسبوعي/), {
      target: { value: '9' },
    });
    await user.type(screen.getByRole('spinbutton', { name: 'رسوم الاستشارة (ج.م.)' }), '150');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة المواعيد' }));

    expect(
      await within(dialog).findByText('التكرار من أسبوع إلى 8 أسابيع.'),
    ).toBeTruthy();
    const posts = mockApiFetch.mock.calls.filter(
      ([p, options]) => p === '/hospital-bookings/schedules/slots' && options?.method === 'POST',
    );
    expect(posts).toHaveLength(0);
  });

  it("a Doctor's slots page is his own: header shows his name, no doctor column, no specialty filter", async () => {
    setSession(doctorSession);
    mockDefault();
    renderSlots();

    // The header carries his name (from his slot rows — the session
    // has no display name), not the generic "مواعيد الأطباء".
    expect(await screen.findByText('مواعيد Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.queryByText('مواعيد الأطباء')).toBeNull();

    // No doctor column — every row is his own.
    expect(screen.queryByRole('columnheader', { name: 'الطبيب' })).toBeNull();
    // No specialty filter — his specialty is the only one here; the
    // department and date filters stay.
    expect(screen.queryByLabelText('التخصص')).toBeNull();
    expect(screen.getByLabelText('القسم')).toBeTruthy();
    expect(screen.getByLabelText('من تاريخ')).toBeTruthy();
    expect(screen.getByLabelText('إلى تاريخ')).toBeTruthy();
  });

  it('a Doctor with no upcoming slots sees his own empty state and the fallback title', async () => {
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/hospital-bookings/hospitals') return Promise.resolve(page([hospital()], 1));
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([], 0));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();

    // No name to show with no slots — the title falls back to "مواعيدي".
    expect(await screen.findByText('مواعيدي')).toBeTruthy();
    expect(await screen.findByText('ليس لديك مواعيد قادمة بعد')).toBeTruthy();
    // Async wait, not getByText: the hospital pin effect refetches
    // the list right after the first empty render (loading flashes
    // in between), so the body must be awaited too.
    expect(
      await screen.findByText('اضغط «إضافة موعد» فوق لإنشاء موعد جديد.'),
    ).toBeTruthy();
    // Not the generic "no slots match the filters" copy — no filters set.
    expect(screen.queryByText('لا توجد مواعيد مطابقة للفلاتر')).toBeNull();
  });

  it('a Doctor with a date filter and no matches sees the filtered empty copy', async () => {
    setSession(doctorSession);
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/hospital-bookings/hospitals') return Promise.resolve(page([hospital()], 1));
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([], 0));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();

    expect(await screen.findByText('ليس لديك مواعيد قادمة بعد')).toBeTruthy();
    fireEvent.change(screen.getByLabelText('من تاريخ'), {
      target: { value: '2031-01-01' },
    });
    expect(await screen.findByText('لا توجد مواعيد مطابقة للفلاتر')).toBeTruthy();
    expect(screen.queryByText('ليس لديك مواعيد قادمة بعد')).toBeNull();
  });

  it('a Reception only reads availability: no create and no delete, locked to her tenant hospital, with no staff-list call', async () => {
    const user = userEvent.setup();
    setSession(receptionSession);
    mockReception();
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    // No create-slot button for Reception — the create half of the
    // old read-only rule stands — but she CAN delete slots now
    // (Adel, 2026-12-09: "والاستقبال يمسح عادي"), see
    // SLOT_DELETE_ROLES.
    expect(screen.queryByRole('button', { name: 'إضافة موعد' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'حذف' })).toBeNull();
    // Every row here is a free slot (the mock returns no bookings):
    // Available slots, shown with the success-tone badge.
    expect(screen.getAllByText('متاح').length).toBeGreaterThan(0);

    // The list query is pinned to her first tenant hospital — never
    // unscoped, never another tenant's hospital.
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
        query: { pageNumber: 1, pageSize: 100, hospitalCenterId: HOSPITAL_ID },
      });
    });
    expect(
      mockApiFetch.mock.calls
        .filter(([p]) => p === '/hospital-bookings/schedules/slots')
        .every(
          ([, o]) =>
            (o as { query?: { hospitalCenterId?: string } } | undefined)?.query
              ?.hospitalCenterId === HOSPITAL_ID,
        ),
    ).toBe(true);

    // No staff list: her doctor filter comes from slots, not /tenant/staff.
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);

    // Hospital filter offers only her tenant's hospitals, no "all".
    await user.click(screen.getByLabelText('المستشفى'));
    expect(screen.queryByRole('option', { name: 'الكل' })).toBeNull();
    expect(screen.queryByRole('option', { name: 'Other Tenant Hospital' })).toBeNull();
    expect(
      screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }),
    ).toBeTruthy();
  });

  it("a Doctor's slots list refetches every 30s so Reception's deletions show up live", async () => {
    vi.useFakeTimers();
    setSession(doctorSession);
    mockDefault();
    renderSlots();
    await waitForText('مواعيد Dr. Tarek Mansour, MD');
    const initial = slotsCalls().length;
    expect(initial).toBeGreaterThan(0);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(slotsCalls()).toHaveLength(initial + 1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(slotsCalls()).toHaveLength(initial + 2);
    // The refetch is the Doctor-forced query (his own id, his
    // hospital) — not an unscoped call.
    const lastQuery = (
      slotsCalls()[slotsCalls().length - 1]?.[1] as
        | { query?: Record<string, unknown> }
        | undefined
    )?.query;
    expect(lastQuery?.doctorUserId).toBe(DOCTOR_ID);
    expect(lastQuery?.hospitalCenterId).toBe(HOSPITAL_ID);
  });

  it('a TenantAdmin slots list does not poll', async () => {
    vi.useFakeTimers();
    mockDefault();
    renderSlots();
    await waitForText('Dr. Tarek Mansour, MD');
    const initial = slotsCalls().length;
    expect(initial).toBeGreaterThan(0);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(slotsCalls()).toHaveLength(initial);
  });

  it('a Reception slots list does not poll', async () => {
    vi.useFakeTimers();
    setSession(receptionSession);
    mockReception();
    renderSlots();
    await waitForText('Dr. Tarek Mansour, MD');
    // Two slots queries (her doctor-filter source + the page list)
    // — neither polls.
    const initial = slotsCalls().length;
    expect(initial).toBe(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(slotsCalls()).toHaveLength(initial);
  });

  it('a Reception filters by a doctor from her hospital slots, never the staff list', async () => {
    const user = userEvent.setup();
    setSession(receptionSession);
    mockReception();
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    // Doctors derived from the hospital's Available slots only.
    await user.click(screen.getByLabelText('الطبيب'));
    expect(
      screen.getByRole('option', { name: 'Dr. Tarek Mansour, MD — Cardiology' }),
    ).toBeTruthy();
    expect(screen.getByRole('option', { name: 'Dr. Sara Ali — Pediatrics' })).toBeTruthy();
    await user.click(
      screen.getByRole('option', { name: 'Dr. Tarek Mansour, MD — Cardiology' }),
    );

    // The list is now a fetch-all merge (slots + booked rows), so the
    // doctor-filtered call carries pageSize 100, not the old page 20.
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
        query: {
          pageNumber: 1,
          pageSize: 100,
          hospitalCenterId: HOSPITAL_ID,
          doctorUserId: DOCTOR_ID,
        },
      });
    });
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
  });

  it('a TenantAdmin with several hospitals defaults to "all my hospitals": one fetch-all call per hospital, never unscoped', async () => {
    const user = userEvent.setup();
    mockTenantAdminMultiHospital();
    renderSlots();

    // Merged rows from both of his hospitals, in server order.
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(await screen.findByText('Dr. Sara Ali')).toBeTruthy();

    // One fetch-all-pages call per hospital (pageSize 100) — the
    // endpoint takes a single hospitalCenterId, so "all my hospitals"
    // is a merge, never one call without an id.
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID, pageSize: 100 }),
      }),
    );
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/schedules/slots',
      expect.objectContaining({
        query: expect.objectContaining({
          hospitalCenterId: SECOND_HOSPITAL_ID,
          pageSize: 100,
        }),
      }),
    );
    // No slots call ran before the directory resolved, and no call
    // ever ran without one of his hospitals.
    const callPaths = mockApiFetch.mock.calls.map(([p]) => p);
    expect(callPaths.indexOf('/hospital-bookings/hospitals')).toBeLessThan(
      callPaths.indexOf('/hospital-bookings/schedules/slots'),
    );
    expectAllSlotsCallsScoped([HOSPITAL_ID, SECOND_HOSPITAL_ID]);

    // The dropdown lists his hospitals plus "all my hospitals" —
    // no "all tenants" option, no foreign hospital.
    await user.click(screen.getByLabelText('المستشفى'));
    expect(screen.queryByRole('option', { name: 'الكل' })).toBeNull();
    expect(screen.queryByRole('option', { name: 'Other Tenant Hospital' })).toBeNull();
    expect(screen.getByRole('option', { name: 'كل مستشفياتي' })).toBeTruthy();
    expect(
      screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }),
    ).toBeTruthy();
    expect(
      screen.getByRole('option', { name: 'Second Tenant Hospital' }),
    ).toBeTruthy();

    // Picking one hospital narrows to it, and reset restores the
    // "all my hospitals" merge.
    await user.click(screen.getByRole('option', { name: 'Second Tenant Hospital' }));
    await waitFor(() => {
      expect(screen.queryByText('Dr. Tarek Mansour, MD')).toBeNull();
    });
    expect(screen.getByText('Dr. Sara Ali')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة تعيين' }));
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.getByText('Dr. Sara Ali')).toBeTruthy();
    expectAllSlotsCallsScoped([HOSPITAL_ID, SECOND_HOSPITAL_ID]);
  });

  it('a TenantAdmin with one hospital is pinned to it, with only his hospitals in the dropdown', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([hospital(), otherTenantHospital()], 2));
      }
      if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([slot()], 1));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();

    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
        query: { pageNumber: 1, pageSize: 100, hospitalCenterId: HOSPITAL_ID },
      });
    });
    expectAllSlotsCallsScoped([HOSPITAL_ID]);

    await user.click(screen.getByLabelText('المستشفى'));
    expect(screen.queryByRole('option', { name: 'الكل' })).toBeNull();
    expect(screen.queryByRole('option', { name: 'كل مستشفياتي' })).toBeNull();
    expect(screen.queryByRole('option', { name: 'Other Tenant Hospital' })).toBeNull();
    expect(
      screen.getByRole('option', { name: 'GreenLife Specialist Hospital' }),
    ).toBeTruthy();
  });

  it('a TenantAdmin with no tenant hospitals makes no slots call and sees the no-tenant note', async () => {
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/hospital-bookings/hospitals') {
        return Promise.resolve(page([otherTenantHospital()], 1));
      }
      if (path === '/tenant/staff') return Promise.resolve(page([staff()], 1));
      if (path === '/hospital-bookings/schedules/slots') return Promise.resolve(page([slot()], 1));
      if (path === '/hospital-bookings/bookings') return Promise.resolve(page([], 0));
      return Promise.reject(new Error(`unexpected apiFetch path: ${path}`));
    });
    renderSlots();

    expect(await screen.findByTestId('slots-no-tenant')).toBeTruthy();
    expect(slotsCalls()).toHaveLength(0);
  });

  it('a Confirmed booking stays visible as a booked row marked "تم الحجز", merged in start-time order', async () => {
    mockSlotsAndBookings(
      [
        slot(),
        slot({
          id: 'ffffffff-ffff-ffff-ffff-ffffffffffff',
          doctorUserId: OTHER_DOCTOR_ID,
          doctorName: 'Dr. Sara Ali',
          specialty: 'Pediatrics',
          startAtUtc: '2030-06-01T10:00:00.000Z',
          endAtUtc: '2030-06-01T11:00:00.000Z',
        }),
      ],
      [booking({ paidAmount: 200 })],
    );
    renderSlots();

    expect(await screen.findByText('تم الحجز')).toBeTruthy();
    expect(screen.getByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('200 ج.م.')).toBeTruthy();
    // The booked row sits between the two free slots, in start-time
    // order — it neither vanishes nor jumps to the end.
    const bodyText = document.body.textContent ?? '';
    expect(bodyText.indexOf('Dr. Tarek Mansour, MD')).toBeLessThan(
      bodyText.indexOf('Ahmed Mahmoud'),
    );
    expect(bodyText.indexOf('Ahmed Mahmoud')).toBeLessThan(
      bodyText.indexOf('Dr. Sara Ali'),
    );
    expectAllBookingsCallsScoped([HOSPITAL_ID]);
  });

  it('a Cancelled booking adds no row — its released slot appears once as Available', async () => {
    mockSlotsAndBookings(
      [slot()],
      [
        booking({
          status: 'Cancelled',
          scheduledStartUtc: '2030-06-01T06:00:00.000Z',
          scheduledEndUtc: '2030-06-01T07:00:00.000Z',
        }),
      ],
    );
    renderSlots();

    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.queryByText('تم الحجز')).toBeNull();
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
    expect(screen.getAllByText('متاح')).toHaveLength(1);
  });

  it('a NoShow booking adds no row — its released slot appears once as Available', async () => {
    mockSlotsAndBookings(
      [slot()],
      [
        booking({
          status: 'NoShow',
          scheduledStartUtc: '2030-06-01T06:00:00.000Z',
          scheduledEndUtc: '2030-06-01T07:00:00.000Z',
        }),
      ],
    );
    renderSlots();

    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.queryByText('تم الحجز')).toBeNull();
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
    expect(screen.getAllByText('متاح')).toHaveLength(1);
  });

  it("a Doctor sees only his own booked rows — another doctor's booking never renders", async () => {
    setSession(doctorSession);
    mockSlotsAndBookings(
      [slot()],
      [
        booking(),
        booking({
          id: 'bbbbbbbb-0000-4000-8000-000000000002',
          doctorUserId: OTHER_DOCTOR_ID,
          doctorName: 'Dr. Sara Ali',
          specialty: 'Pediatrics',
          patientName: 'Sara Patient',
          scheduledStartUtc: '2030-06-01T10:00:00.000Z',
          scheduledEndUtc: '2030-06-01T11:00:00.000Z',
        }),
      ],
    );
    renderSlots();

    // Async waits throughout: a Doctor's list runs once unpinned
    // from mount, then again once the hospital pin settles — a
    // synchronous read in between can catch the refetch's loading
    // state.
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(await screen.findByText('تم الحجز')).toBeTruthy();
    await waitFor(() => {
      expect(screen.queryByText('Sara Patient')).toBeNull();
      // The bookings leg is forced to his own id, pinned to his hospital.
      expect(bookingsCalls().at(-1)?.[1]).toMatchObject({
        query: expect.objectContaining({
          doctorUserId: DOCTOR_ID,
          hospitalCenterId: HOSPITAL_ID,
        }),
      });
    });
  });

  it('a booked row has no delete button — only free slots can be deleted', async () => {
    setSession(tenantAdminSession);
    mockSlotsAndBookings([slot()], [booking()]);
    renderSlots();

    expect(await screen.findByText('تم الحجز')).toBeTruthy();
    // One free slot → one delete button; the booked row adds none.
    expect(screen.getAllByRole('button', { name: 'حذف' })).toHaveLength(1);
  });

  it('a TenantAdmin cannot publish slots (the doctor does) but can still delete a free one', async () => {
    mockDefault();
    renderSlots();
    expect(await screen.findByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'إضافة موعد' })).toBeNull();
    expect(screen.getAllByRole('button', { name: 'حذف' }).length).toBeGreaterThan(0);
  });
});
