import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { I18nextProvider } from 'react-i18next';
import i18n from '@/shared/i18n';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { evaluateAccess } from '@/features/access-control/policy';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import {
  resolveListQuery,
  type ConsultationDetailResponse,
  type PatientClinicalSummaryDetailResponse,
  type PrescriptionItemDto,
} from '../api/consultationApi';
import type { HerbResponse } from '../api/herbApi';
import type { AttachmentResponse } from '../api/chatApi';
import { consultExtraLocale } from '@/shared/i18n/locales/modules/consultExtra';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { consultationKeys } from '../api/consultantApi';
import { ConsultationDetailPage } from './ConsultationDetailPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

// Only the file-save side effect is replaced; the rest of the module is real.
vi.mock('@/features/reports/api/reportsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/features/reports/api/reportsApi')>()),
  saveBlob: vi.fn(),
}));

// The consultExtra strings are registered by the app's locale index; add
// them here too (without overwriting) so the Files tab renders real Arabic
// text whether or not the module is registered yet.
i18n.addResourceBundle('ar', 'translation', { consultExtra: consultExtraLocale.ar }, true, false);
i18n.addResourceBundle('en', 'translation', { consultExtra: consultExtraLocale.en }, true, false);

// The real SignalR service is never started in jsdom — the ChatPanel
// tests (ChatPanel.test.tsx) drive the fake service; here it just needs
// to subscribe without connecting.
vi.mock('../api/chatSignalR', () => ({
  chatSignalR: {
    subscribe: vi.fn(() => () => undefined),
    sendMessage: vi.fn(async () => undefined),
  },
}));

const mockApiFetch = vi.mocked(apiFetch);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';
const CONSULTATION_ID = 'c1';

const pharmacistEnt: Entitlements = {
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [P.consultationCaseView, P.consultationCaseManage, P.consultationMessageSend],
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

function detail(overrides: Partial<ConsultationDetailResponse> = {}): ConsultationDetailResponse {
  return {
    consultation: {
      id: CONSULTATION_ID,
      patientId: PATIENT_ID,
      consultantProfileId: '55555555-5555-5555-5555-555555555555',
      tenantId: '11111111-1111-1111-1111-111111111111',
      agreedFeeAmount: 150,
      chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
      clinicalSummaryConsentGranted: false,
      status: 'Pending',
      rejectionReason: null,
      requestedAtUtc: '2026-11-30T10:00:00Z',
      expiresAtUtc: '2026-12-07T10:00:00Z',
      acceptedAtUtc: null,
      completedAtUtc: null,
    },
    chatRoomId: null,
    isChatReadOnly: false,
    chatRoom: null,
    prescription: null,
    videoSession: null,
    ...overrides,
  };
}

function summary(): PatientClinicalSummaryDetailResponse {
  return {
    patient: {
      id: PATIENT_ID,
      userId: '33333333-3333-3333-3333-333333333333',
      fullName: 'مريض تجريبي',
      email: 'patient@erp.local',
      nationalId: '29001011234567',
      dateOfBirth: '1990-01-01',
      gender: null,
      bloodType: null,
      weightKg: 80,
      heightCm: 175,
      emergencyContactName: null,
      emergencyContactPhone: null,
    },
    clinicalSummary: {
      id: 's1',
      patientId: PATIENT_ID,
      allergiesJson: '["Penicillin"]',
      chronicConditionsJson: '["Diabetes"]',
      activeMedicationsJson: '[]',
      activeHerbalPrescriptionsJson: null,
      majorSurgeriesJson: '["Appendectomy"]',
      lastUpdatedAtUtc: '2026-11-01T00:00:00Z',
    },
  };
}

function renderDetail(value: AccessContextValue) {
  return renderWithProviders(
    <AccessContext.Provider value={value}>
      <Routes>
        <Route path="/app/consultations/:id" element={<ConsultationDetailPage />} />
      </Routes>
    </AccessContext.Provider>,
    { route: `/app/consultations/${CONSULTATION_ID}` },
  );
}

function renderDetailWithClient(value: AccessContextValue, queryClient: QueryClient) {
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ToastProvider>
          <MemoryRouter initialEntries={[`/app/consultations/${CONSULTATION_ID}`]}>
            <AccessContext.Provider value={value}>
              <Routes>
                <Route path="/app/consultations/:id" element={<ConsultationDetailPage />} />
              </Routes>
            </AccessContext.Provider>
          </MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

beforeEach(() => {
  vi.clearAllMocks();
  useAuthStore.getState().clearSession();
});

describe('ConsultationDetailPage — accept / reject', () => {
  it('a pharmacist on Pending sees Accept and Reject, and the fee is prefilled with the agreed fee', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByRole('button', { name: 'قبول' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'رفض' })).toBeTruthy();
    expect(screen.getByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.getByText('150 ج.م.')).toBeTruthy();
  });

  it('accept with fee 0 sends { fee: 0 } and shows the free-consultation label', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/accept')
        ? Promise.resolve({ ...detail().consultation, status: 'AcceptedAwaitingPayment' })
        : Promise.resolve(detail()),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await user.click(await screen.findByRole('button', { name: 'قبول' }));
    const dialog = await screen.findByRole('dialog');
    // MUI appends a required asterisk to the label, so match by regex.
    const feeInput = within(dialog).getByLabelText(/الأجر \(جنيه\)/) as HTMLInputElement;
    expect(feeInput.value).toBe('150');

    // Fee 0 = a free consultation: the label appears and the accept goes through.
    fireEvent.change(feeInput, { target: { value: '0' } });
    expect(await within(dialog).findByText('استشارة مجانية')).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'قبول' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/accept', {
        method: 'POST',
        body: { fee: 0 },
      }),
    );
    expect(await screen.findByText('تم قبول الاستشارة')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('accept blocks a negative fee', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await user.click(await screen.findByRole('button', { name: 'قبول' }));
    const dialog = await screen.findByRole('dialog');
    const feeInput = within(dialog).getByLabelText(/الأجر \(جنيه\)/) as HTMLInputElement;

    fireEvent.change(feeInput, { target: { value: '-5' } });
    await user.click(within(dialog).getByRole('button', { name: 'قبول' }));
    expect(await within(dialog).findByText('الأجر لازم يكون رقم 0 أو أكثر.')).toBeTruthy();
    expect(mockApiFetch.mock.calls.filter(([p]) => p.includes('/accept'))).toHaveLength(0);
  });

  it('reject requires a reason, then sends { rejectionReason }', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/reject')
        ? Promise.resolve({ ...detail().consultation, status: 'Rejected' })
        : Promise.resolve(detail()),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await user.click(await screen.findByRole('button', { name: 'رفض' }));
    const dialog = await screen.findByRole('dialog');

    await user.click(within(dialog).getByRole('button', { name: 'رفض' }));
    expect(await within(dialog).findByText('سبب الرفض مطلوب.')).toBeTruthy();
    expect(mockApiFetch.mock.calls.filter(([p]) => p.includes('/reject'))).toHaveLength(0);

    await user.type(within(dialog).getByLabelText(/سبب الرفض/), 'خارج تخصصي.');
    await user.click(within(dialog).getByRole('button', { name: 'رفض' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/reject', {
        method: 'POST',
        body: { rejectionReason: 'خارج تخصصي.' },
      }),
    );
    expect(await screen.findByText('تم رفض الاستشارة')).toBeTruthy();
  });

  it('a 409 on accept toasts the expiry AND invalidates the list query (fix #10)', async () => {
    const user = userEvent.setup();
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
    });
    // Seed the list cache exactly as the list page's hook keys it.
    const listKey = [...consultationKeys.list, resolveListQuery({})];
    queryClient.setQueryData(listKey, {
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 0,
    });

    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/accept')
        ? Promise.reject(new ApiError(409, 'Consultation has expired.'))
        : Promise.resolve(detail()),
    );
    renderDetailWithClient(accessValue(pharmacistEnt, 'Pharmacist'), queryClient);

    await user.click(await screen.findByRole('button', { name: 'قبول' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'قبول' }));

    // The expiry is toasted, the dialog stays open (no success), and the
    // list cache is marked stale even though the request failed — the
    // server flipped the consultation to Expired before returning 409.
    expect(await screen.findByText('Consultation has expired.')).toBeTruthy();
    await waitFor(() =>
      expect(queryClient.getQueryState(listKey)?.isInvalidated).toBe(true),
    );
    expect(screen.getByRole('dialog')).toBeTruthy();
  });
});

