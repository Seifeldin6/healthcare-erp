import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { evaluateAccess } from '@/features/access-control/policy';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { ChatMessageResponse } from '../api/chatApi';
import type {
  ConsultationDetailResponse,
  ConsultationResponse,
  PagedResult,
  PatientClinicalSummaryDetailResponse,
} from '../api/consultationApi';
import type { StartVideoResponse } from '../api/videoApi';
import { MessagesPage } from './MessagesPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

// The Jitsi frame opens when a video start/join succeeds — stub the SDK
// (same mock as VideoCallPanel.test.tsx) so no real Jitsi code loads.
vi.mock('@jitsi/react-sdk', () => ({
  JitsiMeeting: () => <div data-testid="jitsi-meeting">jitsi</div>,
}));

// The real SignalR service is never started in jsdom — the ChatPanel
// subscribes without connecting (same mock as the detail tests).
vi.mock('../api/chatSignalR', () => ({
  chatSignalR: {
    subscribe: vi.fn(() => () => undefined),
    sendMessage: vi.fn(async () => undefined),
  },
}));

const mockApiFetch = vi.mocked(apiFetch);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';

const pharmacistSession: Session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const doctorSession: Session = {
  user: { id: 'doc-1', role: 'Doctor', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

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

function consultation(overrides: Partial<ConsultationResponse> = {}): ConsultationResponse {
  return {
    id: 'c1',
    patientId: PATIENT_ID,
    consultantProfileId: '55555555-5555-5555-5555-555555555555',
    tenantId: '11111111-1111-1111-1111-111111111111',
    agreedFeeAmount: 150,
    chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
    clinicalSummaryConsentGranted: false,
    status: 'ActiveChat',
    rejectionReason: null,
    requestedAtUtc: '2026-11-30T10:00:00Z',
    expiresAtUtc: '2026-12-07T10:00:00Z',
    acceptedAtUtc: '2026-11-30T10:30:00Z',
    completedAtUtc: null,
    ...overrides,
  };
}

function message(overrides: Partial<ChatMessageResponse> = {}): ChatMessageResponse {
  return {
    id: 'm1',
    chatRoomId: 'room-1',
    senderUserId: 'patient-user',
    senderRole: 'Patient',
    messageType: 'Text',
    messageContent: 'أهلا دكتور',
    attachmentUrl: null,
    isRead: false,
    sentAtUtc: '2026-11-30T11:05:00Z',
    ...overrides,
  };
}

function detail(overrides: Partial<ConsultationDetailResponse> = {}): ConsultationDetailResponse {
  return {
    consultation: consultation(),
    chatRoomId: 'room-1',
    isChatReadOnly: false,
    chatRoom: { id: 'room-1', isReadOnly: false, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: null },
    prescription: null,
    videoSession: null,
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 50, totalPages };
}

function summary(): PatientClinicalSummaryDetailResponse {
  return {
    patient: {
      id: PATIENT_ID,
      userId: '33333333-3333-3333-3333-333333333333',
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
    clinicalSummary: {
      id: 's1',
      patientId: PATIENT_ID,
      allergiesJson: '["Penicillin"]',
      chronicConditionsJson: '["Mild Hypertension"]',
      activeMedicationsJson: '["Amlodipine 5mg"]',
      activeHerbalPrescriptionsJson: null,
      majorSurgeriesJson: '["Appendectomy"]',
      lastUpdatedAtUtc: '2026-11-01T00:00:00Z',
    },
  };
}

const videoResponse: StartVideoResponse = {
  videoSessionId: 'vs1',
  consultationId: 'c1',
  provider: 'Jitsi',
  serverUrl: 'https://meet.example.com',
  roomName: 'room-1',
  joinUrl: 'https://meet.example.com/room-1',
  token: 'jwt-token',
  status: 'Active',
  startedAtUtc: '2026-11-30T12:00:00Z',
  tokenExpiresAtUtc: '2099-01-01T00:00:00Z',
  isModerator: true,
};

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
});

function renderMessages(
  route = '/app/messages',
  role: string | null = 'Pharmacist',
  session: Session = pharmacistSession,
  ent: Entitlements = pharmacistEnt,
) {
  useAuthStore.getState().setSession(session);
  return renderWithProviders(
    <AccessContext.Provider value={accessValue(ent, role)}>
      <MessagesPage />
    </AccessContext.Provider>,
    { route },
  );
}

/** List + messages + detail, all from the same fixtures. `summaryImpl`
 *  overrides the clinical-summary endpoint when given; without it the
 *  endpoint 404s (the query is only enabled with consent anyway).
 *  `listItems` overrides the list response (default: the two fixtures
 *  below, both WITHOUT consent) — pass consented items to exercise the
 *  row-name queries. */
function mockBackend(
  detailOverrides: Partial<ConsultationDetailResponse> = {},
  summaryImpl?: (path: string) => Promise<unknown>,
  listItems?: ConsultationResponse[],
) {
  mockApiFetch.mockImplementation((path: string) => {
    if (path.includes('/start-video') || path.includes('/join-video')) {
      return Promise.resolve(videoResponse);
    }
    if (path.includes('/end-video')) {
      return Promise.resolve({ consultationId: 'c1', status: 'ActiveChat' });
    }
    if (path.includes('/messages')) {
      if (path.includes('/c1/messages')) return Promise.resolve(page([message()]));
      return Promise.reject(new ApiError(404, 'Chat room not found.'));
    }
    if (path.includes('/clinical-summary')) {
      return summaryImpl ? summaryImpl(path) : Promise.reject(new ApiError(404, 'Not found.'));
    }
    if (path.includes('/consultations/c1')) return Promise.resolve(detail(detailOverrides));
    if (path === '/consultations') {
      return Promise.resolve(
        page(
          listItems ?? [
            consultation(),
            consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة', status: 'Pending' }),
          ],
        ),
      );
    }
    return Promise.reject(new ApiError(404, 'Not found.'));
  });
}

describe('MessagesPage', () => {
  it('rows show the last message as the preview, and the complaint when a consultation has no messages yet', async () => {
    mockBackend();
    renderMessages();

    // c1 has a message — the preview is the message text.
    expect(await screen.findByText('أهلا دكتور')).toBeTruthy();
    // c2 has no room (404) — the preview falls back to its complaint.
    expect(screen.getByText('ألم في المعدة')).toBeTruthy();
    // Nothing is fabricated: no fake patient name, no fake preview.
    expect(screen.queryByText(/Patient 44444444/)).toBeNull();
  });

  it('the unread dot appears only when the fetched messages prove an unread message exists', async () => {
    mockBackend();
    renderMessages();

    await screen.findByText('أهلا دكتور');
    // c1's last message is unread and not mine → dot.
    expect(screen.getAllByLabelText('رسائل غير مقروءة')).toHaveLength(1);
    // c2 has no messages → no dot.
    expect(screen.getByText('ألم في المعدة')).toBeTruthy();
  });

  it('selecting a row loads that consultation’s chat (same ChatPanel as the detail page)', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderMessages();

    // No conversation selected yet.
    expect(await screen.findByText('اختر محادثة')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الحالة c1' }));
    // The real chat panel: the message (now in the row preview AND the
    // chat bubble) + the composer.
    expect((await screen.findAllByText('أهلا دكتور'))).toHaveLength(2);
    expect(screen.getByLabelText(/اكتب رسالتك/)).toBeTruthy();
    // The open-case button is a RouterLink, so its role is "link".
    expect(screen.getByRole('link', { name: 'فتح الحالة' })).toBeTruthy();
  });

  it('?caseId= deep-links straight into a conversation', async () => {
    mockBackend();
    renderMessages('/app/messages?caseId=c1');

    expect(await screen.findByLabelText(/اكتب رسالتك/)).toBeTruthy();
    expect(screen.getAllByText('أهلا دكتور')).toHaveLength(2);
  });

  it('the search box filters the loaded conversations client-side', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderMessages();

    await screen.findByText('أهلا دكتور');
    await user.type(screen.getByLabelText('البحث في المحادثات'), 'معدة');

    await waitFor(() => expect(screen.queryByText('أهلا دكتور')).toBeNull());
    expect(screen.getByText('ألم في المعدة')).toBeTruthy();
    // The search never hits the server.
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/consultations')).toHaveLength(1);
  });

  it('an empty list shows the no-conversations state', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations'
        ? Promise.resolve(page([]))
        : Promise.reject(new ApiError(404, 'Not found.')),
    );
    renderMessages();

    expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
    expect(screen.getByText('اختر محادثة')).toBeTruthy();
  });

  it('the stuck free consultation shows the honest "still closed" note, never "opens without payment"', async () => {
    mockBackend({
      consultation: consultation({ status: 'AcceptedAwaitingPayment', agreedFeeAmount: 0 }),
      chatRoomId: null,
      chatRoom: null,
    });
    renderMessages('/app/messages?caseId=c1');

    expect(await screen.findByText('استشارة مجانية — المحادثة لسه مقفولة، مستنية التفعيل.')).toBeTruthy();
    expect(screen.queryByText('استشارة مجانية — المحادثة بتتفتح من غير دفع.')).toBeNull();
  });

  it('on Pending with fee 0 the free note says the chat opens without payment', async () => {
    mockBackend({
      consultation: consultation({ status: 'Pending', agreedFeeAmount: 0 }),
      chatRoomId: null,
      chatRoom: null,
    });
    renderMessages('/app/messages?caseId=c1');

    expect(await screen.findByText('استشارة مجانية — المحادثة بتتفتح من غير دفع.')).toBeTruthy();
  });
});

