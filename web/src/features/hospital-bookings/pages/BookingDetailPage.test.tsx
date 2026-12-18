import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import { menuOption, pickOption } from '@/test/muiSelect';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { I18nextProvider } from 'react-i18next';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { evaluateAccess } from '@/features/access-control/policy';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import type { PagedResult as ConsultationPagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingDetailResponse,
  BookingResponse,
  HospitalCenterResponse,
  ScheduleSlotResponse,
} from '../api/types';
import { BookingDetailPage } from './BookingDetailPage';
import { deskOpsLocale } from '@/shared/i18n/locales/modules/deskOps';
import { refundCodesLocale } from '@/shared/i18n/locales/modules/refundCodes';
import { saveBlob } from '@/features/reports/api/reportsApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));
vi.mock('@/features/reports/api/reportsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/features/reports/api/reportsApi')>()),
  saveBlob: vi.fn(),
}));

// Registered by the app's locale index; registered here too so the test
// does not depend on that wiring.
i18n.addResourceBundle('ar', 'translation', { deskOps: deskOpsLocale.ar }, true, false);
i18n.addResourceBundle('en', 'translation', { deskOps: deskOpsLocale.en }, true, false);

const mockApiFetch = vi.mocked(apiFetch);

const HOSPITAL_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
const DEPT_ID = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';
const DOCTOR_ID = '88888888-8888-8888-8888-888888888888';
const OTHER_DOCTOR_ID = '99999999-9999-9999-9999-999999999999';
const PATIENT_ID = '44444444-4444-4444-4444-444444444444';
const SLOT_ID = 'dddddddd-dddd-dddd-dddd-dddddddddddd';
const NEW_SLOT_ID = 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee';
const BOOKING_ID = 'b1';

const doctorSession: Session = {
  user: { id: DOCTOR_ID, role: 'Doctor', tenantId: '11111111-1111-1111-1111-111111111111', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: null,
};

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
    id: BOOKING_ID,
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

function detail(overrides: Partial<BookingResponse> = {}): BookingDetailResponse {
  return {
    booking: booking(overrides),
    history: [
      {
        id: 'h1',
        actionType: 'Created',
        performedByUserId: '77777777-7777-7777-7777-777777777777',
        performedByRole: 'Reception',
        previousSlotId: null,
        newSlotId: SLOT_ID,
        previousStartUtc: null,
        newStartUtc: '2026-12-10T09:00:00Z',
        swappedWithBookingId: null,
        notes: null,
        occurredAtUtc: '2026-12-09T09:00:00Z',
      },
    ],
  };
}

function hospital(allowReception: boolean): HospitalCenterResponse {
  return {
    id: HOSPITAL_ID,
    tenantId: '11111111-1111-1111-1111-111111111111',
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: allowReception,
    isActive: true,
    departments: [
      { id: DEPT_ID, hospitalCenterId: HOSPITAL_ID, name: 'Cardiology Clinic', specialty: 'Cardiology', roomNumber: 'C-101', isActive: true },
    ],
  };
}

function slot(overrides: Partial<ScheduleSlotResponse> = {}): ScheduleSlotResponse {
  return {
    id: NEW_SLOT_ID,
    hospitalCenterId: HOSPITAL_ID,
    departmentId: DEPT_ID,
    doctorUserId: DOCTOR_ID,
    doctorName: 'Dr. Tarek Mansour, MD',
    specialty: 'Cardiology',
    startAtUtc: '2026-12-11T09:00:00Z',
    endAtUtc: '2026-12-11T09:30:00Z',
    consultationFee: 150,
    status: 'Available',
    heldUntilUtc: null,
    ...overrides,
  };
}

function page<T>(items: T[]): ConsultationPagedResult<T> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1 };
}