describe('ConsultationDetailPage — no pay UI (staff-only console)', () => {
  it('on AcceptedAwaitingPayment the pharmacist sees NO pay UI — payment is a patient action in Flutter', async () => {
    mockApiFetch.mockResolvedValue(
      detail({ consultation: { ...detail().consultation, status: 'AcceptedAwaitingPayment' } }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'ادفع' })).toBeNull();
    expect(screen.queryByText('الدفع')).toBeNull();
    // The chat (and its "opens after payment" note) lives on the
    // Messages page now — there is no conversation tab here to check.
    // And no checkout call was ever made.
    expect(mockApiFetch.mock.calls.map(([p]) => p)).not.toContain(
      expect.stringContaining('/payments/checkout'),
    );
  });

  it('on AcceptedAwaitingPayment with fee 0 the pharmacist sees the free label (the "still closed" note lives on the Messages page now)', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: {
          ...detail().consultation,
          status: 'AcceptedAwaitingPayment',
          agreedFeeAmount: 0,
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    // Free label on the fee field (the "0 ج.م." value still shows).
    // The honest "still closed" note lives on the Messages page now
    // (with the chat) — the detail page has no conversation tab.
    expect(screen.getByText('استشارة مجانية')).toBeTruthy();
  });
});

describe('ConsultationDetailPage — clinical summary', () => {
  it('with consent, the pharmacist sees the summary (allergies / conditions / surgeries)', async () => {
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('/clinical-summary')) return Promise.resolve(summary());
      return Promise.resolve(
        detail({ consultation: { ...detail().consultation, clinicalSummaryConsentGranted: true } }),
      );
    });
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('Penicillin')).toBeTruthy();
    expect(screen.getByText('Diabetes')).toBeTruthy();
    expect(screen.getByText('Appendectomy')).toBeTruthy();
    // The name shares its Typography with the id, so match by regex.
    // It now shows twice: the patient-data card AND the summary header.
    expect(screen.getAllByText(/مريض تجريبي/)).toHaveLength(2);
    // Empty array renders as "none".
    expect(screen.getByText('لا يوجد')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(`/core/patients/${PATIENT_ID}/clinical-summary`);
  });

  it('without consent the endpoint is NOT called and a note is shown', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('المريض موافقش على مشاركة ملخصه السريري.')).toBeTruthy();
    expect(mockApiFetch.mock.calls.map(([p]) => p).filter((p) => p.includes('/clinical-summary'))).toHaveLength(0);
  });

  it('a 403 from the summary endpoint renders as "unavailable", not a crash', async () => {
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('/clinical-summary')) return Promise.reject(new ApiError(403, 'Forbidden'));
      return Promise.resolve(
        detail({ consultation: { ...detail().consultation, clinicalSummaryConsentGranted: true } }),
      );
    });
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    // Both the patient-data card and the summary card show the note.
    expect(await screen.findAllByText('الملخص السريري غير متاح.')).toHaveLength(2);
  });
});