describe('MessagesPage — video panel (real start/join in the chat header)', () => {
  it('on ActiveChat the pharmacist sees Start, and starting calls start-video and opens the Jitsi frame', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderMessages('/app/messages?caseId=c1');

    const start = await screen.findByRole('button', { name: 'بدء مكالمة فيديو' });
    expect(start).toBeTruthy();
    // No link to the case page anymore — the call starts here.
    expect(screen.queryByRole('link', { name: 'مكالمة فيديو' })).toBeNull();
    // No reason shown when the button is enabled.
    expect(screen.queryByText('مكالمة الفيديو متاحة بعد ما تتفتح المحادثة.')).toBeNull();

    await user.click(start);
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
    expect(screen.getByTestId('jitsi-meeting')).toBeTruthy();
  });

  it('on InVideoCall the pharmacist sees Join (rejoin), and joining calls video-token and opens the frame', async () => {
    const user = userEvent.setup();
    mockBackend({ consultation: consultation({ status: 'InVideoCall' }) });
    renderMessages('/app/messages?caseId=c1');

    const join = await screen.findByRole('button', { name: 'الانضمام للمكالمة' });
    await user.click(join);
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/join-video', {
        method: 'POST',
        idempotencyKey: false,
      }),
    );
    expect(await screen.findByRole('dialog')).toBeTruthy();
    expect(screen.getByTestId('jitsi-meeting')).toBeTruthy();
  });

  it('on AcceptedAwaitingPayment — the stuck free consultation — no video button, and the reason says why', async () => {
    mockBackend({
      consultation: consultation({ status: 'AcceptedAwaitingPayment', agreedFeeAmount: 0 }),
      chatRoomId: null,
      chatRoom: null,
    });
    renderMessages('/app/messages?caseId=c1');

    await screen.findByText('استشارة مجانية — المحادثة لسه مقفولة، مستنية التفعيل.');
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
    expect(screen.getByText('مكالمة الفيديو متاحة بعد ما تتفتح المحادثة.')).toBeTruthy();
  });

  it('on Completed no video button, with the closed reason', async () => {
    mockBackend({
      consultation: consultation({ status: 'Completed', completedAtUtc: '2026-11-30T12:30:00Z' }),
      isChatReadOnly: true,
    });
    renderMessages('/app/messages?caseId=c1');

    await screen.findByLabelText(/اكتب رسالتك/);
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
    expect(screen.getByText('الاستشارة مقفولة — مفيش مكالمة فيديو.')).toBeTruthy();
  });

  it('a doctor on ActiveChat sees no video button — video is for the treating consultant', async () => {
    mockBackend();
    renderMessages('/app/messages?caseId=c1', 'Doctor', doctorSession);

    await screen.findByLabelText(/اكتب رسالتك/);
    expect(screen.queryByRole('button', { name: 'بدء مكالمة فيديو' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'الانضمام للمكالمة' })).toBeNull();
    expect(screen.getByText('مكالمة الفيديو للاستشاري/صيدلي المعالج بس.')).toBeTruthy();
  });
});

