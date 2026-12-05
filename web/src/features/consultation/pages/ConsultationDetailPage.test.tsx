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
  type ConsultationResponse,
  type PatientClinicalSummaryDetailResponse,
} from '../api/consultationApi';
import type { HerbResponse } from '../api/herbApi';
import { consultationKeys } from '../api/pharmacistApi';
import { ConsultationDetailPage } from './ConsultationDetailPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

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
      pharmacistProfileId: '55555555-5555-5555-5555-555555555555',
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
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/accept', {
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
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/reject', {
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

describe('ConsultationDetailPage — old-style tabs (overview / recommendation)', () => {
  it('there are only two tabs, overview by default — no conversation tab, no video button anywhere on the detail page', async () => {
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

    // Two tabs, overview by default: the consultation info (complaint)
    // is in the overview, and there is no conversation tab at all —
    // the chat (and its video start) lives on the Messages page only.
    expect(screen.getByRole('tab', { name: 'نظرة عامة' })).toBeTruthy();
    expect(screen.getByRole('tab', { name: 'التوصية' })).toBeTruthy();
    expect(screen.queryByRole('tab', { name: 'المحادثة' })).toBeNull();
    expect(screen.getAllByRole('tab')).toHaveLength(2);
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
          prescribedHerbsJson: '[]',
          drugHerbInteractionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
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

  it('parses the prescribed herbs JSON string into a list', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-1',
          clinicalDiagnosisSummary: 'صداع مزمن',
          prescribedHerbsJson:
            '[{"herbId":"h1","herbName":"Ginger","dosage":"1 tsp","preparationInstructions":null,"frequency":"twice daily","durationDays":7}]',
          drugHerbInteractionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText(/Ginger · 1 tsp · twice daily · 7 يوم/)).toBeTruthy();
    expect(screen.getByText('RX-1')).toBeTruthy();
  });

  it('parses PascalCase prescribed-herbs JSON from the backend into a list', async () => {
    // Live value from RX-20261130-70263328 (2026-11-30): the backend stores
    // prescribedHerbsJson with PascalCase keys, which used to render as a
    // raw JSON string on the detail page.
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-20261130-70263328',
          clinicalDiagnosisSummary: null,
          prescribedHerbsJson:
            '[{"Dosage": "4", "HerbId": "7d40887b-010a-4736-9b43-f8e721cf9fd1", "HerbName": "زنجبيل", "Frequency": null, "DurationDays": null, "PreparationInstructions": "nj"}]',
          drugHerbInteractionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 30,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
    expect(screen.queryByText(/"HerbName"/)).toBeNull();
  });

  it('malformed prescribed-herbs JSON renders the raw string instead of crashing', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      detail({
        consultation: { ...detail().consultation, status: 'Completed' },
        prescription: {
          id: 'rx1',
          prescriptionNumber: 'RX-1',
          clinicalDiagnosisSummary: null,
          prescribedHerbsJson: '{not json',
          drugHerbInteractionWarnings: null,
          dietaryAndLifestyleInstructions: null,
          durationDays: 7,
          pdfDocumentUrl: null,
          issuedAtUtc: '2026-11-30T12:00:00Z',
        },
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    await user.click(screen.getByRole('tab', { name: 'التوصية' }));

    expect(await screen.findByText('{not json')).toBeTruthy();
  });

  it('a missing consultation shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Consultation not found.'));
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});

