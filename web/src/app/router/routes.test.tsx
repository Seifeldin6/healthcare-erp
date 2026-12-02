import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { render } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { queryClient } from '@/shared/api/queryClient';
import { AppProviders } from '@/app/providers/AppProviders';
import { routes } from './routes';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const pharmacistSession: Session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  expiresAt: Date.now() + 3600_000,
};

const patientSession: Session = {
  user: { id: 'patient-1', role: 'Patient', tenantId: null, patientId: 'patient-1' },
  accessToken: 'token',
  expiresAt: Date.now() + 3600_000,
};

const pharmacistEnt = {
  tenant: { id: 'tenant-1', name: 'Example Clinic' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [
    'consultation.dashboard.view',
    'consultation.case.view',
    'consultation.case.manage',
    'consultation.message.send',
  ],
};

// Staff-only console: a patient always gets EMPTY entitlements (no
// tenant) — and is denied everywhere, since the patient belongs to the
// Flutter app. These fixtures model "a patient token that somehow got
// in", e.g. a stale session.
const patientEnt = {
  tenant: null,
  planName: null,
  subscriptionStatus: null,
  modules: [],
  permissions: [],
};

// Dashboard fixture (Step 8): real numbers, placeholder stats null,
// no recent cases.
const dashboardResponse = {
  stats: {
    waiting: 3,
    inProgress: 2,
    awaitingPatient: null,
    completedToday: 1,
    rating: null,
    unreadMessages: 5,
    pendingEarnings: null,
  },
  recentCases: [],
  isAvailableForRequests: true,
};

function renderRouter(initialEntries: string[]) {
  const router = createMemoryRouter(routes, { initialEntries });
  return render(
    <AppProviders>
      <RouterProvider router={router} />
    </AppProviders>,
  );
}

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  queryClient.clear();
  vi.clearAllMocks();
});

describe('routes /login loader', () => {
  it('shows the login form when logged out', async () => {
    renderRouter(['/login']);
    expect(await screen.findByRole('button', { name: 'دخول' })).toBeTruthy();
  });

  it('bounces a logged-in user from /login to the console dashboard', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/pharmacists/me/dashboard')
        ? Promise.resolve(dashboardResponse)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/login']);
    // /app index is the real dashboard since Step 8.
    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expect(screen.getByText('قيد الانتظار')).toBeTruthy();
    expect(screen.queryByText(/هتكون جاهزة في الخطوة 8/)).toBeNull();
    expect(screen.queryByRole('button', { name: 'دخول' })).toBeNull();
  });

  it('bounces a logged-in patient from /login to /app — where the pharmacist-only dashboard denies them', async () => {
    mockApiFetch.mockResolvedValue(patientEnt);
    useAuthStore.getState().setSession(patientSession);
    renderRouter(['/login']);
    // Staff-only console: the loader bounces everyone to /app, and /app
    // is pharmacist-only — a patient lands on the in-shell denial, never
    // on a consultations list (the patient lives in the Flutter app).
    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'دخول' })).toBeNull();
  });
});