describe('ConsultationDetailPage — tabs (overview / recommendation / files)', () => {
  it('a pharmacist gets overview, recommendation and files, overview by default — no conversation tab, no video button anywhere on the detail page', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'ActiveChat' },
        chatRoomId: 'room-1',
        isChatReadOnly: false,
        chatRoom: { id: 'room-1', isReadOnly: false, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: null },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    // The top bar holds the title only — no video button up there.
    const bar = await screen.findByTestId('detail-top-bar');
    expect(within(bar).queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(within(bar).queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
    expect(within(bar).getByText('استشارة c1')).toBeTruthy();

    // Three tabs, overview by default: the consultation info (complaint)
    // is in the overview, the files tab lists the chat attachments, and
    // there is no conversation tab at all — the chat (and its video
    // start) lives on the Messages page only.
    expect(screen.getByRole('tab', { name: 'نظرة عامة' })).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'التوصية' })).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'الملفات' })).toBeTruthy();
    expect(screen.queryByRole('tab', { name: 'المحادثة' })).toBeNull();
    expect(screen.getAllByRole('tab')).toHaveLength(3);
    expect(screen.getByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.queryByTestId('detail-chat-card')).toBeNull();
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();

    // The recommendation tab still works.
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));
    expect(await screen.findByText('لم تصدر وصفة بعد')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
  });

  it('the recommendation tab shows the empty state when no prescription exists', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));
    expect(await screen.findByText('لم تصدر وصفة بعد')).toBeTruthy();
  });

  it('the overview timeline is built only from real timestamps', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: {
          ...detail().consultation,
          status: 'Completed',
          acceptedAtUtc: '2026-11-30T10:30:00Z',
          completedAtUtc: '2026-11-30T12:30:00Z',
        },
        chatRoomId: 'room-1',
        isChatReadOnly: true,
        chatRoom: { id: 'room-1', isReadOnly: true, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: '2026-11-30T12:30:00Z' },
        videoSession: {
          videoSessionId: 'vs1',
          id: 'vs1',
          provider: 'Jitsi',
          serverUrl: null,
          roomName: null,
          joinUrl: null,
          providerType: 'Jitsi',
          externalRoomName: null,
          sessionStatus: 'Completed',
          startedAtUtc: '2026-11-30T11:15:00Z',
          endedAtUtc: '2026-11-30T11:25:00Z',
          durationSeconds: 600,
        },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-1',
          clinicalDiagnosisSummary: 'صداع مزمن',
          interactionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
          items: [],
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('الخط الزمني للنشاط')).toBeTruthy();
    expect(screen.getByText('تم استلام الحالة')).toBeTruthy();
    expect(screen.getByText('تم قبول الحالة')).toBeTruthy();
    expect(screen.getByText('بدأت المحادثة')).toBeTruthy();
    expect(screen.getByText('بدأت مكالمة الفيديو')).toBeTruthy();
    expect(screen.getByText('انتهت مكالمة الفيديو')).toBeTruthy();
    expect(screen.getByText('تم إصدار الوصفة')).toBeTruthy();
    expect(screen.getByText('اكتملت الاستشارة')).toBeTruthy();
    // The video duration rides on the video-ended event.
    expect(screen.getByText('600 ثانية')).toBeTruthy();
    // The assigned pharmacist (short profile id) is in the case-info card.
    expect(screen.getByText('55555555')).toBeTruthy();
  });

  it('?tab=conversation (the removed tab) falls back to the overview', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'ActiveChat' },
        chatRoomId: 'room-1',
        isChatReadOnly: false,
        chatRoom: { id: 'room-1', isReadOnly: false, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: null },
      }),
    );
    renderWithProviders(
      <AccessContext.Provider value={accessValue(pharmacistEnt, 'Pharmacist')}>
        <Routes>
          <Route path="/app/consultations/:id" element={<ConsultationDetailPage />} />
        </Routes>
      </AccessContext.Provider>,
      { route: `/app/consultations/${CONSULTATION_ID}?tab=conversation` },
    );

    // Unknown tab values (including the legacy 'conversation') render
    // the overview — the complaint is visible, no chat card exists.
    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.queryByTestId('detail-chat-card')).toBeNull();
    expect(screen.queryByRole('tab', { name: 'المحادثة' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
  });

  it('no video button appears anywhere on the detail page — video starts from the Messages header now', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const bar = await screen.findByTestId('detail-top-bar');
    expect(within(bar).queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(within(bar).queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();

    // Overview (Pending, no room yet) has no video button either — the
    // inline panel used to live on the removed conversation tab.
    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
  });
});