function mockBackend(d: BookingDetailResponse, allowReception = false, slots: ScheduleSlotResponse[] = [slot()]) {
  mockApiFetch.mockImplementation(async (path: string, options?: { method?: string }) => {
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}` && options?.method !== 'POST') return d;
    if (path === '/hospital-bookings/hospitals') return page([hospital(allowReception)]);
    if (path === '/hospital-bookings/schedules/slots') return page(slots);
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/check-in`) {
      return booking({ status: 'CheckedIn', arrivedAtUtc: '2026-12-10T09:05:00Z' });
    }
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/no-show`) return booking({ status: 'NoShow' });
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/cancel`) {
      return booking({ status: 'Cancelled', cancellationReason: 'Patient asked to cancel', cancelledAtUtc: '2026-12-09T10:00:00Z', paymentStatus: 'RefundedAtDesk' });
    }
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/reschedule`) {
      return booking({ scheduleSlotId: NEW_SLOT_ID, scheduledStartUtc: '2026-12-11T09:00:00Z', scheduledEndUtc: '2026-12-11T09:30:00Z' });
    }
    if (path === '/hospital-bookings/bookings/swap') return [booking(), booking({ id: 'b2' })];
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund`) {
      return booking({ status: 'Cancelled', paymentStatus: 'RefundedAtDesk' });
    }
    if (path === `/hospital-bookings/bookings/${BOOKING_ID}/receipt.pdf`) return new Blob(['%PDF'], { type: 'application/pdf' });
    throw new Error(`unexpected apiFetch path in test: ${path}`);
  });
}

// renderWithProviders already wraps a MemoryRouter, and a second
// <Router> inside it throws — so the detail page gets its own render
// with one router carrying the :id route (same shape as
// ConsultationDetailPage.test.tsx).
function renderDetail(role: string | null) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ToastProvider>
          <AccessContext.Provider value={accessValue(receptionEnt, role)}>
            <MemoryRouter initialEntries={[`/app/hospital-bookings/bookings/${BOOKING_ID}`]}>
              <Routes>
                <Route path="/app/hospital-bookings/bookings/:id" element={<BookingDetailPage />} />
              </Routes>
            </MemoryRouter>
          </AccessContext.Provider>
        </ToastProvider>
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
});

afterEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
});