describe('ConsultationDetailPage — overview layout, patient card & video labels', () => {
  // The EXACT active-prescriptions string from the live screenshot
  // (RX-20261130-70263328) + the live patient (seeder values).
  const screenshotHerbs =
    '[{"Herbs":[{"Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","HerbName":"زنجبيل","Frequency":null,"DurationDays":null,"PreparationInstructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","PharmacistProfileId":"55555555-5555-5555-5555-555555555555"}]';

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
            prescribedHerbsJson: '[]',
            drugHerbInteractionWarnings: null,
            dietaryAndLifestyleInstructions: null,
            durationDays: 30,
            pdfDocumentUrl: null,
            issuedAtUtc: '2026-11-30T12:00:00Z',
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

describe('ConsultationDetailPage — red flags (BACKEND_FIXES.md #6)', () => {
  const flagged = (overrides: Partial<ConsultationResponse> = {}) =>
    detail({
      consultation: {
        ...detail().consultation,
        hasRedFlags: true,
        redFlags: ['chest-pain'],
        redFlagDetectedAtUtc: '2026-11-30T10:05:00Z',
        regulatoryReportReference: 'RPT-20261130-0001',
        ...overrides,
      },
    });

  it('an unreviewed flag shows the banner with Arabic rule labels, detected time and report reference — and Accept is disabled while Reject stays open', async () => {
    mockApiFetch.mockResolvedValue(flagged());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const banner = await screen.findByTestId('red-flag-banner');
    expect(within(banner).getByText('علامة حمراء — أعراض طارئة')).toBeTruthy();
    expect(within(banner).getByText('ألم في الصدر')).toBeTruthy();
    // Label + value share one <p> ("مرجع البلاغ التنظيمي: RPT-…"), so match by regex.
    expect(within(banner).getByText(/RPT-20261130-0001/)).toBeTruthy();
    expect(within(banner).getByText(/تم الرصد في/)).toBeTruthy();
    expect(
      within(banner).getByText(/الاستشارة دي محتاجة مراجعة قبل القبول أو إصدار الوصفة/),
    ).toBeTruthy();
    expect(within(banner).getByRole('button', { name: 'مراجعة العلامة الحمراء' })).toBeTruthy();

    // The server 409s an accept while the flag is unreviewed, so the
    // button is disabled; rejecting a flagged case stays possible.
    expect((screen.getByRole('button', { name: 'قبول' }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'رفض' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('reviewing Cleared sends exactly { decision, notes } and toasts', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/red-flag-review')
        ? Promise.resolve({
            ...flagged().consultation,
            hasRedFlags: true,
            redFlagReviewedAtUtc: '2026-11-30T11:00:00Z',
            redFlagReviewDecision: 'Cleared',
          })
        : Promise.resolve(flagged()),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await user.click(await screen.findByRole('button', { name: 'مراجعة العلامة الحمراء' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText(/ملاحظات المراجعة/), 'أُعيد التقييم — غير قلبي.');
    await user.click(within(dialog).getByRole('button', { name: 'تأكيد المراجعة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/red-flag-review', {
        method: 'POST',
        body: { decision: 'Cleared', notes: 'أُعيد التقييم — غير قلبي.' },
      }),
    );
    expect(await screen.findByText('تمت مراجعة العلامة الحمراء')).toBeTruthy();
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('reviewing EmergencyReferral sends that decision with notes: null when empty', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/red-flag-review')
        ? Promise.resolve({
            ...flagged().consultation,
            status: 'Rejected',
            hasRedFlags: true,
            redFlagReviewedAtUtc: '2026-11-30T11:00:00Z',
            redFlagReviewDecision: 'EmergencyReferral',
          })
        : Promise.resolve(flagged()),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await user.click(await screen.findByRole('button', { name: 'مراجعة العلامة الحمراء' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('radio', { name: 'تحويل طارئ' }));
    await user.click(within(dialog).getByRole('button', { name: 'تأكيد المراجعة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/red-flag-review', {
        method: 'POST',
        body: { decision: 'EmergencyReferral', notes: null },
      }),
    );
    expect(await screen.findByText('تمت مراجعة العلامة الحمراء')).toBeTruthy();
  });

  it('a reviewed flag keeps the banner with the decision and time, hides the review button, and re-enables Accept', async () => {
    mockApiFetch.mockResolvedValue(
      flagged({
        redFlagReviewedAtUtc: '2026-11-30T11:00:00Z',
        redFlagReviewDecision: 'Cleared',
      }),
    );
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const banner = await screen.findByTestId('red-flag-banner');
    expect(within(banner).getByText('ألم في الصدر')).toBeTruthy();
    expect(within(banner).getByText(/تمت المراجعة في/)).toBeTruthy();
    expect(within(banner).getByText(/تمت المراجعة: لا خطر — يمكن المتابعة/)).toBeTruthy();
    expect(within(banner).queryByRole('button', { name: 'مراجعة العلامة الحمراء' })).toBeNull();
    expect(within(banner).queryByText('الاستشارة دي محتاجة مراجعة قبل القبول أو إصدار الوصفة.')).toBeNull();
    expect((screen.getByRole('button', { name: 'قبول' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('no banner at all when the consultation was never flagged', async () => {
    mockApiFetch.mockResolvedValue(detail());
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.queryByTestId('red-flag-banner')).toBeNull();
  });

  it('an unknown rule code renders raw instead of crashing', async () => {
    mockApiFetch.mockResolvedValue(flagged({ redFlags: ['some-new-rule'] }));
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const banner = await screen.findByTestId('red-flag-banner');
    expect(within(banner).getByText('some-new-rule')).toBeTruthy();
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

  // Live stored value: PascalCase keys, Arabic name, catalog ginger id.
  const SEED_RX_JSON =
    '[{"Dosage": "4", "HerbId": "7d40887b-010a-4736-9b43-f8e721cf9fd1", "HerbName": "زنجبيل", "Frequency": null, "DurationDays": null, "PreparationInstructions": "nj"}]';
  // Same RX plus a free-text custom herb (null id, typed name).
  const MIXED_RX_JSON =
    '[{"Dosage": "4", "HerbId": "7d40887b-010a-4736-9b43-f8e721cf9fd1", "HerbName": "زنجبيل", "Frequency": null, "DurationDays": null, "PreparationInstructions": "nj"}, {"Dosage": "1 tsp", "HerbId": null, "HerbName": "بابونج", "Frequency": null, "DurationDays": null, "PreparationInstructions": "Boil"}]';
  const screenshotHerbs =
    '[{"Herbs":[{"Dosage":"4","HerbId":"7d40887b-010a-4736-9b43-f8e721cf9fd1","HerbName":"زنجبيل","Frequency":null,"DurationDays":null,"PreparationInstructions":"nj"}],"IssuedAtUtc":"2026-11-30T02:32:30.9877642+00:00","ConsultationId":"c2f7c5c9-52a8-4a83-9872-c681c67046c7","PrescriptionId":"fb27733f-e375-476d-b224-b7f3a0fba168","PrescriptionNumber":"RX-20261130-70263328","PharmacistProfileId":"55555555-5555-5555-5555-555555555555"}]';

  function completedWithRx(prescribedHerbsJson: string) {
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
        prescribedHerbsJson,
        drugHerbInteractionWarnings: null,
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
        if (path === '/telepharmacy/herbs') return Promise.resolve(herbPage([GINGER]));
        if (path.includes('/clinical-summary')) return Promise.resolve(liveSummary());
        return Promise.resolve(completedWithRx(MIXED_RX_JSON));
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
      if (path === '/telepharmacy/herbs') return Promise.resolve(herbPage([GINGER]));
      if (path.includes('/clinical-summary')) return Promise.resolve(liveSummary());
      return Promise.resolve(completedWithRx(SEED_RX_JSON));
    });
    renderDetail(accessValue(pharmacistEnt, 'Pharmacist'));

    const summaryRow = await screen.findByTestId('overview-summary-row');
    expect(await within(summaryRow).findByText('زنجبيل · 4')).toBeTruthy();

    await user.click(screen.getByRole('tab', { name: 'التوصية' }));
    expect(await screen.findByText('زنجبيل · 4')).toBeTruthy();
    expect(screen.queryByText('Ginger')).toBeNull();
  });
});