describe('ConsultationDetailPage — video / prescription', () => {
  it('shows the video session summary when present', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        videoSession: {
          videoSessionId: 'vs1',
          id: 'vs1',
          provider: 'Jitsi',
          serverUrl: null,
          roomName: null,
          joinUrl: null,
          providerType: 'Jitsi',
          externalRoomName: null,
          sessionStatus: 'Completed',
          startedAtUtc: '2026-11-30T11:00:00Z',
          endedAtUtc: '2026-11-30T11:10:00Z',
          durationSeconds: 600,
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('Jitsi')).toBeTruthy();
    expect(screen.getByText('600 ثانية')).toBeTruthy();
  });

  it('renders the prescription items[] directly — Herb and Medication rows with the free-text duration', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-1',
          clinicalDiagnosisSummary: 'صداع مزمن',
          interactionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
          items: [
            {
              id: 'i1',
              itemType: 'Herb',
              herbId: 'h1',
              name: 'Ginger',
              dosage: '1 tsp',
              frequency: 'twice daily',
              duration: '7 days',
              instructions: 'Boil in water',
            },
            {
              id: 'i2',
              itemType: 'Medication',
              herbId: null,
              name: 'Paracetamol 500mg',
              dosage: '1 tablet',
              frequency: null,
              duration: '5 days',
              instructions: 'After meals',
            },
          ],
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText(/Ginger · 1 tsp · twice daily · 7 days/)).toBeTruthy();
    expect(screen.getByText(/Paracetamol 500mg · 1 tablet · 5 days/)).toBeTruthy();
    expect(screen.getByText('RX-1')).toBeTruthy();
    // No JSON string is ever parsed or shown here.
    expect(screen.queryByText(/"itemType"/)).toBeNull();
  });

  it('renders the stored RX-20261130-70263328 herb from items[]', async () => {
    // Live value from RX-20261130-70263328 (2026-11-30), in the new
    // unified shape: a Herb item with the catalog ginger id.
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-20261130-70263328',
          clinicalDiagnosisSummary: null,
          interactionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 30,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
          items: [
            {
              id: 'i1',
              itemType: 'Herb',
              herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
              name: 'زنجبيل',
              dosage: '4',
              frequency: null,
              duration: null,
              instructions: 'nj',
            },
          ],
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
    expect(screen.queryByText(/"herbId"/)).toBeNull();
  });

  it('an empty items list renders as "none", never blank', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-1',
          clinicalDiagnosisSummary: null,
          interactionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
          items: [],
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText('لا يوجد')).toBeTruthy();
  });

  it('a missing consultation shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Consultation not found.'));
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});