describe('BookingDetailPage', () => {
  it('renders booking fields and the history timeline in server order', async () => {
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText('أحمد محمد')).toBeTruthy();
    expect(screen.getByText('Dr. Tarek Mansour, MD')).toBeTruthy();
    expect(screen.getByText('GreenLife Specialist Hospital')).toBeTruthy();
    expect(screen.getByTestId('booking-history-Created')).toBeTruthy();
    expect(screen.getByTestId('booking-status-Confirmed')).toBeTruthy();
  });

  it('Reception on a Confirmed booking sees check-in, no-show, reschedule, swap and cancel', async () => {
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByTestId('booking-check-in')).toBeTruthy();
    expect(screen.getByTestId('booking-no-show')).toBeTruthy();
    expect(screen.getByTestId('booking-reschedule')).toBeTruthy();
    expect(screen.getByTestId('booking-swap')).toBeTruthy();
    expect(screen.getByTestId('booking-cancel')).toBeTruthy();
    // Visit link (Confirmed, front-desk role is not a visit role for Reception).
    expect(screen.queryByTestId('booking-visit-link')).toBeNull();
  });

  it('a Doctor never sees the cancel action (A3), but sees the visit link on his own booking', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend(detail());
    renderDetail('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-cancel')).toBeNull();
    expect(screen.queryByTestId('booking-check-in')).toBeNull();
    expect(screen.getByTestId('booking-visit-link')).toBeTruthy();
    expect(screen.getByTestId('booking-visit-link').getAttribute('href')).toBe(
      `/app/hospital-bookings/bookings/${BOOKING_ID}/visit`,
    );
  });

  it('a Doctor does NOT see the visit link on another doctor\'s booking (own-only rule)', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend(detail({ doctorUserId: OTHER_DOCTOR_ID }));
    renderDetail('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-visit-link')).toBeNull();
    expect(screen.queryByTestId('booking-check-in')).toBeNull();
    expect(screen.queryByTestId('booking-cancel')).toBeNull();
  });

  it('a TenantAdmin never sees the visit link (the visit route is Doctor-only)', async () => {
    mockBackend(detail({ doctorUserId: OTHER_DOCTOR_ID }));
    renderDetail('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-visit-link')).toBeNull();
  });

  it('the patient-record link is only for Doctor and Nurse (the route is Doctor + Nurse)', async () => {
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-patient-record-link')).toBeNull();
  });

  it('no-show asks for confirmation before it posts', async () => {
    const user = userEvent.setup();
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-no-show'));
    expect(mockApiFetch).not.toHaveBeenCalledWith(`/hospital-bookings/bookings/${BOOKING_ID}/no-show`, expect.anything());
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'عدم حضور' }));
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(`/hospital-bookings/bookings/${BOOKING_ID}/no-show`, expect.anything()),
    );
  });

  it('links the patient row to the patient record for a Doctor', async () => {
    mockBackend(detail());
    renderDetail('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    const link = screen.getByTestId('booking-patient-record-link');
    expect(link).toBeTruthy();
    expect(link.getAttribute('href')).toBe(
      `/app/hospital-bookings/patient-visits?patientId=${PATIENT_ID}`,
    );
  });

  it('check-in posts to the check-in endpoint', async () => {
    const user = userEvent.setup();
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-check-in'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/check-in`,
        expect.objectContaining({ method: 'POST' }),
      ),
    );
  });

  it('cancel requires a reason, then posts cancellationReason', async () => {
    const user = userEvent.setup();
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-cancel'));
    expect(screen.getByTestId('cancel-booking-dialog')).toBeTruthy();

    // Empty reason is blocked client-side.
    await user.click(screen.getByTestId('cancel-booking-submit'));
    expect(screen.getByText('سبب الإلغاء مطلوب.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      `/hospital-bookings/bookings/${BOOKING_ID}/cancel`,
      expect.anything(),
    );

    await user.type(screen.getByTestId('cancel-booking-reason'), 'Patient asked to cancel');
    await user.click(screen.getByTestId('cancel-booking-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/cancel`,
        expect.objectContaining({
          method: 'POST',
          body: { cancellationReason: 'Patient asked to cancel' },
        }),
      ),
    );
  });

  it('reschedule offers only same-doctor slots and posts slot + reason', async () => {
    const user = userEvent.setup();
    mockBackend(detail(), true);
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-reschedule'));
    expect(screen.getByTestId('reschedule-booking-dialog')).toBeTruthy();

    // Same-doctor + same-department targets only (A1).
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/schedules/slots',
        expect.objectContaining({
          query: expect.objectContaining({
            hospitalCenterId: HOSPITAL_ID,
            doctorUserId: DOCTOR_ID,
            departmentId: DEPT_ID,
          }),
        }),
      ),
    );
    await waitFor(async () =>
      expect(
        (await menuOption(screen.getByTestId('reschedule-slot'), `${NEW_SLOT_ID}`)),
      ).toBeTruthy(),
    );
    await pickOption(user, screen.getByTestId('reschedule-slot'), NEW_SLOT_ID);
    await user.type(screen.getByTestId('reschedule-reason'), 'Doctor running late');
    await user.click(screen.getByTestId('reschedule-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/reschedule`,
        expect.objectContaining({
          method: 'POST',
          body: { newScheduleSlotId: NEW_SLOT_ID, reason: 'Doctor running late' },
        }),
      ),
    );
  });

  it('reschedule is blocked for Reception when the hospital flag is off', async () => {
    const user = userEvent.setup();
    mockBackend(detail(), false);
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-reschedule'));

    expect(await screen.findByTestId('reschedule-permission-denied')).toBeTruthy();
    expect((screen.getByTestId('reschedule-submit') as HTMLButtonElement).disabled).toBe(true);
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      `/hospital-bookings/bookings/${BOOKING_ID}/reschedule`,
      expect.anything(),
    );
  });

  it('swap posts both booking ids + reason', async () => {
    const user = userEvent.setup();
    mockBackend(detail(), true);
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-swap'));
    expect(screen.getByTestId('swap-booking-dialog')).toBeTruthy();

    await user.type(screen.getByTestId('swap-other-booking'), 'b2');
    await user.type(screen.getByTestId('swap-reason'), 'Patients agreed to swap times');
    await user.click(screen.getByTestId('swap-submit'));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/hospital-bookings/bookings/swap',
        expect.objectContaining({
          method: 'POST',
          body: { firstBookingId: BOOKING_ID, secondBookingId: 'b2', reason: 'Patients agreed to swap times' },
        }),
      ),
    );
  });

  // The tenant payments page lists gateway payments only, so its link
  // belongs to an ONLINE RefundPending; a desk-paid one is refunded here.
  it('an online RefundPending shows the refund note and the tenant-payments link for TenantAdmin', async () => {
    mockBackend(detail({ bookingType: 'Online', paymentMethod: 'OnlineGateway', status: 'Cancelled', paymentStatus: 'RefundPending' }));
    renderDetail('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByTestId('booking-refund-pending')).toBeTruthy();
    const link = screen.getByRole('link', { name: 'عرض المدفوعات' });
    expect(link.getAttribute('href')).toBe('/app/tenant/payments');
    // Never a desk refund for a gateway payment (backend 409).
    expect(screen.queryByTestId('booking-desk-refund')).toBeNull();
  });

  it('a cancelled desk-paid RefundPending offers the desk refund to TenantAdmin, confirmed, then posts it', async () => {
    const user = userEvent.setup();
    mockBackend(detail({ status: 'Cancelled', paymentStatus: 'RefundPending' }));
    renderDetail('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByTestId('booking-desk-refund-pending')).toBeTruthy();
    expect(screen.queryByRole('link', { name: 'عرض المدفوعات' })).toBeNull();
    await user.click(screen.getByTestId('booking-desk-refund'));
    expect(screen.getByText(deskOpsLocale.ar.refund.title)).toBeTruthy();
    await user.click(screen.getByRole('button', { name: deskOpsLocale.ar.refund.confirm }));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund`,
        expect.objectContaining({ method: 'POST' }),
      ),
    );
    expect(await screen.findByText(deskOpsLocale.ar.refund.done)).toBeTruthy();
  });

  it('Reception gets the desk refund with the approval hint, and a 403 REFUND_APPROVAL_NOT_PERMITTED is explained', async () => {
    const user = userEvent.setup();
    const d = detail({ status: 'Cancelled', paymentStatus: 'RefundPending' });
    mockApiFetch.mockImplementation(async (path: string, options?: { method?: string }) => {
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}` && options?.method !== 'POST') return d;
      if (path === '/hospital-bookings/hospitals') return page([hospital(false)]);
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund`) {
        throw new ApiError(403, 'Refunds for this tenant can only be approved by the tenant admin.', { code: 'REFUND_APPROVAL_NOT_PERMITTED' });
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.getByText(deskOpsLocale.ar.refund.receptionHint)).toBeTruthy();
    await user.click(screen.getByTestId('booking-desk-refund'));
    await user.click(screen.getByRole('button', { name: deskOpsLocale.ar.refund.confirm }));

    expect(await screen.findByText(deskOpsLocale.ar.refund.errors.notPermitted)).toBeTruthy();
    expect(screen.queryByText(deskOpsLocale.ar.refund.done)).toBeNull();
  });

  it('Reception types the approval code, it is posted as { approvalCode }, and INVALID_APPROVAL_CODE is explained', async () => {
    const user = userEvent.setup();
    const d = detail({ status: 'Cancelled', paymentStatus: 'RefundPending' });
    mockApiFetch.mockImplementation(async (path: string, options?: { method?: string }) => {
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}` && options?.method !== 'POST') return d;
      if (path === '/hospital-bookings/hospitals') return page([hospital(false)]);
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund`) {
        throw new ApiError(403, 'bad', { code: 'INVALID_APPROVAL_CODE' });
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-desk-refund'));
    await user.type(screen.getByTestId('approval-code-input'), '12a3456789');
    expect((screen.getByTestId('approval-code-input') as HTMLInputElement).value).toBe('123456');
    await user.click(screen.getByRole('button', { name: deskOpsLocale.ar.refund.confirm }));

    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund`,
        expect.objectContaining({ method: 'POST', body: { approvalCode: '123456' } }),
      ),
    );
    expect(await screen.findByText(refundCodesLocale.ar.errors.INVALID_APPROVAL_CODE)).toBeTruthy();
  });

  it('TenantAdmin never sees the code field, and issues a code shown large with a countdown and a single-use note', async () => {
    const user = userEvent.setup();
    const expires = new Date(Date.now() + 5 * 60_000).toISOString();
    const d = detail({ status: 'Cancelled', paymentStatus: 'RefundPending' });
    mockApiFetch.mockImplementation(async (path: string, options?: { method?: string }) => {
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}` && options?.method !== 'POST') return d;
      if (path === '/hospital-bookings/hospitals') return page([hospital(false)]);
      if (path === `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund/approval-codes`) {
        return { codeId: 'c1', bookingId: BOOKING_ID, code: '482913', expiresAtUtc: expires };
      }
      throw new Error(`unexpected apiFetch path in test: ${path}`);
    });
    renderDetail('TenantAdmin');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-desk-refund'));
    expect(screen.queryByTestId('approval-code-input')).toBeNull();
    await user.keyboard('{Escape}');
    await waitFor(async () => expect(screen.queryByTestId('approval-code-input')).toBeNull());
    await user.click(screen.getByTestId('booking-issue-refund-code'));
    await user.click(screen.getByRole('button', { name: refundCodesLocale.ar.issue.confirm }));

    expect((await screen.findByTestId('approval-code-value')).textContent).toBe('482913');
    expect(screen.getByText(refundCodesLocale.ar.issue.singleUse)).toBeTruthy();
    expect(screen.getByTestId('approval-code-countdown').textContent).toMatch(/[45]:\d\d/);
    expect(mockApiFetch).toHaveBeenCalledWith(
      `/hospital-bookings/bookings/${BOOKING_ID}/desk-refund/approval-codes`,
      expect.objectContaining({ method: 'POST', idempotencyKey: false }),
    );
  });

  it('a Reception user is not offered the issue-code action', async () => {
    mockBackend(detail({ status: 'Cancelled', paymentStatus: 'RefundPending' }));
    renderDetail('Reception');
    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-issue-refund-code')).toBeNull();
  });

  it('a Doctor never gets the desk refund or the receipt', async () => {
    useAuthStore.getState().setSession(doctorSession);
    mockBackend(detail({ status: 'Cancelled', paymentStatus: 'RefundPending' }));
    renderDetail('Doctor');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-desk-refund')).toBeNull();
    expect(screen.queryByTestId('booking-receipt')).toBeNull();
  });

  it('Print receipt downloads the receipt PDF of a paid booking', async () => {
    const user = userEvent.setup();
    mockBackend(detail());
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    await user.click(screen.getByTestId('booking-receipt'));
    await waitFor(async () =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        `/hospital-bookings/bookings/${BOOKING_ID}/receipt.pdf`,
        expect.objectContaining({ responseType: 'blob' }),
      ),
    );
    await waitFor(async () => expect(vi.mocked(saveBlob)).toHaveBeenCalledWith(expect.any(Blob), 'receipt-HB-20261209-A1B2C3D4.pdf'));
  });

  it('no receipt is offered while the payment is Pending (backend RECEIPT_NOT_AVAILABLE)', async () => {
    mockBackend(detail({ status: 'PendingPayment', paymentStatus: 'Pending', paidAtUtc: null }));
    renderDetail('Reception');

    await screen.findByText('HB-20261209-A1B2C3D4');
    expect(screen.queryByTestId('booking-receipt')).toBeNull();
  });

  it('a server error shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    renderDetail('Reception');

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});