describe('MessagesPage — patient name in the chat header', () => {
  it('with consent the header shows the patient’s real name, with the case id kept as secondary info', async () => {
    mockBackend(
      { consultation: consultation({ clinicalSummaryConsentGranted: true }) },
      () => Promise.resolve(summary()),
    );
    renderMessages('/app/messages?caseId=c1');

    // The real name from the summary — the header title, AND both list
    // rows: they share the patient, and the row queries read the same
    // cached summary the header fetched (same query key), so the name
    // appears three times in total.
    const names = await screen.findAllByText('Ahmed Mahmoud');
    expect(names).toHaveLength(3);
    // The case short id stays visible as secondary info, next to the
    // patient id — nothing is lost by showing the name.
    expect(screen.getAllByText('الحالة c1').length).toBeGreaterThanOrEqual(1);
    expect(screen.getAllByText('معرّف المريض: 44444444').length).toBeGreaterThanOrEqual(1);
    // The list rows show the name too here (see above): no row summary
    // is FETCHED — the list items carry no consent in this fixture —
    // but the rows read the cached summary the header fetched.
    expect(screen.getByRole('button', { name: 'الحالة c1' })).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(`/core/patients/${PATIENT_ID}/clinical-summary`);
  });

  it('when the summary is unavailable the header falls back to the case short id', async () => {
    mockBackend({ consultation: consultation({ clinicalSummaryConsentGranted: true }) });
    renderMessages('/app/messages?caseId=c1');

    // No name anywhere — the title falls back to the case id (header
    // title + list row), the patient id stays in the secondary line.
    await screen.findByLabelText(/اكتب رسالتك/);
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
    expect(screen.getAllByText('الحالة c1')).toHaveLength(2);
    // The patient id is its own secondary item: the header plus the two
    // list rows (both fixture cases belong to the same patient).
    expect(screen.getAllByText('معرّف المريض: 44444444')).toHaveLength(3);
  });

  it('without consent the summary endpoint is NOT called and the header falls back to the case id', async () => {
    mockBackend();
    renderMessages('/app/messages?caseId=c1');

    await screen.findByLabelText(/اكتب رسالتك/);
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
    expect(mockApiFetch.mock.calls.map(([p]) => p).filter((p) => p.includes('/clinical-summary'))).toHaveLength(0);
  });
});