describe('ConsultationDetailPage — overview layout, patient card & video labels', () => {
  // The active-prescriptions string from the live screenshot
  // (RX-20261130-70263328) + the live patient (seeder values),
  // in the NEW unified shape (`Items`, not the old `Herbs` array).
  const screenshotHerbs =
    '[{"Items":[{"ItemType":"Herb","Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","Name":"زنجبيل","Frequency":null,"Duration":null,"Instructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';

  function liveSummary(): PatientClinicalSummaryDetailResponse {
    const base = summary();
    return {
      patient: {
        ...base.patient,
        fullName: 'Ahmed Mahmoud',
        email: 'patient@erp.local',
        nationalId: '29001011234567',
        dateOfBirth: '1990-01-01',
        gender: 'Male',
        bloodType: 'APositive',
        weightKg: 75.5,
        heightCm: 178,
        emergencyContactName: 'Mona Mahmoud',
        emergencyContactPhone: '+201000000003',
      },
      clinicalSummary: { ...base.clinicalSummary, activeHerbalPrescriptionsJson: screenshotHerbs },
    };
  }

  it('the overview is aligned rows: patient + case, intake + timeline, summary full width', async () => {
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('/clinical-summary')) return Promise.resolve(liveSummary());
      return Promise.resolve(
        detail({
          consultation: {
            ...detail().consultation,
            status: 'Completed',
            clinicalSummaryConsentGranted: true,
            acceptedAtUtc: '2026-11-30T10:30:00Z',
            completedAtUtc: '2026-11-30T12:30:00Z',
          },
          chatRoomId: 'room-1',
          isChatReadOnly: true,
          chatRoom: { id: 'room-1', isReadOnly: true, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: '2026-11-30T12:30:00Z' },
          videoSession: {
            videoSessionId: 'vs1',
            id: 'vs1',
            provider: 'Jitsi',
            serverUrl: null,
            roomName: null,
            joinUrl: null,
            providerType: 'Jitsi',
            externalRoomName: null,
            sessionStatus: 'Ended',
            startedAtUtc: '2026-11-30T11:15:00Z',
            endedAtUtc: '2026-11-30T11:25:00Z',
            durationSeconds: 322,
          },
          prescription: {
            id: 'rx1',
            prescriptionNumber: 'RX-20261130-70263328',
            clinicalDiagnosisSummary: 'صداع مزمن',
            interactionWarnings: null,
            dietaryAndLifestyleInstructions: null,
            durationDays: 30,
            pdfDocumentUrl: null,
            issuedAtUtc: '2026-11-30T12:00:00Z',
            items: [],
          },
        }),
      );
    });
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    // Rows, not columns: row 1 pairs patient data with case info,
    // row 2 pairs intake with the timeline, row 3 is the summary.
    const row1 = await screen.findByTestId('overview-row-1');
    expect(within(row1).getByText('بيانات المريض')).toBeTruthy();
    expect(within(row1).getByText('معلومات الحالة')).toBeTruthy();
    // The name shows in the patient-data card here and again in the
    // summary header in row 3 — wait for the summary query to load.
    await waitFor(() => {
      expect(screen.getAllByText(/Ahmed Mahmoud/)).toHaveLength(2);
    });
    const row2 = screen.getByTestId('overview-row-2');
    expect(within(row2).getByText('الخط الزمني للنشاط')).toBeTruthy();
    // The timeline itself is untouched (same events as the live run).
    expect(within(row2).getByText('انتهت مكالمة الفيديو')).toBeTruthy();
    expect(within(row2).getByText('322 ثانية')).toBeTruthy();

    const summaryRow = screen.getByTestId('overview-summary-row');
    expect(within(summaryRow).getByText('الملخص السريري')).toBeTruthy();
    // The active prescriptions render as rows, never as raw JSON.
    expect(within(summaryRow).getByText('RX-20261130-70263328')).toBeTruthy();
    expect(within(summaryRow).getByText('زنجبيل · 4')).toBeTruthy();
    expect(within(summaryRow).queryByText(/"HerbName"/)).toBeNull();

    // Document order is the visual order: patient → case → intake →
    // timeline → summary.
    const headings = ['بيانات المريض', 'معلومات الحالة', 'بيانات الإدخال', 'الخط الزمني للنشاط', 'الملخص السريري'].map(
      (text) => screen.getByText(text),
    );
    let prev: HTMLElement | undefined;
    for (const curr of headings) {
      if (prev) {
        expect(prev.compareDocumentPosition(curr) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
      }
      prev = curr;
    }
  });

  it('the video provider and session status have clear labels and translated values (not raw enums)', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        videoSession: {
          videoSessionId: 'vs1',
          id: 'vs1',
          provider: 'Jitsi',
          serverUrl: null,
          roomName: null,
          joinUrl: null,
          providerType: 'Jitsi',
          externalRoomName: null,
          sessionStatus: 'Ended',
          startedAtUtc: '2026-11-30T11:00:00Z',
          endedAtUtc: '2026-11-30T11:10:00Z',
          durationSeconds: 600,
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.getByText('مزوّد الفيديو')).toBeTruthy();
    expect(screen.getByText('Jitsi')).toBeTruthy();
    expect(screen.getByText('حالة الفيديو')).toBeTruthy();
    expect(screen.getByText('انتهت')).toBeTruthy();
    // No raw enum value on screen.
    expect(screen.queryByText('Ended')).toBeNull();
  });

  it('without consent row 1 shows the consent note, no patient card, and no summary row', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const row1 = await screen.findByTestId('overview-row-1');
    expect(within(row1).getByText('المريض موافقش على مشاركة ملخصه السريري.')).toBeTruthy();
    expect(within(row1).queryByText('بيانات المريض')).toBeNull();
    // No summary row at all without consent.
    expect(screen.queryByTestId('overview-summary-row')).toBeNull();
  });
});

describe('ConsultationDetailPage — intake (BACKEND_FIXES.md #6)', () => {
  function withIntake() {
    return detail({
      consultation: {
        ...detail().consultation,
        intake: {
          symptomDuration: 'أسبوعان',
          symptomSeverity: 'Moderate',
          allergies: ['Penicillin'],
          currentMedications: [],
          chronicConditions: ['Mild Hypertension'],
          isPregnantOrBreastfeeding: false,
          additionalNotes: 'الصداع بيزيد بالليل',
        },
        disclaimerVersion: '2026-11-30-v1',
      },
    });
  }

  it('shows the intake answers: duration, localized severity, lists, pregnancy answer, notes, disclaimer version', async () => {
    mockApiFetch.mockResolvedValue(withIntake());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('بيانات الإدخال')).toBeTruthy();
    expect(screen.getByText('أسبوعان')).toBeTruthy();
    expect(screen.getByText('متوسطة')).toBeTruthy();
    expect(screen.getByText('Penicillin')).toBeTruthy();
    expect(screen.getByText('Mild Hypertension')).toBeTruthy();
    expect(screen.getByText('الصداع بيزيد بالليل')).toBeTruthy();
    expect(screen.getByText('إصدار إخلاء المسؤولية: 2026-11-30-v1')).toBeTruthy();
    // The pregnancy answer is an explicit "No", not a blank.
    expect(screen.getByText('حامل أو مرضع')).toBeTruthy();
    expect(screen.getByText('لا')).toBeTruthy();
  });

  it('an explicit empty list renders as "none", never blank', async () => {
    mockApiFetch.mockResolvedValue(withIntake());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('بيانات الإدخال');
    // currentMedications is [] — the medications list says "none".
    const medicationsLabel = screen.getByText('الأدوية الحالية');
    expect(medicationsLabel.parentElement?.textContent).toContain('لا يوجد');
  });

  it('a consultation predating mandatory intake says so instead of blank fields', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByText('بيانات الإدخال')).toBeTruthy();
    expect(
      screen.getByText('لا توجد بيانات إدخال لهذه الاستشارة — أُنشئت قبل إضافة الإدخال الإجباري.'),
    ).toBeTruthy();
    expect(screen.queryByText('مدة الأعراض')).toBeNull();
  });
});