describe('routes /app', () => {
  it('redirects to /login when logged out', async () => {
    renderRouter(['/app']);
    expect(await screen.findByRole('button', { name: 'دخول' })).toBeTruthy();
  });

  it('shows the pharmacist all six nav entries', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    // The shell renders the sidebar twice (mobile Drawer with keepMounted
    // + desktop aside), so nav labels appear twice in jsdom — assert on
    // "at least one" rather than a single match.
    expect((await screen.findAllByText('التوفر')).length).toBeGreaterThan(0);
    expect(screen.getAllByText('الحالات').length).toBeGreaterThan(0);
    expect(screen.getAllByText('الرسائل').length).toBeGreaterThan(0);
    expect(screen.getAllByText('الأرباح').length).toBeGreaterThan(0);
    expect(screen.getAllByText('السجل').length).toBeGreaterThan(0);
    expect(screen.getAllByText('لوحة التحكم').length).toBeGreaterThan(0);
  });

  it('a patient opening /app gets the in-shell denial and sees no nav entries (staff-only console)', async () => {
    mockApiFetch.mockResolvedValue(patientEnt);
    useAuthStore.getState().setSession(patientSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryAllByText('الحالات')).toHaveLength(0);
    expect(screen.queryAllByText('التوفر')).toHaveLength(0);
    expect(screen.queryAllByText('لوحة التحكم')).toHaveLength(0);
  });

  it('a pharmacist opening /app sees the real dashboard (Step 8)', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/pharmacists/me/dashboard')
        ? Promise.resolve(dashboardResponse)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expect(screen.getByText('قيد الانتظار')).toBeTruthy();
    expect(screen.getByText('مؤشرات لسه مش متاحة')).toBeTruthy();
    expect(screen.queryByText(/هتكون جاهزة في الخطوة 8/)).toBeNull();
  });

  it('a pharmacist without the dashboard permission gets the denied message at /app', async () => {
    mockApiFetch.mockResolvedValue({
      ...pharmacistEnt,
      permissions: ['consultation.case.view', 'consultation.case.manage', 'consultation.message.send'],
    });
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryAllByText('لوحة التحكم')).toHaveLength(0);
  });

  it('a patient opening /app/consultations gets the unauthorized message (staff roles only)', async () => {
    mockApiFetch.mockResolvedValue(patientEnt);
    useAuthStore.getState().setSession(patientSession);
    renderRouter(['/app/consultations']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('مفيش استشارات بالحالة دي.')).toBeNull();
  });

  it('a patient opening /app/availability gets the unauthorized message', async () => {
    mockApiFetch.mockResolvedValue(patientEnt);
    useAuthStore.getState().setSession(patientSession);
    renderRouter(['/app/availability']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
  });

  it('a pharmacist opening /app/messages sees the empty inbox', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/messages']);

    expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
    expect(screen.getByText('اختر محادثة')).toBeTruthy();
  });

  it('a pharmacist opening /app/history sees the empty history', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/history']);

    expect(await screen.findByText('لا توجد استشارات مغلقة بعد')).toBeTruthy();
  });

  it('a pharmacist opening /app/earnings sees the honest not-computed note', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/earnings']);

    expect(await screen.findByText(/الباك اند لسه مش بيحسب الأرباح/)).toBeTruthy();
  });

  it('an expired subscription replaces the console with a notice', async () => {
    mockApiFetch.mockResolvedValue({
      ...pharmacistEnt,
      subscriptionStatus: 'expired',
      modules: [],
    });
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('الاشتراك منتهي')).toBeTruthy();
    expect(screen.getByText(/اشتراك Pro انتهى/)).toBeTruthy();
    expect(screen.queryByText('الحالات')).toBeNull();
  });

  it('an entitlements fetch failure shows an error screen with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(0, 'Network request failed.'));
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('تعذّر تحميل صلاحياتك.')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });

  it('an unknown path inside /app renders a 404 inside the shell', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/nope']);

    expect(await screen.findByText('404')).toBeTruthy();
    // The sidebar is still visible inside the shell.
    expect(screen.getAllByText('الحالات').length).toBeGreaterThan(0);
  });
});

describe('routes /app/availability (Step 4)', () => {
  const approvedProfile = {
    id: '55555555-5555-5555-5555-555555555555',
    userId: 'user-1',
    tenantId: 'tenant-1',
    syndicateLicenseNumber: 'PHARM-EG-2026-9876',
    issuingAuthority: null,
    licenseDocumentUrl: null,
    verificationStatus: 'Approved',
    specialization: 'HerbalAndComplementaryMedicine',
    bio: null,
    consultationFee: 150,
    isAvailableForRequests: true,
    verifiedAtUtc: '2026-10-17T09:00:00Z',
  };

  it('a pharmacist with a profile sees the availability toggle', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/pharmacists/me')
        ? Promise.resolve(approvedProfile)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/availability']);

    expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
    expect(screen.getByText(/ملف الصيدلي/)).toBeTruthy();
    expect(screen.queryByText(/هتكون جاهزة في الخطوة 4/)).toBeNull();
  });

  it('a pharmacist without a profile sees the create form (404 → create, not an error)', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/pharmacists/me')
        ? Promise.reject(new ApiError(404, 'Pharmacist profile not found.'))
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/availability']);

    expect(await screen.findByText('إنشاء ملف صيدلي')).toBeTruthy();
  });
});