describe('MessagesPage — patient name in the conversation list', () => {
  const consentedList = [
    consultation({ clinicalSummaryConsentGranted: true }),
    consultation({
      id: 'c2',
      chiefComplaintAndSymptoms: 'ألم في المعدة',
      status: 'Pending',
      clinicalSummaryConsentGranted: true,
    }),
  ];

  it('with consent the rows show the patient name as the title, with the case id as secondary info', async () => {
    mockBackend({}, () => Promise.resolve(summary()), consentedList);
    renderMessages();

    // Both rows share the same patient — one cached summary serves both.
    const names = await screen.findAllByText('Ahmed Mahmoud');
    expect(names).toHaveLength(2);
    // The case id stays visible as secondary info on each row.
    // Case id and patient id are separate secondary items (no middle-dot string).
    expect(screen.getByText('الحالة c1')).toBeTruthy();
    expect(screen.getByText('الحالة c2')).toBeTruthy();
    expect(screen.getAllByText('معرّف المريض: 44444444')).toHaveLength(2);
    expect(mockApiFetch).toHaveBeenCalledWith(`/core/patients/${PATIENT_ID}/clinical-summary`);
  });

  it('when the summary is unavailable the rows fall back to the case short id', async () => {
    mockBackend({}, undefined, consentedList);
    renderMessages();

    await screen.findByText('أهلا دكتور');
    // Row titles are the case ids (the secondary line also carries the
    // case id, but as part of a longer string, so the exact text only
    // matches the titles).
    expect(screen.getAllByText('الحالة c1')).toHaveLength(1);
    expect(screen.getAllByText('الحالة c2')).toHaveLength(1);
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
  });

  it('without consent the rows do not call the summary endpoint and keep the case id as the title', async () => {
    mockBackend();
    renderMessages();

    await screen.findByText('أهلا دكتور');
    expect(screen.getAllByText('الحالة c1')).toHaveLength(1);
    expect(screen.queryByText('Ahmed Mahmoud')).toBeNull();
    expect(mockApiFetch.mock.calls.map(([p]) => p).filter((p) => p.includes('/clinical-summary'))).toHaveLength(0);
  });

  it('rows sharing a patient send ONE summary request and register no duplicate queries', async () => {
    const warn = vi.spyOn(console, 'warn').mockImplementation(() => {});
    const error = vi.spyOn(console, 'error').mockImplementation(() => {});
    mockBackend({}, () => Promise.resolve(summary()), consentedList);
    renderMessages();

    expect(await screen.findAllByText('Ahmed Mahmoud')).toHaveLength(2);
    const summaryCalls = mockApiFetch.mock.calls.filter(([p]) => p.includes('/clinical-summary'));
    expect(summaryCalls).toHaveLength(1);
    const logged = [...warn.mock.calls, ...error.mock.calls].flat().map(String).join(' ');
    expect(logged).not.toMatch(/Duplicate Queries/);
    warn.mockRestore();
    error.mockRestore();
  });

  it('does not ask for messages of a consultation that has no chat room yet (Pending)', async () => {
    mockBackend();
    renderMessages();

    // c2 is Pending: its row shows the complaint, with no messages request.
    expect(await screen.findByText('ألم في المعدة')).toBeTruthy();
    await screen.findByText('أهلا دكتور');
    const paths = mockApiFetch.mock.calls.map(([p]) => p);
    expect(paths.some((p) => p.includes('/c1/messages'))).toBe(true);
    expect(paths.some((p) => p.includes('/c2/messages'))).toBe(false);
  });
});