describe('ConsultationDetailPage — no red-flag review (the backend has none)', () => {
  it('shows no red-flag banner or review action, and never gates Accept on a red flag', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.queryByTestId('red-flag-banner')).toBeNull();
    expect(screen.queryByRole('button', { name: 'مراجعة العلامة الحمراء' })).toBeNull();
    expect((screen.getByRole('button', { name: 'قبول' }) as HTMLButtonElement).disabled).toBe(false);
    // POST /consultations/{id}/red-flag-review does not exist — never called.
    expect(mockApiFetch.mock.calls.some(([path]) => String(path).includes('red-flag'))).toBe(false);
  });
});

describe('ConsultationDetailPage — files tab (GET /consultations/{id}/attachments)', () => {
  function attachment(overrides: Partial<AttachmentResponse['file']> = {}, ready = true): AttachmentResponse {
    const id = overrides.id ?? 'f1';
    return {
      attachmentUrl: `/api/v1/consultations/${CONSULTATION_ID}/attachments/${id}`,
      file: {
        id,
        scopeType: 'consultation',
        scopeId: CONSULTATION_ID,
        uploadedByUserId: 'u1',
        kind: 'Pdf',
        fileName: 'lab-results.pdf',
        contentType: 'application/pdf',
        sizeBytes: 1536,
        status: 'Ready',
        rejectionCode: null,
        durationSeconds: null,
        width: null,
        height: null,
        hasThumbnail: false,
        hasPreview: false,
        createdAtUtc: '2026-11-30T11:00:00Z',
        readyAtUtc: '2026-11-30T11:00:05Z',
        ...overrides,
      },
      links: ready
        ? { url: 'https://storage.test/list-link', thumbnailUrl: null, previewUrl: null, expiresAtUtc: '2026-11-30T11:05:00Z' }
        : null,
    };
  }

  const filesPage = (items: AttachmentResponse[]) => ({
    items,
    totalCount: items.length,
    pageNumber: 1,
    pageSize: 20,
    totalPages: items.length ? 1 : 0,
  });

  function mockWithFiles(items: AttachmentResponse[]) {
    mockApiFetch.mockImplementation((path: string) => {
      if (path === `/consultations/${CONSULTATION_ID}`) return Promise.resolve(detail());
      if (path === `/consultations/${CONSULTATION_ID}/attachments`) return Promise.resolve(filesPage(items));
      if (path === `/consultations/${CONSULTATION_ID}/attachments/f1`) {
        return Promise.resolve({
          ...attachment(),
          links: { url: 'https://storage.test/fresh-link', thumbnailUrl: null, previewUrl: null, expiresAtUtc: '2026-11-30T11:10:00Z' },
        });
      }
      return Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    });
  }

  it('lists the files only once the tab is opened, with localized type, size and status', async () => {
    const user = userEvent.setup();
    mockWithFiles([
      attachment(),
      attachment({ id: 'f2', kind: 'Image', fileName: 'rash.jpg', contentType: 'image/jpeg', sizeBytes: 2 * 1024 * 1024, status: 'Processing', readyAtUtc: null }, false),
    ]);
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(mockApiFetch).not.toHaveBeenCalledWith(`/consultations/${CONSULTATION_ID}/attachments`, expect.anything());

    await user.click(screen.getByRole('tab', { name: 'الملفات' }));
    expect(await screen.findByText('lab-results.pdf')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(`/consultations/${CONSULTATION_ID}/attachments`, {
      query: { pageNumber: 1, pageSize: 20 },
    });
    expect(screen.getByText('rash.jpg')).toBeTruthy();
    expect(screen.getByText('مستند PDF')).toBeTruthy();
    expect(screen.getByText('صورة')).toBeTruthy();
    expect(screen.getByText('1.5 كيلوبايت')).toBeTruthy();
    expect(screen.getByText('2 ميجابايت')).toBeTruthy();
    expect(screen.getByText('جاهز')).toBeTruthy();
    expect(screen.getByText('قيد المعالجة')).toBeTruthy();
    // Only a Ready file can be downloaded.
    expect((screen.getByRole('button', { name: 'تنزيل lab-results.pdf' }) as HTMLButtonElement).disabled).toBe(false);
    expect((screen.getByRole('button', { name: 'تنزيل rash.jpg' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('download re-signs the link through GET .../attachments/{fileId} and saves the bytes under the file name', async () => {
    const user = userEvent.setup();
    const blob = new Blob(['%PDF'], { type: 'application/pdf' });
    const fetchMock = vi.fn(async () => new Response(blob, { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);
    try {
      mockWithFiles([attachment()]);
      renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));
      await screen.findByText('صداع مستمر من أسبوع');
      await user.click(screen.getByRole('tab', { name: 'الملفات' }));
      await user.click(await screen.findByRole('button', { name: 'تنزيل lab-results.pdf' }));

      await waitFor(() => expect(vi.mocked(saveBlob)).toHaveBeenCalledTimes(1));
      expect(mockApiFetch).toHaveBeenCalledWith(`/consultations/${CONSULTATION_ID}/attachments/f1`);
      // The fresh link is used, never the (soon expired) one from the list.
      expect(fetchMock).toHaveBeenCalledWith('https://storage.test/fresh-link');
      expect(vi.mocked(saveBlob).mock.calls[0]![1]).toBe('lab-results.pdf');
    } finally {
      vi.unstubAllGlobals();
    }
  });

  it('an empty list shows the empty state', async () => {
    const user = userEvent.setup();
    mockWithFiles([]);
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));
    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'الملفات' }));
    expect(await screen.findByText('لا توجد ملفات في هذه الاستشارة بعد')).toBeTruthy();
  });

  it('?tab=files opens the files tab directly', async () => {
    mockWithFiles([attachment()]);
    renderWithProviders(
      <AccessContext.Provider value={accessValue(pharmacistEnt, 'Pharmacist')}>
        <Routes>
          <Route path="/app/consultations/:id" element={<ConsultationDetailPage />} />
        </Routes>
      </AccessContext.Provider>,
      { route: `/app/consultations/${CONSULTATION_ID}?tab=files` },
    );
    expect(await screen.findByText('lab-results.pdf')).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'الملفات', selected: true })).toBeTruthy();
  });

  it('a role the attachments endpoint refuses (SuperAdmin) gets no files tab, and ?tab=files falls back to the overview', async () => {
    mockWithFiles([attachment()]);
    renderWithProviders(
      <AccessContext.Provider value={accessValue(pharmacistEnt, 'SuperAdmin')}>
        <Routes>
          <Route path="/app/consultations/:id" element={<ConsultationDetailPage />} />
        </Routes>
      </AccessContext.Provider>,
      { route: `/app/consultations/${CONSULTATION_ID}?tab=files` },
    );
    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    expect(screen.queryByRole('tab', { name: 'الملفات' })).toBeNull();
    expect(mockApiFetch).not.toHaveBeenCalledWith(`/consultations/${CONSULTATION_ID}/attachments`, expect.anything());
  });
});

