import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { menuOption, menuOptions, pickOption } from '@/test/muiSelect';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { deskOpsLocale } from '@/shared/i18n/locales/modules/deskOps';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { evaluateAccess } from '@/features/access-control/policy';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import type { BookingResponse, HospitalCenterResponse, ScheduleSlotResponse } from '../api/types';
import { BookingsPage } from './BookingsPage';

// PagedResult lives on the consultation api (re-exported shape used by
// the hospital-bookings api layer).
import type { PagedResult as ConsultationPagedResult } from '@/features/consultation/api/consultationApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));
vi.mock('@/features/reports/api/reportsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/features/reports/api/reportsApi')>()),
  saveBlob: vi.fn(),
}));

// The deskOps locale module is registered by the app's locale index;
// register it here too so the test does not depend on that wiring.
i18n.addResourceBundle('ar', 'translation', { deskOps: deskOpsLocale.ar }, true, false);
i18n.addResourceBundle('en', 'translation', { deskOps: deskOpsLocale.en }, true, false);

const mockApiFetch = vi.mocked(apiFetch);

const HOSPITAL_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const SECOND_HOSPITAL_ID = 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee';
const OTHER_HOSPITAL_ID = 'cccccccc-cccc-cccc-cccc-cccccccccccc';
const OTHER_TENANT_ID = '22222222-2222-2222-2222-222222222222';
const DEPT_ID = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const PATIENT_ID = '44444444-4444-4444-4444-444444444444';
const SLOT_ID = 'dddddddd-dddd-dddd-dddd-dddddddddddd';

const receptionEnt: Entitlements = {
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [P.consultationCaseView],
};

function accessValue(ent: Entitlements, role: string | null): AccessContextValue {
  return {
    status: 'ready',
    entitlements: ent,
    role,
    refresh: async () => {},
    check: (req) => evaluateAccess(ent, role, req),
    hasModule: (m) => evaluateAccess(ent, role, { module: m }).allowed,
    can: (p) => evaluateAccess(ent, role, { permission: p }).allowed,
  };
}