describe('sidebar active state (dashboard is the index route)', () => {
  // NavLink marks the active link with aria-current="page". The shell
  // renders the sidebar twice (mobile Drawer + desktop aside), so every
  // entry has two links — assert on all of them.
  function expectActive(name: string) {
    const links = screen.getAllByRole('link', { name });
    expect(links.length).toBeGreaterThan(0);
    for (const link of links) expect(link.getAttribute('aria-current')).toBe('page');
  }

  function expectNotActive(name: string) {
    for (const link of screen.getAllByRole('link', { name })) {
      expect(link.getAttribute('aria-current')).toBeNull();
    }
  }

  it('on /app only the dashboard is active', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/pharmacists/me/dashboard')
        ? Promise.resolve(dashboardResponse)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expectActive('لوحة التحكم');
    expectNotActive('الحالات');
    expectNotActive('الرسائل');
    expectNotActive('السجل');
  });

  it('on /app/messages only messages is active — the dashboard must not look pressed', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/messages']);

    expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
    expectActive('الرسائل');
    expectNotActive('لوحة التحكم');
    expectNotActive('الحالات');
  });

  it('on /app/consultations only cases is active', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/consultations']);

    expect(await screen.findByText('مفيش استشارات بالحالة دي.')).toBeTruthy();
    expectActive('الحالات');
    expectNotActive('لوحة التحكم');
  });

  it('on /app/history only history is active', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/history']);

    expect(await screen.findByText('لا توجد استشارات مغلقة بعد')).toBeTruthy();
    expectActive('السجل');
    expectNotActive('لوحة التحكم');
  });

  it('on a case detail page cases stays active — the dashboard must not look pressed', async () => {
    const detailResponse = {
      consultation: {
        id: 'c1',
        patientId: '44444444-4444-4444-4444-444444444444',
        pharmacistProfileId: '55555555-5555-5555-5555-555555555555',
        tenantId: 'tenant-1',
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
    };
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/telepharmacy/consultations/c1')
        ? Promise.resolve(detailResponse)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/consultations/c1']);

    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
    expectActive('الحالات');
    expectNotActive('لوحة التحكم');
  });
});

describe('scroll to top on navigation (Availability clipping)', () => {
  // The Availability screenshot showed no page title and the first
  // cards cut in half under the sticky navbar: the page had been
  // opened from a scrolled page (Messages) and React Router kept the
  // old window scroll position. AppShell must reset it on every
  // navigation, so a fresh page always starts below the navbar.
  const approvedProfile = {
    id: '55555555-5555-5555-5555-555555555555',
    userId: 'user-1',
    tenantId: 'tenant-1',
    syndicateLicenseNumber: 'PHARM-EG-2026-9876',
    issuingAuthority: null,
    licenseDocumentUrl: null,
    verificationStatus: 'Approved',
    specialization: 'HerbalAndComplementaryMedicine',
    bio: null,
    consultationFee: 150,
    isAvailableForRequests: true,
    verifiedAtUtc: '2026-10-17T09:00:00Z',
  };

  it('navigating Messages -> Availability scrolls the window back to the top', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('/telepharmacy/pharmacists/me')) return Promise.resolve(approvedProfile);
      if (path.includes('/telepharmacy/consultations'))
        return Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
      return Promise.resolve(pharmacistEnt);
    });
    useAuthStore.getState().setSession(pharmacistSession);

    // Pretend the Messages page was scrolled down.
    Object.defineProperty(window, 'scrollY', { value: 300, configurable: true });
    const scrollTo = vi.spyOn(window, 'scrollTo').mockImplementation(() => {});
    try {
      renderRouter(['/app/messages']);
      expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
      // The shell scrolled to top on first mount too; clear that call
      // so the assertion below only covers the navigation.
      scrollTo.mockClear();

      const links = screen.getAllByRole('link', { name: 'التوفر' });
      // Two sidebars render (mobile Drawer + desktop aside); the last
      // link is the visible desktop one.
      await user.click(links[links.length - 1]!);

      expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
      expect(scrollTo).toHaveBeenCalledWith(0, 0);
    } finally {
      scrollTo.mockRestore();
      Object.defineProperty(window, 'scrollY', { value: 0, configurable: true });
    }
  });
});

describe('access pages', () => {
  it('/module-not-enabled renders the module page', async () => {
    renderRouter(['/module-not-enabled']);
    expect(await screen.findByText('الموديول ده مش مفعّل في خطتك')).toBeTruthy();
  });

  it('/unauthorized renders the unauthorized page', async () => {
    renderRouter(['/unauthorized']);
    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
  });
});