describe('ConsultationDetailPage — herb names follow the UI language', () => {
  // The seeded catalog ginger — the same id stored in RX-20261130-70263328.
  const GINGER: HerbResponse = {
    id: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
    scientificName: 'Zingiber officinale',
    arabicCommonName: 'زنجبيل',
    englishCommonName: 'Ginger',
    activeIngredients: 'Gingerol',
    contraindicationsJson: '[]',
    standardPreparationForms: 'Tea',
    isApprovedForPrescription: true,
  };

  function herbPage(items: HerbResponse[]) {
    return { items, totalCount: items.length, pageNumber: 1, pageSize: 50, totalPages: 1 };
  }

  // Live stored value: Arabic name, catalog ginger id — now a real
  // items[] array, not a JSON string.
  const SEED_RX_ITEMS: PrescriptionItemDto[] = [
    {
      id: 'i1',
      itemType: 'Herb',
      herbId: '7d40887b-010a-4736-9b43-f8e721cf9fd1',
      name: 'زنجبيل',
      dosage: '4',
      frequency: null,
      duration: null,
      instructions: 'nj',
    },
  ];
  // Same RX plus a free-text custom herb (null id, typed name).
  const MIXED_RX_ITEMS: PrescriptionItemDto[] = [
    ...SEED_RX_ITEMS,
    {
      id: 'i2',
      itemType: 'Herb',
      herbId: null,
      name: 'بابونج',
      dosage: '1 tsp',
      frequency: null,
      duration: null,
      instructions: 'Boil',
    },
  ];
  const screenshotHerbs =
    '[{"Items":[{"ItemType":"Herb","Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","Name":"زنجبيل","Frequency":null,"Duration":null,"Instructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","ConsultantProfileId":"55555555-5555-5555-5555-555555555555"}]';

  function completedWithRx(items: PrescriptionItemDto[]) {
    return detail({
      consultation: {
        ...detail().consultation,
        status: 'Completed',
        clinicalSummaryConsentGranted: true,
        acceptedAtUtc: '2026-11-30T10:30:00Z',
        completedAtUtc: '2026-11-30T12:30:00Z',
      },
      prescription: {
        id: 'rx1',
        prescriptionNumber: 'RX-20261130-70263328',
        clinicalDiagnosisSummary: 'صداع مزمن',
        items,
        interactionWarnings: null,
        dietaryAndLifestyleInstructions: null,
        durationDays: 30,
        pdfDocumentUrl: null,
        issuedAtUtc: '2026-11-30T12:00:00Z',
      },
    });
  }

  function liveSummary(): PatientClinicalSummaryDetailResponse {
    const base = summary();
    return {
      patient: {
        ...base.patient,
        fullName: 'Ahmed Mahmoud',
        email: 'patient@erp.local',
        nationalId: '29001011234567',
        dateOfBirth: '1990-01-01',
        gender: 'Male',
        bloodType: 'APositive',
        weightKg: 75.5,
        heightCm: 178,
        emergencyContactName: 'Mona Mahmoud',
        emergencyContactPhone: '+201000000003',
      },
      clinicalSummary: { ...base.clinicalSummary, activeHerbalPrescriptionsJson: screenshotHerbs },
    };
  }

  it('English UI shows "Ginger" in the summary row and the recommendation tab; a custom herb shows its typed text', async () => {
    const user = userEvent.setup();
    useUiStore.getState().setLanguage('en');
    try {
      mockApiFetch.mockImplementation((path: string) => {
        if (path === '/consultations/herbs') return Promise.resolve(herbPage([GINGER]));
        if (path.includes('/clinical-summary')) return Promise.resolve(liveSummary());
        return Promise.resolve(completedWithRx(MIXED_RX_ITEMS));
      });
      renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

      // Overview: the summary row resolves the seeded RX to English.
      // findByText: the row renders while the summary query is still
      // loading (skeleton) — wait for its content, not just the row.
      const summaryRow = await screen.findByTestId('overview-summary-row');
      expect(await within(summaryRow).findByText('Ginger · 4')).toBeTruthy();
      expect(screen.queryByText('زنجبيل')).toBeNull();

      // Recommendation tab: catalog herb in English, custom herb as typed.
      await user.click(screen.getByRole('tab', { name: 'Recommendation' }));
      expect(await screen.findByText('Ginger · 4')).toBeTruthy();
      expect(screen.getByText('بابونج · 1 tsp')).toBeTruthy();
      expect(screen.queryByText('زنجبيل')).toBeNull();
    } finally {
      useUiStore.getState().setLanguage('ar');
    }
  });

  it('Arabic UI shows "زنجبيل" for the same stored RX', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/consultations/herbs') return Promise.resolve(herbPage([GINGER]));
      if (path.includes('/clinical-summary')) return Promise.resolve(liveSummary());
      return Promise.resolve(completedWithRx(SEED_RX_ITEMS));
    });
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const summaryRow = await screen.findByTestId('overview-summary-row');
    expect(await within(summaryRow).findByText('زنجبيل · 4')).toBeTruthy();

    await user.click(screen.getByRole('tab', { name: 'التوصية' }));
    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
    expect(screen.queryByText('Ginger')).toBeNull();
  });
});