function booking(overrides: Partial<BookingResponse> = {}): BookingResponse {
  return {
    id: 'b1',
    bookingNumber: 'HB-20261209-A1B2C3D4',
    hospitalCenterId: HOSPITAL_ID,
    hospitalName: 'GreenLife Specialist Hospital',
    departmentId: DEPT_ID,
    departmentName: 'Cardiology Clinic',
    scheduleSlotId: SLOT_ID,
    patientId: PATIENT_ID,
    patientName: 'أحمد محمد',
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
    paidAtUtc: '2026-12-09T09:00:00Z',
    scheduledStartUtc: '2026-12-10T09:00:00Z',
    scheduledEndUtc: '2026-12-10T09:30:00Z',
    bookedAtUtc: '2026-12-09T09:00:00Z',
    arrivedAtUtc: '2026-12-09T09:00:00Z',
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
    tenantId: '11111111-1111-1111-1111-111111111111',
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [
      { id: DEPT_ID, hospitalCenterId: HOSPITAL_ID, name: 'Cardiology Clinic', specialty: 'Cardiology', roomNumber: 'C-101', isActive: true },
    ],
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

function secondTenantHospital(): HospitalCenterResponse {
  return {
    id: SECOND_HOSPITAL_ID,
    tenantId: '11111111-1111-1111-1111-111111111111',
    name: 'Second Tenant Hospital',
    centerType: 'Hospital',
    address: '9 Second St, Cairo',
    phone: '+20225550300',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [],
  };
}

function slot(): ScheduleSlotResponse {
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
  };
}

function staff(): TenantStaffResponse {
  return {
    id: DOCTOR_ID,
    tenantId: '11111111-1111-1111-1111-111111111111',
    email: 'tarek@example.com',
    phoneNumber: '+201001112233',
    fullName: 'Dr. Tarek Mansour, MD',
    role: 'Doctor',
    isActive: true,
    createdAtUtc: '2026-12-01T08:00:00Z',
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): ConsultationPagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

function mockBackend(bookings: BookingResponse[]) {
  mockBackendWithHospitals(bookings, [hospital()]);
}

const FOLLOW_UP_PATH = `/hospital-bookings/patients/${PATIENT_ID}/follow-up-eligibility`;
const NOT_ELIGIBLE = { eligible: false, windowDays: 0, originalBookingId: null, windowEndsAtUtc: null };

function mockBackendWithHospitals(
  bookings: BookingResponse[],
  hospitalsList: HospitalCenterResponse[],
  extra: { followUp?: unknown; quote?: unknown } = {},
) {
  mockApiFetch.mockImplementation(async (path: string) => {
    if (path === '/hospital-bookings/bookings') return page(bookings);
    if (path === '/hospital-bookings/hospitals') return page(hospitalsList);
    if (path === '/hospital-bookings/schedules/slots') return page([slot()]);
    if (path === '/hospital-bookings/bookings/walk-in') return booking();
    if (path === '/tenant/staff') return page([staff()]);
    if (path === FOLLOW_UP_PATH) return extra.followUp ?? NOT_ELIGIBLE;
    if (path === '/billing/price-quote') {
      if (extra.quote instanceof Error) throw extra.quote;
      if (extra.quote) return extra.quote;
      throw new ApiError(404, 'No price applies to this service.', { code: 'PRICE_NOT_SET' });
    }
    if (path === '/hospital-bookings/bookings/b1/receipt.pdf') return new Blob(['%PDF'], { type: 'application/pdf' });
    throw new Error(`unexpected apiFetch path in test: ${path}`);
  });
}

function renderPage(role: string | null) {
  return renderWithProviders(
    <AccessContext.Provider value={accessValue(receptionEnt, role)}>
      <BookingsPage />
    </AccessContext.Provider>,
  );
}

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

const receptionSession: Session = {
  user: { id: '99999999-9999-9999-9999-999999999999', role: 'Reception', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

const tenantAdminSession: Session = {
  user: { id: '99999999-9999-9999-9999-999999999999', role: 'TenantAdmin', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  // Reception tests run with a tenant session (production Reception
  // always has one); Doctor tests override with doctorSession.
  useAuthStore.getState().setSession(receptionSession);
});

afterEach(() => {
  useAuthStore.getState().clearSession();
  vi.useRealTimers();
});

/** Every GET /bookings call made so far. */
function bookingsCalls() {
  return mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/bookings');
}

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

describe('BookingsPage', () => {
  it('renders bookings in server order (no client-side re-sort)', async () => {
    const first = booking({ id: 'b1', bookingNumber: 'HB-20261209-11111111', priority: 'Emergency', scheduledStartUtc: '2026-12-10T09:00:00Z' });
    const second = booking({ id: 'b2', bookingNumber: 'HB-20261209-22222222', priority: 'Normal', scheduledStartUtc: '2026-12-10T09:00:00Z', patientName: 'منى علي' });
    mockBackend([first, second]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-11111111');
    const rows = screen.getAllByRole('row').slice(1);
    expect(rows[0]?.textContent).toContain('HB-20261209-11111111');
    expect(rows[1]?.textContent).toContain('HB-20261209-22222222');
  });

  it('status chip changes the query to that status (and resets to page 1)', async () => {
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/bookings',
      expect.objectContaining({ query: expect.objectContaining({ status: undefined, pageNumber: 1, pageSize: 20 }) }),
    );

    { const u = userEvent.setup(); await u.click(screen.getByTestId('bookings-status')); await u.click(screen.getByTestId('bookings-status-Confirmed')); }

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({ query: expect.objectContaining({ status: 'Confirmed', pageNumber: 1 }) }),
      ),
    );
  });

  it('type chip filters to Online bookings', async () => {
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await userEvent.setup().click(screen.getByTestId('bookings-type-Online'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({ query: expect.objectContaining({ bookingType: 'Online' }) }),
      ),
    );
  });

  it('a Doctor queries only their own bookings and has no doctor filter', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend([booking()]);
    renderPage('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/bookings',
      expect.objectContaining({ query: expect.objectContaining({ doctorUserId: DOCTOR_ID }) }),
    );
    // No doctor filter at all for a Doctor — the query is forced to
    // self, so a disabled single-option select would be clutter; the
    // raw user id never appears on display, and the staff list is
    // never fetched for a Doctor.
    expect(screen.queryByTestId('bookings-filter-doctor')).toBeNull();
    expect(document.body.textContent).not.toContain(DOCTOR_ID);
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
    // A Doctor cannot create walk-ins (HospitalFrontDesk policy).
    expect(screen.queryByTestId('walk-in-open')).toBeNull();
  });

  it("a Doctor's bookings page shows his name in the header and no doctor column", async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend([booking()]);
    renderPage('Doctor');

    // The header carries his name (from his booking rows — the
    // session has no display name), not the generic "الحجوزات".
    expect(await screen.findByText('حجوزات Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.queryByText('الحجوزات')).toBeNull();
    // No doctor column — every row is his own.
    expect(screen.queryByRole('columnheader', { name: 'الطبيب' })).toBeNull();
  });

  it('a Doctor with no bookings sees the fallback header', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend([]);
    renderPage('Doctor');

    // No name to show with no bookings — the title falls back to "حجوزاتي".
    expect(await screen.findByText('حجوزاتي')).toBeTruthy();
  });

  it('a TenantAdmin picks the doctor from the staff-list dropdown, never a free-text id', async () => {
    const user = userEvent.setup();
    useAuthStore.getState().setSession(tenantAdminSession);
    mockBackend([booking()]);
    renderPage('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/staff',
      expect.objectContaining({ query: expect.objectContaining({ role: 'Doctor', isActive: true }) }),
    );
    const doctorSelect = screen.getByTestId('bookings-filter-doctor') as HTMLSelectElement;
    expect(doctorSelect.tagName).toBe('INPUT');
    await waitFor(async () =>
      expect((await menuOption(doctorSelect, `${DOCTOR_ID}`))).toBeTruthy(),
    );
    await pickOption(user, doctorSelect, DOCTOR_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({ query: expect.objectContaining({ doctorUserId: DOCTOR_ID }) }),
      ),
    );
  });

  it('a Doctor has no hospital filter and the query stays pinned to his first tenant hospital', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackendWithHospitals([booking()], [hospital(), otherTenantHospital()]);
    renderPage('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    // No hospital filter control — he cannot change the hospital, so
    // the query pins to the first tenant hospital by state.
    expect(screen.queryByTestId('bookings-filter-hospital')).toBeNull();
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({
          query: expect.objectContaining({ doctorUserId: DOCTOR_ID, hospitalCenterId: HOSPITAL_ID }),
        }),
      ),
    );
  });

  it('a Doctor whose tenant has no hospitals gets no hospital filter and still queries only self', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackendWithHospitals([booking()], [otherTenantHospital()]);
    renderPage('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await waitFor(async () => expect(screen.queryByTestId('bookings-filter-hospital')).toBeNull());
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/bookings',
      expect.objectContaining({
        query: expect.objectContaining({ doctorUserId: DOCTOR_ID, hospitalCenterId: undefined }),
      }),
    );
  });

  it('clearFilters keeps a Doctor pinned to their first tenant hospital', async () => {
    const user = userEvent.setup();
    useAuthStore.getState().setSession(doctorSession);
    mockBackendWithHospitals([booking()], [hospital(), secondTenantHospital()]);
    renderPage('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    // The query starts pinned to the first tenant hospital.
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({
          query: expect.objectContaining({ doctorUserId: DOCTOR_ID, hospitalCenterId: HOSPITAL_ID }),
        }),
      ),
    );

    // Change a filter he CAN change, then clear — the hospital pin
    // must survive (there is no hospital control to change it with).
    await user.click(screen.getByTestId('bookings-status'));
    await user.click(screen.getByTestId('bookings-status-Confirmed'));
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({
          query: expect.objectContaining({ status: 'Confirmed', hospitalCenterId: HOSPITAL_ID }),
        }),
      ),
    );

    await user.click(screen.getByRole('button', { name: 'مسح الفلاتر' }));
    await waitFor(async () => {
      const calls = bookingsCalls();
      const last = calls[calls.length - 1]?.[1] as
        | { query?: Record<string, unknown> }
        | undefined;
      expect(last?.query?.status).toBeUndefined();
      expect(last?.query?.hospitalCenterId).toBe(HOSPITAL_ID);
      expect(last?.query?.doctorUserId).toBe(DOCTOR_ID);
    });
  });

  it('a Receptionist sees only their own tenant hospitals, no "all" option, defaulted to the first one', async () => {
    mockBackendWithHospitals([booking()], [hospital(), otherTenantHospital()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    const select = screen.getByTestId('bookings-filter-hospital') as HTMLSelectElement;
    // Default pins to the first tenant hospital once the directory loads.
    await waitFor(async () => expect(select.value).toBe(HOSPITAL_ID));
    expect((await menuOption(select, 'all'))).toBeNull();
    expect((await menuOption(select, `${HOSPITAL_ID}`))).toBeTruthy();
    expect((await menuOption(select, `${OTHER_HOSPITAL_ID}`))).toBeNull();
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({
          query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }),
        }),
      ),
    );
    // The doctor filter is a dropdown of the selected hospital's
    // slot doctors — never the TenantAdmin-only staff list.
    const doctorSelect = screen.getByTestId('bookings-filter-doctor') as HTMLSelectElement;
    expect(doctorSelect.tagName).toBe('INPUT');
    await waitFor(async () =>
      expect((await menuOption(doctorSelect, `${DOCTOR_ID}`))).toBeTruthy(),
    );
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
  });

  it('a Receptionist whose tenant has no hospitals sees the no-tenant note and makes no bookings call', async () => {
    useAuthStore.getState().setSession({
      ...receptionSession,
      user: { ...receptionSession.user, tenantId: OTHER_TENANT_ID },
    });
    mockBackendWithHospitals([booking()], [hospital()]);
    renderPage('Reception');

    expect(await screen.findByTestId('bookings-no-tenant')).toBeTruthy();
    expect(
      screen.getByText('لا يوجد مستأجر مرتبط بهذه الجلسة، لذلك لا يمكن عرض حجوزات مستشفاك.'),
    ).toBeTruthy();
    expect(screen.queryByTestId('bookings-filter-hospital')).toBeNull();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      '/hospital-bookings/bookings',
      expect.anything(),
    );
  });

  it('a Receptionist sees the walk-in button; a Doctor does not', async () => {
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByTestId('walk-in-open')).toBeTruthy();
  });

  it('walk-in ad-hoc: a negative fee is blocked client-side, a valid fee posts the ad-hoc body', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    expect(screen.getByTestId('walk-in-dialog')).toBeTruthy();

    await user.type(screen.getByTestId('walk-in-patient-id'), PATIENT_ID);
    await pickOption(user, screen.getByTestId('walk-in-mode'), 'adhoc');
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await pickOption(user, screen.getByTestId('walk-in-department'), DEPT_ID);
    // Reception's ad-hoc doctor field is a dropdown of the hospital's
    // slot doctors (no free-text id, no staff list).
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-doctor-id'), `${DOCTOR_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-doctor-id'), DOCTOR_ID);
    fireEvent.change(screen.getByTestId('walk-in-start'), { target: { value: '2026-12-11T10:00' } });
    fireEvent.change(screen.getByTestId('walk-in-end'), { target: { value: '2026-12-11T10:30' } });
    fireEvent.change(screen.getByTestId('walk-in-fee'), { target: { value: '-5' } });

    // Negative fee disables submit and shows the inline error.
    expect((screen.getByTestId('walk-in-submit') as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText('الرسوم لا يمكن أن تكون سالبة.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      '/hospital-bookings/bookings/walk-in',
      expect.anything(),
    );

    fireEvent.change(screen.getByTestId('walk-in-fee'), { target: { value: '200' } });
    await user.click(screen.getByTestId('walk-in-submit'));

    // datetime-local values are wall time in the browser's zone; the
    // dialog posts them as UTC instants, so the expected instants are
    // computed in the same zone (the test must pass on any machine TZ).
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({
            patientId: PATIENT_ID,
            paymentMethod: 'Cash',
            hospitalCenterId: HOSPITAL_ID,
            departmentId: DEPT_ID,
            doctorUserId: DOCTOR_ID,
            scheduledStartUtc: new Date('2026-12-11T10:00').toISOString(),
            scheduledEndUtc: new Date('2026-12-11T10:30').toISOString(),
            fee: 200,
          }),
        }),
      ),
    );
  });

  it('walk-in slot path posts the slot fee with no fee input, showing it read-only', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    // Slot mode has no fee input — the fee comes from the slot (§20.4).
    expect(screen.queryByTestId('walk-in-fee')).toBeNull();
    expect(screen.queryByTestId('walk-in-fee-from-slot')).toBeNull();
    await user.type(screen.getByTestId('walk-in-patient-id'), PATIENT_ID);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    // The slot's fee (150) shows read-only; still no fee input.
    expect(screen.getByTestId('walk-in-fee-from-slot').textContent).toBe(
      'الرسوم: 150 ج.م. (من المعاد)',
    );
    expect(screen.queryByTestId('walk-in-fee')).toBeNull();
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: PATIENT_ID, scheduleSlotId: SLOT_ID, fee: 150 }),
        }),
      ),
    );
  });

  it('walk-in known-patient picker label is always shrunk so it never overlaps the border', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    // §20.4 addition: the dialog's select labels force `shrink` — in
    // RTL the outlined notch could fail to cut and the border struck
    // through the known-patient label. (The fieldset legend renders
    // the same text in a span, so the label is queried by selector.)
    const label = screen.getByTestId('walk-in-known-patient').closest('.MuiFormControl-root')!.querySelector('.MuiInputLabel-root')!;
    expect(label.textContent).toContain('مريض معروف');
    expect(label.classList.contains('MuiInputLabel-shrink')).toBe(true);
  });

  it('walk-in known-patient picker lists deduped patients by name, unknowns last', async () => {
    const user = userEvent.setup();
    const saraId = '55555555-5555-5555-5555-555555555555';
    const unknownId = '66666666-6666-6666-6666-666666666666';
    mockBackend([
      booking(),
      booking({ id: 'b2', bookingNumber: 'HB-20261209-B2', patientId: saraId, patientName: 'سارة علي' }),
      booking({ id: 'b3', bookingNumber: 'HB-20261209-B3', patientId: PATIENT_ID, patientName: 'أحمد محمد' }),
      booking({ id: 'b4', bookingNumber: 'HB-20261209-B4', patientId: unknownId, patientName: null }),
    ]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    const picker = screen.getByTestId('walk-in-known-patient') as HTMLSelectElement;
    const options = await menuOptions(picker);
    // Deduped (أحمد appears in two bookings, once in the picker),
    // sorted by name, unknown names last (short id as the label).
    expect(options.map((o) => o.value)).toEqual(['', PATIENT_ID, saraId, unknownId]);
    expect(options.map((o) => o.textContent)).toEqual([
      '— اختر مريضًا —',
      'أحمد محمد',
      'سارة علي',
      '66666666',
    ]);
  });

  it('walk-in picking a known patient submits that patient id', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await pickOption(user, screen.getByTestId('walk-in-known-patient'), PATIENT_ID);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: PATIENT_ID, scheduleSlotId: SLOT_ID }),
        }),
      ),
    );
  });

  it('walk-in manual new-patient id still works with the picker empty', async () => {
    const user = userEvent.setup();
    const newPatientId = '77777777-7777-7777-7777-777777777777';
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.type(screen.getByTestId('walk-in-patient-id'), newPatientId);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: newPatientId, scheduleSlotId: SLOT_ID }),
        }),
      ),
    );
  });

  it('walk-in manual id wins over the known-patient picker when both are set', async () => {
    const user = userEvent.setup();
    const newPatientId = '77777777-7777-7777-7777-777777777777';
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await pickOption(user, screen.getByTestId('walk-in-known-patient'), PATIENT_ID);
    await user.type(screen.getByTestId('walk-in-patient-id'), newPatientId);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: newPatientId, scheduleSlotId: SLOT_ID }),
        }),
      ),
    );
  });

  it('walk-in with neither a known patient nor a manual id shows the patient-required error and posts nothing', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.click(screen.getByTestId('walk-in-submit'));

    expect((await screen.findByTestId('walk-in-form-error')).textContent).toBe(
      'اختر مريضًا من القائمة أو أدخل معرّف مريض جديد.',
    );
    expect(
      mockApiFetch.mock.calls.filter(
        ([p, o]) => p === '/hospital-bookings/bookings/walk-in' && o?.method === 'POST',
      ),
    ).toHaveLength(0);
  });

  it('walk-in short-number patient id ("4432435") is blocked client-side with the Arabic format error and posts nothing', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.type(screen.getByTestId('walk-in-patient-id'), '4432435');
    await user.click(screen.getByTestId('walk-in-submit'));

    // Inline error on the field (§20.2), not the raw English 400.
    expect(await screen.findByText('اختار المريض من نتايج البحث.')).toBeTruthy();
    expect(screen.getByTestId('walk-in-dialog')).toBeTruthy();
    expect(
      mockApiFetch.mock.calls.filter(
        ([p, o]) => p === '/hospital-bookings/bookings/walk-in' && o?.method === 'POST',
      ),
    ).toHaveLength(0);
  });

  it('walk-in non-GUID patient id ("abc") is blocked the same way', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.type(screen.getByTestId('walk-in-patient-id'), 'abc');
    await user.click(screen.getByTestId('walk-in-submit'));

    expect(await screen.findByText('اختار المريض من نتايج البحث.')).toBeTruthy();
    expect(
      mockApiFetch.mock.calls.filter(
        ([p, o]) => p === '/hospital-bookings/bookings/walk-in' && o?.method === 'POST',
      ),
    ).toHaveLength(0);
  });

  it('walk-in malformed manual id still blocks even when a known patient is picked', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await pickOption(user, screen.getByTestId('walk-in-known-patient'), PATIENT_ID);
    await user.type(screen.getByTestId('walk-in-patient-id'), '4432435');
    await user.click(screen.getByTestId('walk-in-submit'));

    // The manual value wins when both are set, so its malformed
    // format blocks the submit despite the valid pick.
    expect(await screen.findByText('اختار المريض من نتايج البحث.')).toBeTruthy();
    expect(
      mockApiFetch.mock.calls.filter(
        ([p, o]) => p === '/hospital-bookings/bookings/walk-in' && o?.method === 'POST',
      ),
    ).toHaveLength(0);
  });

  it('walk-in braced GUID manual id submits normally', async () => {
    const user = userEvent.setup();
    const bracedId = '{77777777-7777-7777-7777-777777777777}';
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    // user.type cannot type a literal '{' (it starts a key
    // descriptor), so set a braced GUID with a change event.
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: bracedId } });
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: bracedId, scheduleSlotId: SLOT_ID }),
        }),
      ),
    );
  });

  it('walk-in server 400 on the patient id format maps to the Arabic message (dialog stays open)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation(async (path: string) => {
      if (path === '/hospital-bookings/bookings') return page([booking()]);
      if (path === '/hospital-bookings/hospitals') return page([hospital()]);
      if (path === '/hospital-bookings/schedules/slots') return page([slot()]);
      if (path === '/hospital-bookings/bookings/walk-in') {
        throw new ApiError(400, 'The submitted data format is invalid.');
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.type(screen.getByTestId('walk-in-patient-id'), PATIENT_ID);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    // Friendly Arabic toast (not the raw English backend message) +
    // dialog still open for a retry with a corrected id.
    await screen.findByText('اختار المريض من نتايج البحث.');
    expect(screen.getByTestId('walk-in-dialog')).toBeTruthy();
  });

  it('walk-in for Reception offers only tenant hospitals, defaulted to the first one, with no staff calls', async () => {
    const user = userEvent.setup();
    mockBackendWithHospitals([booking()], [hospital(), otherTenantHospital()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    const hospitalSelect = screen.getByTestId('walk-in-hospital') as HTMLSelectElement;
    expect(hospitalSelect.value).toBe(HOSPITAL_ID);
    expect((await menuOption(hospitalSelect, `${OTHER_HOSPITAL_ID}`))).toBeNull();
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/staff')).toHaveLength(0);
  });

  it('walk-in 409 ONLINE_PAID_SLOT_PROTECTED keeps the dialog open (friendly error, no crash)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation(async (path: string) => {
      if (path === '/hospital-bookings/bookings') return page([booking()]);
      if (path === '/hospital-bookings/hospitals') return page([hospital()]);
      if (path === '/hospital-bookings/schedules/slots') return page([slot()]);
      if (path === '/hospital-bookings/bookings/walk-in') {
        throw new ApiError(409, 'This slot is reserved by a confirmed and paid online booking and cannot be displaced.', {
          code: 'ONLINE_PAID_SLOT_PROTECTED',
        });
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await user.type(screen.getByTestId('walk-in-patient-id'), PATIENT_ID);
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({ query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID }) }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    // Friendly toast + dialog still open for a retry with another slot.
    // (byText, not byRole: while the dialog modal is open MUI marks the
    // rest of the tree aria-hidden, which hides the toast from role
    // queries.)
    await screen.findByText('هذا الوقت محجوز لمريض أونلاين دفع بالفعل ولا يمكن استبداله. اختر وقتًا آخر.');
    expect(screen.getByTestId('walk-in-dialog')).toBeTruthy();
  });

  it('a SuperAdmin gets no walk-in button (HospitalFrontDeskWrite is TenantAdmin/Reception only)', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockBackend([booking()]);
    renderPage('SuperAdmin');

    // (The route is TenantAdmin/Reception/Doctor; only the button is checked here.)
    await waitFor(async () =>
      expect(mockApiFetch.mock.calls.some(([p]) => p === '/hospital-bookings/hospitals')).toBe(true),
    );
    expect(screen.getAllByText('الحجوزات').length).toBeGreaterThan(0);
    expect(screen.queryByTestId('walk-in-open')).toBeNull();
  });

  it('the walk-in button is disabled while the hospital bookings module is read-only', async () => {
    mockBackend([booking()]);
    renderWithProviders(
      <AccessContext.Provider
        value={{ ...accessValue(receptionEnt, 'Reception'), isReadOnly: (m) => m === 'hospitalBookings' }}
      >
        <BookingsPage />
      </AccessContext.Provider>,
    );

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect((screen.getByTestId('walk-in-open') as HTMLButtonElement).disabled).toBe(true);
  });

  it('walk-in slot path: an eligible free follow-up is announced and posted as useFreeFollowUp', async () => {
    const user = userEvent.setup();
    mockBackendWithHospitals([booking()], [hospital()], {
      followUp: { eligible: true, windowDays: 14, originalBookingId: 'b0', windowEndsAtUtc: '2026-12-20T09:00:00Z' },
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: PATIENT_ID } });
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);

    // Asked for the slot's doctor at the slot's start time.
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        FOLLOW_UP_PATH,
        expect.objectContaining({ query: { doctorUserId: DOCTOR_ID, at: '2026-12-10T09:00:00Z' } }),
      ),
    );
    const notice = await screen.findByTestId('walk-in-follow-up');
    expect(notice.textContent).toContain('14');
    await user.click(screen.getByLabelText(deskOpsLocale.ar.followUp.use));
    // The backend still requires a Cash/Card/POS method; it is not charged.
    expect((screen.getByTestId('walk-in-payment-method') as HTMLSelectElement).disabled).toBe(true);
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({
          method: 'POST',
          body: expect.objectContaining({ patientId: PATIENT_ID, scheduleSlotId: SLOT_ID, paymentMethod: 'Cash', useFreeFollowUp: true }),
        }),
      ),
    );
  });

  it('walk-in: a free follow-up ticked for one patient is not carried over to another patient', async () => {
    const user = userEvent.setup();
    const OTHER_PATIENT = '99999999-9999-4999-8999-999999999999';
    const eligible = { eligible: true, windowDays: 14, originalBookingId: 'b0', windowEndsAtUtc: '2026-12-20T09:00:00Z' };
    mockBackendWithHospitals([booking()], [hospital()], { followUp: eligible });
    const base = mockApiFetch.getMockImplementation()!;
    mockApiFetch.mockImplementation(async (path: string, options?: Parameters<typeof base>[1]) => {
      // The other patient is eligible too, with a different original visit.
      if (path === `/hospital-bookings/patients/${OTHER_PATIENT}/follow-up-eligibility`) return { ...eligible, originalBookingId: 'b9' };
      return base(path, options);
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: PATIENT_ID } });
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await screen.findByTestId('walk-in-follow-up');
    await user.click(screen.getByLabelText(deskOpsLocale.ar.followUp.use));
    expect((screen.getByTestId('walk-in-payment-method') as HTMLSelectElement).disabled).toBe(true);

    // The desk switches to another (also eligible) patient: the tick stays with the first one.
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: OTHER_PATIENT } });
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/patients/${OTHER_PATIENT}/follow-up-eligibility`,
        expect.anything(),
      ),
    );
    await screen.findByTestId('walk-in-follow-up');
    expect((screen.getByLabelText(deskOpsLocale.ar.followUp.use) as HTMLInputElement).checked).toBe(false);
    expect((screen.getByTestId('walk-in-payment-method') as HTMLSelectElement).disabled).toBe(false);

    await user.click(screen.getByTestId('walk-in-submit'));
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/walk-in', expect.objectContaining({ method: 'POST' })),
    );
    const call = mockApiFetch.mock.calls.find(([p]) => p === '/hospital-bookings/bookings/walk-in')!;
    const body = (call[1] as { body: Record<string, unknown> }).body;
    expect(body.patientId).toBe(OTHER_PATIENT);
    expect(body.useFreeFollowUp).toBeUndefined();
  });

  it('walk-in without an eligible follow-up shows no notice and never posts useFreeFollowUp', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: PATIENT_ID } });
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await waitFor(async () => expect(mockApiFetch.mock.calls.some(([p]) => p === FOLLOW_UP_PATH)).toBe(true));
    expect(screen.queryByTestId('walk-in-follow-up')).toBeNull();
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/walk-in', expect.anything()),
    );
    const call = mockApiFetch.mock.calls.find(([p]) => p === '/hospital-bookings/bookings/walk-in');
    const options = call?.[1] as { body?: Record<string, unknown> } | undefined;
    expect(options?.body).toBeDefined();
    expect(options?.body).not.toHaveProperty('useFreeFollowUp');
  });

  it('walk-in ad-hoc shows the list price for the doctor and never overwrites the typed fee', async () => {
    const user = userEvent.setup();
    mockBackendWithHospitals([booking()], [hospital()], {
      quote: {
        priceListItemId: 'pli', priceListId: 'pl', billableServiceId: 'svc', serviceType: 'OutpatientExamination',
        code: 'EXAM', name: 'Examination', unit: 'PerVisit', unitPrice: 250, currency: 'EGP', isPayerPrice: false, payerId: null,
      },
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: PATIENT_ID } });
    await pickOption(user, screen.getByTestId('walk-in-mode'), 'adhoc');
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await pickOption(user, screen.getByTestId('walk-in-department'), DEPT_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-doctor-id'), `${DOCTOR_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-doctor-id'), DOCTOR_ID);

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/billing/price-quote',
        expect.objectContaining({
          query: { serviceType: 'OutpatientExamination', branchId: HOSPITAL_ID, doctorUserId: DOCTOR_ID, departmentId: DEPT_ID },
        }),
      ),
    );
    expect((await screen.findByTestId('walk-in-list-price')).textContent).toContain('250 ج.م.');
    // The fee input stays empty — the desk decides; empty charges the list price.
    expect((screen.getByTestId('walk-in-fee') as HTMLInputElement).value).toBe('');

    fireEvent.change(screen.getByTestId('walk-in-start'), { target: { value: '2026-12-11T10:00' } });
    fireEvent.change(screen.getByTestId('walk-in-end'), { target: { value: '2026-12-11T10:30' } });
    fireEvent.change(screen.getByTestId('walk-in-fee'), { target: { value: '200' } });
    expect(screen.getByText(deskOpsLocale.ar.price.overrideNote)).toBeTruthy();
    await user.click(screen.getByTestId('walk-in-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/walk-in',
        expect.objectContaining({ body: expect.objectContaining({ doctorUserId: DOCTOR_ID, fee: 200 }) }),
      ),
    );
  });

  it('walk-in ad-hoc with no list price (PRICE_NOT_SET) says so', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    await pickOption(user, screen.getByTestId('walk-in-mode'), 'adhoc');
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await pickOption(user, screen.getByTestId('walk-in-department'), DEPT_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-doctor-id'), `${DOCTOR_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-doctor-id'), DOCTOR_ID);

    expect((await screen.findByTestId('walk-in-price-not-set')).textContent).toBe(deskOpsLocale.ar.price.notSet);
  });

  it('after a successful walk-in the done view prints the receipt PDF', async () => {
    const user = userEvent.setup();
    mockBackend([booking()]);
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('walk-in-open'));
    fireEvent.change(screen.getByTestId('walk-in-patient-id'), { target: { value: PATIENT_ID } });
    await pickOption(user, screen.getByTestId('walk-in-hospital'), HOSPITAL_ID);
    await waitFor(async () =>
      expect((await menuOption(screen.getByTestId('walk-in-slot'), `${SLOT_ID}`))).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('walk-in-slot'), SLOT_ID);
    await user.click(screen.getByTestId('walk-in-submit'));

    await screen.findByTestId('walk-in-done');
    await user.click(screen.getByTestId('walk-in-receipt'));
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/b1/receipt.pdf',
        expect.objectContaining({ responseType: 'blob' }),
      ),
    );
    await waitFor(async () => expect(vi.mocked(saveBlob)).toHaveBeenCalledWith(expect.any(Blob), 'receipt-HB-20261209-A1B2C3D4.pdf'));
    await user.click(screen.getByTestId('walk-in-done-close'));
    await waitFor(async () => expect(screen.queryByTestId('walk-in-done')).toBeNull());
  });

  it('empty list shows the empty state', async () => {
    mockBackend([]);
    renderPage('Reception');

    expect(await screen.findByText('مفيش حجوزات بالفلاتر دي.')).toBeTruthy();
    expect(screen.queryByText('HB-20261209-A1B2C3D4')).toBeNull();
  });

  it('a server error shows the error state with retry', async () => {
    mockApiFetch.mockImplementation(async (path: string) => {
      if (path === '/hospital-bookings/hospitals') return page([hospital()]);
      throw new ApiError(500, 'Internal Server Error');
    });
    renderPage('Reception');

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });

  it('a TenantAdmin with several hospitals defaults to "all my hospitals" and merges one fetch per hospital, never unfiltered', async () => {
    const early = booking({
      id: 'b-early',
      bookingNumber: 'HB-20261209-EARLY',
      hospitalCenterId: SECOND_HOSPITAL_ID,
      hospitalName: 'Second Tenant Hospital',
      scheduledStartUtc: '2026-12-10T08:00:00Z',
      bookedAtUtc: '2026-12-09T08:00:00Z',
    });
    const late = booking({
      id: 'b-late',
      bookingNumber: 'HB-20261209-LATE',
      hospitalCenterId: HOSPITAL_ID,
      scheduledStartUtc: '2026-12-10T09:00:00Z',
      bookedAtUtc: '2026-12-09T09:00:00Z',
    });
    useAuthStore.getState().setSession(tenantAdminSession);
    mockApiFetch.mockImplementation(async (path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/hospital-bookings/bookings') {
        const hid = options?.query?.hospitalCenterId as string | undefined;
        expect(hid).toBeTruthy();
        return page(hid === SECOND_HOSPITAL_ID ? [early] : [late]);
      }
      if (path === '/hospital-bookings/hospitals') {
        return page([hospital(), secondTenantHospital(), otherTenantHospital()]);
      }
      if (path === '/tenant/staff') return page([staff()]);
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('TenantAdmin');

    await screen.findByText('HB-20261209-EARLY');
    const select = screen.getByTestId('bookings-filter-hospital') as HTMLSelectElement;
    // Default is "all my hospitals", not "all tenants".
    expect(select.value).toBe('all');
    const allOption = (await menuOption(select, 'all'));
    expect(allOption?.textContent).toBe('كل مستشفياتي');
    expect((await menuOption(select, `${HOSPITAL_ID}`))).toBeTruthy();
    expect((await menuOption(select, `${SECOND_HOSPITAL_ID}`))).toBeTruthy();
    expect((await menuOption(select, `${OTHER_HOSPITAL_ID}`))).toBeNull();
    // One fetch-all call per hospital, pageSize 100 — and no call
    // without a hospitalCenterId.
    const bookingCalls = mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/bookings');
    expect(bookingCalls.length).toBe(2);
    for (const [, opts] of bookingCalls) {
      const q = (opts as { query?: Record<string, unknown> } | undefined)?.query;
      expect(q?.hospitalCenterId).toBeTruthy();
      expect(q?.pageSize).toBe(100);
    }
    expect(
      new Set(
        bookingCalls.map(
          ([, opts]) =>
            (opts as { query?: Record<string, unknown> } | undefined)?.query?.hospitalCenterId,
        ),
      ),
    ).toEqual(new Set([HOSPITAL_ID, SECOND_HOSPITAL_ID]));
    // Merged in server order: the earlier booking first, even though
    // its hospital was fetched second.
    const rows = screen.getAllByRole('row').slice(1);
    expect(rows[0]?.textContent).toContain('HB-20261209-EARLY');
    expect(rows[1]?.textContent).toContain('HB-20261209-LATE');
  });

  it('a TenantAdmin with one hospital pins to it with no "all" option and a single server-paged query', async () => {
    useAuthStore.getState().setSession(tenantAdminSession);
    mockBackendWithHospitals([booking()], [hospital(), otherTenantHospital()]);
    renderPage('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    const select = screen.getByTestId('bookings-filter-hospital') as HTMLSelectElement;
    await waitFor(async () => expect(select.value).toBe(HOSPITAL_ID));
    expect((await menuOption(select, 'all'))).toBeNull();
    expect((await menuOption(select, `${OTHER_HOSPITAL_ID}`))).toBeNull();
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings',
        expect.objectContaining({
          query: expect.objectContaining({ hospitalCenterId: HOSPITAL_ID, pageSize: 20 }),
        }),
      ),
    );
    // Exactly one bookings call (no per-hospital merge for a single hospital).
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/bookings')).toHaveLength(1);
  });

  it('a TenantAdmin whose tenant has no hospitals sees the no-tenant note and makes no bookings call', async () => {
    useAuthStore.getState().setSession({
      ...tenantAdminSession,
      user: { ...tenantAdminSession.user, tenantId: OTHER_TENANT_ID },
    });
    mockBackendWithHospitals([booking()], [hospital()]);
    renderPage('TenantAdmin');

    expect(await screen.findByTestId('bookings-no-tenant')).toBeTruthy();
    expect(screen.queryByTestId('bookings-filter-hospital')).toBeNull();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      '/hospital-bookings/bookings',
      expect.anything(),
    );
  });

  it('a Receptionist with several hospitals defaults to "all my hospitals" and her doctor filter merges both hospitals\' slot doctors', async () => {
    const secondSlot: ScheduleSlotResponse = {
      ...slot(),
      id: 'ffffffff-ffff-ffff-ffff-ffffffffffff',
      hospitalCenterId: SECOND_HOSPITAL_ID,
      doctorUserId: '77777777-7777-7777-7777-777777777777',
      doctorName: 'Dr. Second Doctor',
      specialty: 'Neurology',
    };
    mockApiFetch.mockImplementation(async (path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/hospital-bookings/bookings') {
        const hid = options?.query?.hospitalCenterId as string | undefined;
        expect(hid).toBeTruthy();
        return page(
          hid === SECOND_HOSPITAL_ID
            ? [booking({ id: 'b2', bookingNumber: 'HB-20261209-SECOND', hospitalCenterId: SECOND_HOSPITAL_ID })]
            : [booking()],
        );
      }
      if (path === '/hospital-bookings/hospitals') {
        return page([hospital(), secondTenantHospital(), otherTenantHospital()]);
      }
      if (path === '/hospital-bookings/schedules/slots') {
        const hid = options?.query?.hospitalCenterId as string | undefined;
        return page(hid === SECOND_HOSPITAL_ID ? [secondSlot] : [slot()]);
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText('HB-20261209-SECOND')).toBeTruthy();
    const select = screen.getByTestId('bookings-filter-hospital') as HTMLSelectElement;
    expect(select.value).toBe('all');
    expect((await menuOption(select, 'all'))?.textContent).toBe('كل مستشفياتي');
    expect((await menuOption(select, `${OTHER_HOSPITAL_ID}`))).toBeNull();
    // One bookings fetch per hospital, never unfiltered.
    const bookingCalls = mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/bookings');
    expect(bookingCalls.length).toBe(2);
    // The doctor filter merges slot doctors from both hospitals, and
    // the slots calls are per hospital too — never unfiltered.
    const doctorSelect = screen.getByTestId('bookings-filter-doctor') as HTMLSelectElement;
    await waitFor(async () =>
      expect((await menuOption(doctorSelect, `${DOCTOR_ID}`))).toBeTruthy(),
    );
    await waitFor(async () =>
      expect((await menuOption(doctorSelect, '77777777-7777-7777-7777-777777777777'))).toBeTruthy(),
    );
    const slotCalls = mockApiFetch.mock.calls.filter(([p]) => p === '/hospital-bookings/schedules/slots');
    expect(slotCalls.length).toBe(2);
    for (const [, opts] of slotCalls) {
      expect((opts as { query?: Record<string, unknown> } | undefined)?.query?.hospitalCenterId).toBeTruthy();
    }
  });

  it('clearFilters resets a TenantAdmin with several hospitals to "all my hospitals", not a single hospital', async () => {
    const user = userEvent.setup();
    useAuthStore.getState().setSession(tenantAdminSession);
    mockApiFetch.mockImplementation(async (path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/hospital-bookings/bookings') {
        const hid = options?.query?.hospitalCenterId as string | undefined;
        return page(
          hid === SECOND_HOSPITAL_ID
            ? [booking({ id: 'b2', bookingNumber: 'HB-20261209-SECOND', hospitalCenterId: SECOND_HOSPITAL_ID })]
            : [booking()],
        );
      }
      if (path === '/hospital-bookings/hospitals') {
        return page([hospital(), secondTenantHospital()]);
      }
      if (path === '/tenant/staff') return page([staff()]);
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    const select = screen.getByTestId('bookings-filter-hospital') as HTMLSelectElement;
    expect(select.value).toBe('all');

    await pickOption(user, select, SECOND_HOSPITAL_ID);
    await waitFor(async () => expect(select.value).toBe(SECOND_HOSPITAL_ID));

    await user.click(screen.getByRole('button', { name: 'مسح الفلاتر' }));
    await waitFor(async () => expect(select.value).toBe('all'));
  });

  it("a Doctor's bookings list refetches every 30s so Reception's changes show up live", async () => {
    vi.useFakeTimers();
    useAuthStore.getState().setSession(doctorSession);
    mockBackend([booking()]);
    renderPage('Doctor');
    await waitForText('HB-20261209-A1B2C3D4');
    const initial = bookingsCalls().length;
    expect(initial).toBeGreaterThan(0);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(bookingsCalls()).toHaveLength(initial + 1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(bookingsCalls()).toHaveLength(initial + 2);
    // The refetch is the Doctor-forced single-hospital query — the
    // merged "all my hospitals" query never runs for him, and the
    // doctor filter stays forced to self.
    const lastQuery = (
      bookingsCalls()[bookingsCalls().length - 1]?.[1] as
        | { query?: Record<string, unknown> }
        | undefined
    )?.query;
    expect(lastQuery?.doctorUserId).toBe(DOCTOR_ID);
    expect(lastQuery?.hospitalCenterId).toBe(HOSPITAL_ID);
  });

  it('a TenantAdmin merged "all my hospitals" list does not poll', async () => {
    vi.useFakeTimers();
    useAuthStore.getState().setSession(tenantAdminSession);
    mockApiFetch.mockImplementation(async (path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/hospital-bookings/bookings') {
        const hid = options?.query?.hospitalCenterId as string | undefined;
        expect(hid).toBeTruthy();
        return page(hid === SECOND_HOSPITAL_ID ? [booking({ id: 'b2', bookingNumber: 'HB-20261209-SECOND', hospitalCenterId: SECOND_HOSPITAL_ID })] : [booking()]);
      }
      if (path === '/hospital-bookings/hospitals') {
        return page([hospital(), secondTenantHospital(), otherTenantHospital()]);
      }
      if (path === '/tenant/staff') return page([staff()]);
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderPage('TenantAdmin');
    await waitForText('HB-20261209-SECOND');
    // One fetch-all call per hospital — the merged query carries no
    // refetch interval.
    const initial = bookingsCalls().length;
    expect(initial).toBe(2);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(bookingsCalls()).toHaveLength(initial);
  });

  it('a Receptionist bookings list does not poll', async () => {
    vi.useFakeTimers();
    mockBackend([booking()]);
    renderPage('Reception');
    await waitForText('HB-20261209-A1B2C3D4');
    const initial = bookingsCalls().length;
    expect(initial).toBeGreaterThan(0);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(60_000);
    });
    expect(bookingsCalls()).toHaveLength(initial);
  });
});