describe('ConsultationDetailPage — new backend fields and statuses (679a664)', () => {
  it('shows the new fields when present: names, specialization, schedule, unread count, last message, cancellation reason', async () => {
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: {
          ...detail().consultation,
          status: 'Cancelled',
          patientName: 'Ahmed Mahmoud',
          consultantName: 'Dr. Sara',
          consultantSpecialization: 'Cardiology',
          scheduledStartUtc: '2026-12-01T10:00:00Z',
          scheduledEndUtc: '2026-12-01T10:30:00Z',
          cancellationReason: 'Patient asked to cancel',
          cancelledAtUtc: '2026-11-30T09:00:00Z',
          unreadMessageCount: 3,
          lastMessageAtUtc: '2026-11-30T11:05:00Z',
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    // Real names from the backend, never fabricated ids.
    expect(screen.getByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('Dr. Sara')).toBeTruthy();
    // Localized specialization label, not the raw enum.
    expect(screen.getByText('أمراض القلب')).toBeTruthy();
    expect(screen.queryByText('Cardiology')).toBeNull();
    // Schedule + last message rows.
    expect(screen.getByText('بداية الموعد المحدد')).toBeTruthy();
    expect(screen.getByText('نهاية الموعد المحدد')).toBeTruthy();
    expect(screen.getByText('آخر رسالة في')).toBeTruthy();
    // Unread count tile: label + the count.
    expect(
      screen.getByText('رسائل غير مقروءة').parentElement?.textContent,
    ).toContain('3');
    // Cancellation reason, like the rejection reason.
    expect(screen.getByText('سبب الإلغاء')).toBeTruthy();
    expect(screen.getByText('Patient asked to cancel')).toBeTruthy();
    // Cancelled renders as a real state, not an error.
    expect(screen.getByText('ملغاة')).toBeTruthy();
  });

  it('hides every new field row when the backend did not send it', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.queryByText('المستشار')).toBeNull();
    expect(screen.queryByText('تخصص المستشار')).toBeNull();
    expect(screen.queryByText('رسائل غير مقروءة')).toBeNull();
    expect(screen.queryByText('آخر رسالة في')).toBeNull();
    expect(screen.queryByText('بداية الموعد المحدد')).toBeNull();
    expect(screen.queryByText('سبب الإلغاء')).toBeNull();
  });

  it('PendingApproval shows the Accept/Reject buttons (the backend accepts from PendingApproval)', async () => {
    mockApiFetch.mockResolvedValue(
      detail({ consultation: { ...detail().consultation, status: 'PendingApproval' } }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByRole('button', { name: 'قبول' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'رفض' })).toBeTruthy();
    expect(screen.getByText('بانتظار الموافقة')).toBeTruthy();
  });

  it('Confirmed renders as a real state with the prescription button (no invented transition)', async () => {
    mockApiFetch.mockResolvedValue(
      detail({ consultation: { ...detail().consultation, status: 'Confirmed' } }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.getByText('مؤكدة')).toBeTruthy();
    // IssuePrescription accepts Confirmed directly — the button is there.
    expect(screen.getByRole('button', { name: 'إصدار الوصفة أو الدواء' })).toBeTruthy();
    // No accept/reject here: Confirmed is past acceptance.
    expect(screen.queryByRole('button', { name: 'قبول' })).toBeNull();
  });
});
