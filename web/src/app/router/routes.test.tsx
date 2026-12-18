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
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const consultantSession: Session = {
  user: { id: 'user-2', role: 'Consultant', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const patientSession: Session = {
  user: { id: 'patient-1', role: 'Patient', tenantId: null, patientId: 'patient-1' },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const superadminSession: Session = {
  user: { id: 'super-1', role: 'SuperAdmin', tenantId: null, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

// SuperAdmin is platform-wide (tenant null, subscription unknown) — the
// backend issues no permission keys to the role, so the only gate on the
// admin pages is the role itself.
const superadminEnt = {
  userId: 'super-1',
  role: 'SuperAdmin',
  fullName: 'Super Admin',
  tenantId: null,
  modules: [],
};

const pharmacistEnt = {
  userId: 'user-1',
  role: 'Pharmacist',
  fullName: 'Pharmacist One',
  tenantId: 'tenant-1',
  tenantName: 'Example Clinic',
  modules: [{ name: 'Consultations', access: 'Enabled' }],
};

// Staff-only console: a patient always gets EMPTY entitlements (no
// tenant) — and is denied everywhere, since the patient belongs to the
// Flutter app. These fixtures model "a patient token that somehow got
// in", e.g. a stale session.
const patientEnt = {
  userId: 'patient-1',
  role: 'Patient',
  tenantId: null,
  modules: [],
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
      path === '/consultations'
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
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
      path === '/consultations'
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expect(screen.getByText('قيد الانتظار')).toBeTruthy();
    expect(screen.getByText('مؤشرات لسه مش متاحة')).toBeTruthy();
    expect(screen.queryByText(/هتكون جاهزة في الخطوة 8/)).toBeNull();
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
      path.includes('/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/messages']);

    expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
    expect(screen.getByText('اختر محادثة')).toBeTruthy();
  });

  it('a Consultant (SuperAdmin-provisioned) opening /app/messages sees the empty inbox', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(consultantSession);
    renderRouter(['/app/messages']);

    expect(await screen.findByText('لا توجد محادثات بعد')).toBeTruthy();
    expect(screen.getByText('اختر محادثة')).toBeTruthy();
  });

  it('a pharmacist opening /app/history sees the empty history', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/history']);

    expect(await screen.findByText('لا توجد استشارات مغلقة بعد')).toBeTruthy();
  });

  it('a pharmacist opening /app/earnings sees the real earnings ledger page', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultants/me/earnings'
        ? Promise.resolve({
            currency: 'EGP',
            pendingAmount: 0,
            availableAmount: 0,
            onPayoutHold: false,
            commissionPercent: null,
            minimumPayoutAmount: 0,
            nextPayoutRunAtUtc: '',
            entries: { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 },
          })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/earnings']);

    expect(await screen.findByText('رصيدك وحركات الحساب والكشوف الأسبوعية كما سجلتها المنصة.')).toBeTruthy();
    expect(screen.queryByText(/الباك اند لسه مش بيحسب الأرباح/)).toBeNull();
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
      path.includes('/consultations/consultants/me')
        ? Promise.resolve(approvedProfile)
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/availability']);

    expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
    expect(screen.getByText(/ملف الاستشاري\/صيدلي/)).toBeTruthy();
    expect(screen.queryByText(/هتكون جاهزة في الخطوة 4/)).toBeNull();
  });

  it('a pharmacist without a profile sees the create form (404 → create, not an error)', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/consultations/consultants/me')
        ? Promise.reject(new ApiError(404, 'Pharmacist profile not found.'))
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/availability']);

    expect(await screen.findByText('إنشاء ملف استشاري/صيدلي')).toBeTruthy();
  });
});

describe('sidebar active state (dashboard is the index route)', () => {
  // NavLink marks the active link with aria-current="page". The shell
  // renders the sidebar twice (mobile Drawer + desktop aside), so every
  // entry has two links — assert on all of them.
  function expectActive(name: string) {
    const links = screen.getAllByRole('link', { name, hidden: true });
    expect(links.length).toBeGreaterThan(0);
    for (const link of links) expect(link.getAttribute('aria-current')).toBe('page');
  }

  function expectNotActive(name: string) {
    for (const link of screen.getAllByRole('link', { name, hidden: true })) {
      expect(link.getAttribute('aria-current')).toBeNull();
    }
  }

  it('on /app only the dashboard is active', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations'
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 })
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
      path.includes('/consultations')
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
      path.includes('/consultations')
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
      path.includes('/consultations')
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
        consultantProfileId: '55555555-5555-5555-5555-555555555555',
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
      path.includes('/consultations/c1')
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
      if (path.includes('/consultations/consultants/me')) return Promise.resolve(approvedProfile);
      if (path.includes('/consultations'))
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

      const links = screen.getAllByRole('link', { name: 'التوفر', hidden: true });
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

describe('routes /app/admin/add-consultant (SuperAdmin-only provisioning)', () => {
  it('a SuperAdmin sees the nav entry and the add-consultant form', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/add-consultant']);

    expect(await screen.findByRole('button', { name: 'إنشاء الاستشاري/صيدلي' })).toBeTruthy();
    expect(screen.getByLabelText(/الاسم بالكامل/)).toBeTruthy();
    // The sidebar link (the page title is the same text, so assert the link).
    expect(screen.getAllByRole('link', { name: 'إضافة استشاري/صيدلي', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });

  it('a SuperAdmin does not see the consultant-only entries', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/add-consultant']);

    await screen.findByRole('button', { name: 'إنشاء الاستشاري/صيدلي' });
    expect(screen.getAllByRole('link', { name: 'إضافة استشاري/صيدلي', hidden: true }).length).toBeGreaterThan(0);
    // The second (and only other) admin entry: the consultants' subscriptions.
    // Role queries see only the desktop sidebar (the closed mobile drawer is
    // aria-hidden), so exactly one 'اشتراكات الاستشاريين' link proves a single entry.
    expect(screen.getAllByRole('link', { name: 'اشتراكات الاستشاريين', hidden: true })).toHaveLength(1);
    expect(screen.queryAllByRole('link', { name: 'التوفر', hidden: true })).toHaveLength(0);
    // The home entry is no longer consultant-only (§19): every
    // console role sees it, SuperAdmin's home being the admin dashboard.
    expect(screen.getAllByRole('link', { name: 'لوحة التحكم', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.queryAllByRole('link', { name: 'الحالات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الرسائل', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الأرباح', hidden: true })).toHaveLength(0);
    // Role-dependent console title: "Admin Unit" (Navbar + both Sidebars),
    // never the consultant console name.
    expect(screen.getAllByText('وحدة الأدمن')).toHaveLength(3);
    expect(screen.queryByText('وحدة الاستشاري/صيدلي')).toBeNull();
  });

  it('a SuperAdmin opening /app/admin/history sees the added consultants', async () => {
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/core/me') return Promise.resolve(superadminEnt);
      if (path === '/admin/consultants') {
        return Promise.resolve({
          items: [
            {
              id: '77777777-7777-7777-7777-777777777777',
              userId: '88888888-8888-8888-8888-888888888888',
              tenantId: null,
              syndicateLicenseNumber: 'LIC-2026-009',
              issuingAuthority: null,
              licenseDocumentUrl: null,
              verificationStatus: 'Approved',
              specialization: 'Cardiology',
              subscriptionStatus: 'Active',
              subscriptionExpiresAtUtc: null,
              bio: null,
              consultationFee: 200,
              isAvailableForRequests: true,
              verifiedAtUtc: '2026-12-08T20:00:00Z',
              fullName: 'Dr. Added Consultant',
            },
          ],
          totalCount: 1,
          pageNumber: 1,
          pageSize: 20,
          totalPages: 1,
        });
      }
      return Promise.resolve(superadminEnt);
    });
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/history']);

    // The page title and the sidebar entry now share the same label, so scope
    // the title query to the heading role (the sidebar links are not headings).
    expect(await screen.findByRole('heading', { name: 'اشتراكات الاستشاريين' })).toBeTruthy();
    expect(await screen.findByText('Dr. Added Consultant')).toBeTruthy();
    expect(screen.getByText('LIC-2026-009')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });

  it('a pharmacist opening /app/admin/history gets the in-shell denial', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/admin/history']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('اشتراكات الاستشاريين')).toBeNull();
  });

  it('a pharmacist sees the combined-form console title, never the admin title', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect((await screen.findAllByText('وحدة الاستشاري/صيدلي')).length).toBe(3);
    expect(screen.queryByText('وحدة الأدمن')).toBeNull();
  });

  it('a pharmacist opening the route gets the in-shell denial and never sees the nav entry', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/admin/add-consultant']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'إنشاء الاستشاري/صيدلي' })).toBeNull();
    expect(screen.queryAllByRole('link', { name: 'إضافة استشاري/صيدلي', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByText('إضافة استشاري/صيدلي')).toHaveLength(0);
  });

  it('a patient opening the route gets the in-shell denial', async () => {
    mockApiFetch.mockResolvedValue(patientEnt);
    useAuthStore.getState().setSession(patientSession);
    renderRouter(['/app/admin/add-consultant']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'إنشاء الاستشاري/صيدلي' })).toBeNull();
  });
});

describe('routes /register (removed — P0-9, repo backend 679a664)', () => {
  // Self-registration is gone from the new backend; /register is NOT a
  // route anymore, so it renders the same 404 as any unknown path.
  it('is no longer a registered route: logged out it renders the 404, not the sign-up wizard', async () => {
    renderRouter(['/register']);
    expect(await screen.findByText('404')).toBeTruthy();
    expect(screen.queryByLabelText('الاسم بالكامل')).toBeNull();
  });

  it('a logged-in user opening /register also gets the 404 (no bounce)', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/register']);
    expect(await screen.findByText('404')).toBeTruthy();
    expect(screen.queryByLabelText('الاسم بالكامل')).toBeNull();
  });

  it('the login page has no link to the sign-up page', async () => {
    renderRouter(['/login']);
    expect(await screen.findByRole('button', { name: 'دخول' })).toBeTruthy();
    expect(screen.queryByRole('link', { name: 'إنشاء حساب استشاري/صيدلي', hidden: true })).toBeNull();
  });
});

describe('routes /app/admin/* (remaining admin pages, 2026-12-09)', () => {
  const tenantAdminSession: Session = {
    user: { id: 'ta-1', role: 'TenantAdmin', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const doctorSession: Session = {
    user: { id: 'd-1', role: 'Doctor', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const tenantAdminEnt = {
    userId: 'staff-1',
    role: 'TenantAdmin',
    fullName: 'Staff Member',
    tenantId: 'tenant-1',
    tenantName: 'Example Clinic',
    modules: [
      { name: 'Consultations', access: 'Enabled' },
      { name: 'HospitalBookings', access: 'Enabled' },
      { name: 'Inpatient', access: 'Enabled' },
    ],
  };

  const emptyPage = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 };

  const zeroDashboard = {
    tenants: { total: 0, active: 0, pending: 0, suspended: 0, expired: 0, expiringWithin30Days: 0 },
    consultants: { total: 0, active: 0, pending: 0, suspended: 0, expired: 0, expiringWithin30Days: 0 },
    activeUsers: {
      totalActive: 0,
      superAdmins: 0,
      tenantAdmins: 0,
      doctors: 0,
      receptionists: 0,
      nurses: 0,
      consultants: 0,
      patients: 0,
    },
    generatedAtUtc: '2026-12-09T02:00:00Z',
  };

  function mockAdminApi(path: string) {
    if (path === '/admin/dashboard') return Promise.resolve(zeroDashboard);
    if (
      path === '/admin/superadmins' ||
      path === '/admin/tenants' ||
      path === '/admin/payments' ||
      path === '/tenant/staff' ||
      path === '/consultations/payments'
    )
      return Promise.resolve(emptyPage);
    return Promise.resolve(superadminEnt);
  }

  it('a SuperAdmin sees the new admin nav entries', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/dashboard']);

    expect(await screen.findByRole('heading', { name: 'لوحة تحكم الأدمن' })).toBeTruthy();
    expect(screen.getAllByRole('link', { name: 'السوبر أدمنز', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'المؤسسات', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'المستخدمون', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'مدفوعات الأدمن', hidden: true }).length).toBeGreaterThan(0);
    // The consultant entries stay hidden for SuperAdmin.
    expect(screen.queryAllByRole('link', { name: 'الحالات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الرسائل', hidden: true })).toHaveLength(0);
  });

  it('a SuperAdmin opening /app/admin/dashboard sees the three groups', async () => {
    mockApiFetch.mockImplementation(mockAdminApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/dashboard']);

    expect(await screen.findByRole('heading', { name: 'لوحة تحكم الأدمن' })).toBeTruthy();
    expect(await screen.findByText('المستخدمون النشطون')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });

  it('a SuperAdmin opening /app/admin/superadmins sees the empty list', async () => {
    mockApiFetch.mockImplementation(mockAdminApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/superadmins']);

    expect(await screen.findByRole('heading', { name: 'السوبر أدمنز' })).toBeTruthy();
    expect(await screen.findByText('لسه مفيش سوبر أدمنز')).toBeTruthy();
  });

  it('a SuperAdmin opening /app/admin/tenants sees the empty list', async () => {
    mockApiFetch.mockImplementation(mockAdminApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/tenants']);

    expect(await screen.findByRole('heading', { name: 'المؤسسات' })).toBeTruthy();
    expect(await screen.findByText('لسه مفيش مؤسسات')).toBeTruthy();
  });

  it('a SuperAdmin opening /app/admin/users sees the create button and the no-user-list notice', async () => {
    mockApiFetch.mockImplementation(mockAdminApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/users']);

    expect(await screen.findByRole('heading', { name: 'المستخدمون' })).toBeTruthy();
    expect(await screen.findByText('لا يمكن عرض موظفي المؤسسات هنا')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });

  it('a SuperAdmin opening /app/admin/payments sees the empty queue', async () => {
    mockApiFetch.mockImplementation(mockAdminApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/payments']);

    expect(await screen.findByRole('heading', { name: 'مدفوعات الأدمن' })).toBeTruthy();
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
  });

  it('a pharmacist opening /app/admin/dashboard gets the in-shell denial', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/admin/dashboard']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('لوحة تحكم الأدمن')).toBeNull();
  });

  it('a TenantAdmin opening /app/tenant/staff sees the empty staff list', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/tenant/staff' ? Promise.resolve(emptyPage) : Promise.resolve(tenantAdminEnt),
    );
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/tenant/staff']);

    expect(await screen.findByRole('heading', { name: 'موظفي المؤسسة' })).toBeTruthy();
    expect(await screen.findByText('لسه مفيش موظفين')).toBeTruthy();
  });

  it('a SuperAdmin opening /app/tenant/staff gets the in-shell denial (TenantAdmin-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/tenant/staff']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('موظفي المؤسسة')).toBeNull();
  });

  it('a consultant opening /app/payments sees the empty payments list', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/payments' ? Promise.resolve(emptyPage) : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(consultantSession);
    renderRouter(['/app/payments']);

    expect(await screen.findByRole('heading', { name: 'مدفوعاتي' })).toBeTruthy();
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
  });

  it('a TenantAdmin opening /app/tenant/payments sees the empty payments list', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/tenant/payments' ? Promise.resolve(emptyPage) : Promise.resolve(tenantAdminEnt),
    );
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/tenant/payments']);

    expect(await screen.findByRole('heading', { name: 'مدفوعات المؤسسة' })).toBeTruthy();
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
    // The tenant nav entries are visible for TenantAdmin.
    expect(screen.getAllByRole('link', { name: 'إعدادات المؤسسة', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a SuperAdmin opening /app/tenant/payments gets the in-shell denial (TenantAdmin-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/tenant/payments']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('مدفوعات المؤسسة')).toBeNull();
  });

  it('a TenantAdmin opening /app/tenant/settings sees the settings page', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/hospital-bookings/hospitals' ? Promise.resolve(emptyPage) : Promise.resolve(tenantAdminEnt),
    );
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/tenant/settings']);

    expect(await screen.findByRole('heading', { name: 'إعدادات المؤسسة' })).toBeTruthy();
    expect(await screen.findByText('لا توجد مراكز مستشفى بعد')).toBeTruthy();
  });

  it('a SuperAdmin opening /app/tenant/settings gets the in-shell denial (TenantAdmin-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/tenant/settings']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('إعدادات المؤسسة')).toBeNull();
  });

  it('a pharmacist opening /app/herbs sees the empty herbs list', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/herbs' ? Promise.resolve(emptyPage) : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/herbs']);

    expect(await screen.findByRole('heading', { name: 'الأعشاب' })).toBeTruthy();
    expect(await screen.findByText('لا توجد أعشاب مطابقة')).toBeTruthy();
  });

  it('a Doctor opening /app/herbs gets the in-shell denial (consultant-only)', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/herbs']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الأعشاب')).toBeNull();
  });

  it('a TenantAdmin opening /app/herbs gets the in-shell denial (ClinicalStaff-only)', async () => {
    mockApiFetch.mockResolvedValue(tenantAdminEnt);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/herbs']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الأعشاب')).toBeNull();
  });

  it('a SuperAdmin opening /app/herbs gets the in-shell denial (ClinicalStaff-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/herbs']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الأعشاب')).toBeNull();
  });

  it('a TenantAdmin sees his own console title "وحدة المؤسسة", never the consultant or admin title', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/tenant/staff' ? Promise.resolve(emptyPage) : Promise.resolve(tenantAdminEnt),
    );
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/tenant/staff']);

    expect(await screen.findByRole('heading', { name: 'موظفي المؤسسة' })).toBeTruthy();
    // Mobile-drawer Sidebar + desktop Sidebar + Navbar (the drawer
    // stays mounted via keepMounted).
    expect(screen.getAllByText('وحدة المؤسسة')).toHaveLength(3);
    expect(screen.queryByText('وحدة الاستشاري/صيدلي')).toBeNull();
    expect(screen.queryByText('وحدة الأدمن')).toBeNull();
  });

  it('a TenantAdmin never sees the consultation nav entries (backend 403s him there)', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/tenant/staff' ? Promise.resolve(emptyPage) : Promise.resolve(tenantAdminEnt),
    );
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/tenant/staff']);

    expect(await screen.findByRole('heading', { name: 'موظفي المؤسسة' })).toBeTruthy();
    expect(screen.queryAllByRole('link', { name: 'الحالات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الرسائل', hidden: true })).toHaveLength(0);
    // "الأرباح" is also the hospital-bookings revenue label, so check the consultant earnings route itself.
    expect(
      screen.queryAllByRole('link', { hidden: true }).filter((l) => l.getAttribute('href') === '/app/earnings'),
    ).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'السجل', hidden: true })).toHaveLength(0);
    // His own tenant entries are still there.
    expect(screen.getAllByRole('link', { name: 'موظفي المؤسسة', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'مدفوعات المؤسسة', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'إعدادات المؤسسة', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a TenantAdmin opening /app/consultations gets the in-shell denial (no consultation access)', async () => {
    mockApiFetch.mockResolvedValue(tenantAdminEnt);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/consultations']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الحالات')).toBeNull();
  });

  it('a Doctor opening /app/messages gets the in-shell denial (consultant-only)', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/messages']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الرسائل')).toBeNull();
  });

  it('a Doctor has NO consultation entries at all — opening /app/consultations gets the in-shell denial', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/consultations']);

    // The cases list 404s CONSULTANT_NOT_FOUND for the profile-less
    // seeded doctor (and detail pages 403), so the entry is gone from
    // his sidebar entirely — no view-only cases any more.
    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryAllByRole('link', { name: 'الحالات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الرسائل', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الأرباح', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'السجل', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الأعشاب', hidden: true })).toHaveLength(0);
    // A Doctor is not a TenantAdmin: he gets his own doctor console title.
    expect(screen.getAllByText('وحدة الطبيب')).toHaveLength(3);
  });

  it('a Consultant opening /app/consultations keeps the cases list (consultant-only access)', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path.includes('/consultations')
        ? Promise.resolve({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 })
        : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(consultantSession);
    renderRouter(['/app/consultations']);

    expect(await screen.findByText('مفيش استشارات بالحالة دي.')).toBeTruthy();
    expect(screen.getAllByRole('link', { name: 'الحالات', hidden: true }).length).toBeGreaterThan(0);
  });
});

describe('routes /app/hospital-bookings/* (HospitalBookings module, §19)', () => {
  const tenantAdminSession: Session = {
    user: { id: 'ta-1', role: 'TenantAdmin', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const doctorSession: Session = {
    user: { id: 'd-1', role: 'Doctor', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const receptionSession: Session = {
    user: { id: 'r-1', role: 'Reception', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const nurseSession: Session = {
    user: { id: 'n-1', role: 'Nurse', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const staffEnt = {
    userId: 'staff-1',
    role: 'TenantAdmin',
    fullName: 'Staff Member',
    tenantId: 'tenant-1',
    tenantName: 'Example Clinic',
    modules: [
      { name: 'Consultations', access: 'Enabled' },
      { name: 'HospitalBookings', access: 'Enabled' },
      { name: 'Inpatient', access: 'Enabled' },
    ],
  };

  const emptyPage = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 };

  const zeroAnalytics = {
    fromUtc: null,
    toUtc: null,
    totalBookings: 0,
    onlineBookingsCount: 0,
    walkInBookingsCount: 0,
    completedVisitsCount: 0,
    cancelledCount: 0,
    noShowCount: 0,
    totalPaidRevenue: 0,
    bySpecialty: [],
    byDiagnosis: [],
    byStatus: [],
    dailyTrends: [],
  };

  function mockHbApi(path: string) {
    if (
      path === '/hospital-bookings/hospitals' ||
      path === '/hospital-bookings/bookings' ||
      path === '/hospital-bookings/schedules/slots' ||
      path === '/hospital-bookings/reports/visits' ||
      path === '/tenant/staff' ||
      (path.startsWith('/hospital-bookings/patients/') && path.endsWith('/visits'))
    )
      return Promise.resolve(emptyPage);
    if (path === '/hospital-bookings/analytics/research') return Promise.resolve(zeroAnalytics);
    return Promise.resolve(staffEnt);
  }

  it('a TenantAdmin opening /app/hospital-bookings/hospitals sees the hospitals page but NO create button', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/hospital-bookings/hospitals']);

    expect(await screen.findByRole('heading', { name: 'المستشفيات والمراكز' })).toBeTruthy();
    expect(await screen.findByText('لا توجد مستشفيات بعد')).toBeTruthy();
    // Hospital creation is SuperAdmin-only (decision 2026-12-09):
    // the TenantAdmin manages hospitals but cannot add one — no
    // create button, so the create dialog is unreachable for him.
    expect(screen.queryByRole('button', { name: 'إضافة مستشفى' })).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/hospitals sees the page and can create a hospital for a tenant', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { method?: string; body?: unknown }) => {
      if (path === '/admin/tenants')
        return Promise.resolve({
          items: [{ id: 'tenant-1', name: 'Example Clinic' }],
          totalCount: 1,
          pageNumber: 1,
          pageSize: 50,
          totalPages: 1,
        });
      if (options?.method === 'POST')
        return Promise.resolve({
          id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
          tenantId: 'tenant-1',
          name: 'Tenant Hospital',
          centerType: 'Hospital',
          address: null,
          phone: null,
          allowReceptionRescheduleOrSwap: false,
          isActive: true,
          departments: [],
        });
      return mockHbApi(path);
    });
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/hospitals']);

    expect(await screen.findByRole('heading', { name: 'المستشفيات والمراكز' })).toBeTruthy();
    expect(await screen.findByText('لا توجد مستشفيات بعد')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();

    // The create button is SuperAdmin-only — and the dialog lets him
    // pick the tenant the hospital belongs to.
    await user.click(screen.getByRole('button', { name: 'إضافة مستشفى' }));
    await user.type(screen.getByRole('textbox', { name: 'اسم المستشفى' }), 'Tenant Hospital');
    await user.click(screen.getByRole('combobox', { name: 'المؤسسة' }));
    await user.click(screen.getByRole('option', { name: 'Example Clinic' }));
    await user.click(screen.getByRole('button', { name: 'حفظ' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({ name: 'Tenant Hospital', tenantId: 'tenant-1' }),
      }),
    );
    expect(await screen.findByText('تمت إضافة المستشفى Tenant Hospital.')).toBeTruthy();
  });

  it('a SuperAdmin opening /app/hospital-bookings/slots gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/slots']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('مواعيد الأطباء')).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/bookings gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الحجوزات')).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/bookings/:id gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/bookings/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByRole('link', { name: 'رجوع للحجوزات', hidden: true })).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/patient-visits gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/patient-visits']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('زيارات مريض')).toBeNull();
    expect(screen.queryAllByRole('link', { name: 'سجل المرضى', hidden: true })).toHaveLength(0);
  });

  it('a SuperAdmin opening /app/hospital-bookings/reports gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/reports']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('تقارير الزيارات')).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/analytics gets the in-shell denial (no HB access at all)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/analytics']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('تحليلات بحثية')).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/bookings/:id/visit gets the in-shell denial (HospitalDoctor-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/bookings/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/visit']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('إتمام الزيارة')).toBeNull();
  });

  it('a SuperAdmin opening /app/hospital-bookings/doctor-history gets the in-shell denial (Doctor-only)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/hospital-bookings/doctor-history']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('سجل الدكتور')).toBeNull();
  });

  it('a SuperAdmin sees exactly one HospitalBookings entry — المستشفيات (he provisions hospitals; every other HB page stays closed to him)', async () => {
    mockApiFetch.mockResolvedValue(superadminEnt);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app/admin/dashboard']);

    expect(await screen.findByRole('heading', { name: 'لوحة تحكم الأدمن' })).toBeTruthy();
    // The HB section caption renders (one visible entry in it).
    expect(screen.getAllByText('حجز المستشفيات').length).toBeGreaterThan(0);
    // Role queries see only the desktop sidebar (the closed mobile
    // drawer is aria-hidden), so exactly one Hospitals link proves a
    // single HB entry.
    expect(screen.getAllByRole('link', { name: 'المستشفيات', hidden: true })).toHaveLength(1);
    expect(screen.queryAllByRole('link', { name: 'المواعيد', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الحجوزات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'سجل المرضى', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'التقارير', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'التحليلات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'سجل الدكتور', hidden: true })).toHaveLength(0);
  });

  it('a pharmacist opening /app/hospital-bookings/hospitals gets the in-shell denial (HospitalAdmin-only)', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/hospital-bookings/hospitals']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('المستشفيات والمراكز')).toBeNull();
  });

  it('a Doctor opening /app/hospital-bookings/bookings sees his bookings (forced to self)', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    // §20.1: the Doctor's bookings header is personal now
    // ("حجوزاتي" with no bookings yet — his name comes from his rows).
    expect(await screen.findByRole('heading', { name: 'حجوزاتي' })).toBeTruthy();
    expect(await screen.findByText('مفيش حجوزات بالفلاتر دي.')).toBeTruthy();
    // The Doctor has no hospital/doctor filter at all (decision
    // 2026-12-09, "الفلاتر تبقي منطقيه ومش لزمن كتير"): his bookings
    // are forced to self and pinned to his hospital by the query.
    expect(screen.queryByTestId('bookings-filter-doctor')).toBeNull();
    expect(screen.queryByTestId('bookings-filter-hospital')).toBeNull();
  });

  it('a Reception opening /app/hospital-bookings/bookings sees the bookings page', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    expect(await screen.findByRole('heading', { name: 'الحجوزات' })).toBeTruthy();
  });

  it('a pharmacist opening /app/hospital-bookings/bookings gets the in-shell denial', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الحجوزات')).toBeNull();
  });

  it('a Reception opening /app/hospital-bookings/slots sees the slots page (no create button; delete allowed) and the المواعيد sidebar entry', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/slots']);

    // Adel, 2026-12-09: Reception sees the doctors' slots (free and
    // taken) so she can book walk-ins into free ones — no create
    // button, but delete is allowed (SlotsPage.test covers the delete
    // action itself; this mock returns no rows).
    expect(await screen.findByRole('heading', { name: 'مواعيد الأطباء' })).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
    expect(screen.queryByRole('button', { name: 'إضافة موعد' })).toBeNull();
    expect(screen.getAllByRole('link', { name: 'المواعيد', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Reception opening /app/hospital-bookings/reports gets the in-shell denial (reports is TenantAdmin + Nurse only)', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/reports']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('تقارير الزيارات')).toBeNull();
  });

  it('a Reception opening /app/hospital-bookings/patient-visits gets the in-shell denial (patient record is Doctor + Nurse only)', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/patient-visits']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    // The "سجل المرضى" label is shared with the patient registry entry, so check this route's link.
    expect(
      screen
        .queryAllByRole('link', { hidden: true })
        .filter((l) => l.getAttribute('href') === '/app/hospital-bookings/patient-visits'),
    ).toHaveLength(0);
  });

  it('a Nurse opening /app/hospital-bookings/patient-visits sees the patient record page', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(nurseSession);
    renderRouter(['/app/hospital-bookings/patient-visits']);

    expect(await screen.findByRole('heading', { name: 'زيارات مريض' })).toBeTruthy();
    expect(await screen.findByText('أدخل معرّف المريض (معرّف ملف المريض) لعرض زياراته.')).toBeTruthy();
    expect(screen.getAllByRole('link', { name: 'سجل المرضى', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Doctor opening /app/hospital-bookings/patient-visits sees his own patient record (client-side Doctor scoping)', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/patient-visits']);

    // The Doctor picks from his own patients only — no free-text
    // patient ID — and sees only his own visits (PatientVisitsPage
    // filters on doctorUserId before render).
    expect(await screen.findByRole('heading', { name: 'زيارات مريض' })).toBeTruthy();
    expect(screen.getByText('أنت تشاهد مرضاك وزياراتهم معك فقط.')).toBeTruthy();
    expect(screen.queryByLabelText('معرّف المريض')).toBeNull();
    expect(screen.getAllByRole('link', { name: 'سجل المرضى', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Doctor opening /app/hospital-bookings/reports gets the in-shell denial (reports is TenantAdmin + Nurse only)', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/reports']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('تقارير الزيارات')).toBeNull();
  });

  it('a Nurse opening /app/hospital-bookings/reports sees the reports page', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(nurseSession);
    renderRouter(['/app/hospital-bookings/reports']);

    expect(await screen.findByRole('heading', { name: 'تقارير الزيارات' })).toBeTruthy();
    expect(await screen.findByText('لا توجد نتائج')).toBeTruthy();
  });

  it('a Nurse opening /app/hospital-bookings/bookings gets the in-shell denial (no bookings access)', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(nurseSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('الحجوزات')).toBeNull();
  });

  it('a Doctor opening /app/hospital-bookings/analytics gets the in-shell denial (analytics is TenantAdmin only)', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/analytics']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('تحليلات بحثية')).toBeNull();
  });

  it('a TenantAdmin opening /app/hospital-bookings/analytics sees the analytics page', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/hospital-bookings/analytics']);

    expect(await screen.findByRole('heading', { name: 'تحليلات بحثية' })).toBeTruthy();
    // The mocked research response is empty: the page renders its empty tables (not the denial).
    expect((await screen.findAllByText('لا توجد بيانات')).length).toBeGreaterThan(0);
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });

  it('a Reception opening /app/hospital-bookings/bookings/:id/visit gets the in-shell denial (HospitalDoctor-only)', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/bookings/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/visit']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('إتمام الزيارة')).toBeNull();
  });

  it('a TenantAdmin sees the "حجز المستشفيات" sidebar section with its entries', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app/hospital-bookings/hospitals']);

    expect(await screen.findByRole('heading', { name: 'المستشفيات والمراكز' })).toBeTruthy();
    expect(screen.getAllByText('حجز المستشفيات').length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'المستشفيات', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'المواعيد', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'الحجوزات', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'سجل المرضى', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'التقارير', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'التحليلات', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Doctor sees his HB entries but not the hospitals entry (HospitalAdmin-only), reports (TenantAdmin + Nurse only) or analytics (TenantAdmin only)', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    // §20.1: personal Doctor header ("حجوزاتي" — no bookings yet).
    expect(await screen.findByRole('heading', { name: 'حجوزاتي' })).toBeTruthy();
    expect(screen.getAllByText('حجز المستشفيات').length).toBeGreaterThan(0);
    expect(screen.getAllByRole('link', { name: 'الحجوزات', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.queryAllByRole('link', { name: 'المستشفيات', hidden: true })).toHaveLength(0);
    // The Doctor keeps the patient record (client-side scoping in
    // PatientVisitsPage) but has no reports or analytics entry.
    expect(screen.getAllByRole('link', { name: 'سجل المرضى', hidden: true }).length).toBeGreaterThan(0);
    expect(screen.queryAllByRole('link', { name: 'التقارير', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'التحليلات', hidden: true })).toHaveLength(0);
  });

  it('a Doctor opening /app/hospital-bookings/doctor-history sees his own history', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/doctor-history']);

    expect(await screen.findByRole('heading', { name: 'سجل الدكتور' })).toBeTruthy();
    expect(await screen.findByText('لا يوجد عمل مغلق بعد')).toBeTruthy();
  });

  it('a Doctor sees the "سجل الدكتور" sidebar entry', async () => {
    mockApiFetch.mockImplementation(mockHbApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app/hospital-bookings/bookings']);

    // §20.1: personal Doctor header ("حجوزاتي" — no bookings yet).
    expect(await screen.findByRole('heading', { name: 'حجوزاتي' })).toBeTruthy();
    expect(screen.getAllByRole('link', { name: 'سجل الدكتور', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a pharmacist opening /app/hospital-bookings/doctor-history gets the in-shell denial (Doctor-only)', async () => {
    mockApiFetch.mockResolvedValue(pharmacistEnt);
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app/hospital-bookings/doctor-history']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('سجل الدكتور')).toBeNull();
  });

  it('a Reception opening /app/hospital-bookings/doctor-history gets the in-shell denial and has no sidebar entry', async () => {
    mockApiFetch.mockResolvedValue(staffEnt);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app/hospital-bookings/doctor-history']);

    expect(await screen.findByText('مفيش صلاحية للصفحة دي')).toBeTruthy();
    expect(screen.queryByText('سجل الدكتور')).toBeNull();
  });

  it('a pharmacist sees no HospitalBookings section at all', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations' ? Promise.resolve(emptyPage) : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expect(screen.queryAllByText('حجز المستشفيات')).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'الحجوزات', hidden: true })).toHaveLength(0);
    expect(screen.queryAllByRole('link', { name: 'سجل المرضى', hidden: true })).toHaveLength(0);
  });
});

describe('routes /app index per-role dashboards (§19, decision 2026-12-09)', () => {
  const tenantAdminSession: Session = {
    user: { id: 'ta-1', role: 'TenantAdmin', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const doctorSession: Session = {
    user: { id: 'd-1', role: 'Doctor', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const receptionSession: Session = {
    user: { id: 'r-1', role: 'Reception', tenantId: 'tenant-1', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };

  const staffEnt = {
    userId: 'staff-1',
    role: 'TenantAdmin',
    fullName: 'Staff Member',
    tenantId: 'tenant-1',
    tenantName: 'Example Clinic',
    modules: [
      { name: 'Consultations', access: 'Enabled' },
      { name: 'HospitalBookings', access: 'Enabled' },
      { name: 'Inpatient', access: 'Enabled' },
    ],
  };

  const emptyPage = { items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 };

  const zeroDashboard = {
    tenants: { total: 0, active: 0, pending: 0, suspended: 0, expired: 0, expiringWithin30Days: 0 },
    consultants: { total: 0, active: 0, pending: 0, suspended: 0, expired: 0, expiringWithin30Days: 0 },
    activeUsers: {
      totalActive: 0,
      superAdmins: 0,
      tenantAdmins: 0,
      doctors: 0,
      receptionists: 0,
      nurses: 0,
      consultants: 0,
      patients: 0,
    },
    generatedAtUtc: '2026-12-09T02:00:00Z',
  };

  function mockHomeApi(path: string) {
    if (
      path === '/hospital-bookings/hospitals' ||
      path === '/hospital-bookings/bookings' ||
      path === '/hospital-bookings/schedules/slots' ||
      path === '/hospital-bookings/reports/visits' ||
      path === '/consultations' ||
      path === '/tenant/staff' ||
      path === '/tenant/payments'
    )
      return Promise.resolve(emptyPage);
    if (path === '/admin/dashboard') return Promise.resolve(zeroDashboard);
    return Promise.resolve(staffEnt);
  }

  // The dashboard pages render their hospitalBookings.dashboards.*
  // locale values (landed 2026-12-09) — assert on the resolved
  // Arabic strings.
  it('a TenantAdmin landing on /app sees his tenant dashboard', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(tenantAdminSession);
    renderRouter(['/app']);

    expect(await screen.findByText('لا توجد مستشفيات مرتبطة بمؤسستك بعد.')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
    expect(screen.getAllByRole('link', { name: 'لوحة التحكم', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Doctor landing on /app sees his doctor dashboard', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app']);

    expect(await screen.findByText('لا توجد حجوزات لك اليوم.')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
    expect(screen.getAllByRole('link', { name: 'لوحة التحكم', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Reception landing on /app sees her reception dashboard', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app']);

    expect(await screen.findByText('لا توجد حجوزات اليوم.')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
    expect(screen.getAllByRole('link', { name: 'لوحة التحكم', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a Doctor sees his own console title "وحدة الطبيب", never the consultant title', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(doctorSession);
    renderRouter(['/app']);

    expect(await screen.findByText('لا توجد حجوزات لك اليوم.')).toBeTruthy();
    // Mobile-drawer Sidebar + desktop Sidebar + Navbar (the drawer
    // stays mounted via keepMounted).
    expect(screen.getAllByText('وحدة الطبيب')).toHaveLength(3);
    expect(screen.queryByText('وحدة الاستشاري/صيدلي')).toBeNull();
    expect(screen.queryByText('وحدة الأدمن')).toBeNull();
    expect(screen.queryByText('وحدة المؤسسة')).toBeNull();
  });

  it('a Reception sees her own console title "وحدة الاستقبال", never the consultant title', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(receptionSession);
    renderRouter(['/app']);

    expect(await screen.findByText('لا توجد حجوزات اليوم.')).toBeTruthy();
    expect(screen.getAllByText('وحدة الاستقبال')).toHaveLength(3);
    expect(screen.queryByText('وحدة الاستشاري/صيدلي')).toBeNull();
    expect(screen.queryByText('وحدة الأدمن')).toBeNull();
    expect(screen.queryByText('وحدة المؤسسة')).toBeNull();
  });

  it('a SuperAdmin landing on /app sees the admin dashboard (no more index denial)', async () => {
    mockApiFetch.mockImplementation(mockHomeApi);
    useAuthStore.getState().setSession(superadminSession);
    renderRouter(['/app']);

    expect(await screen.findByRole('heading', { name: 'لوحة تحكم الأدمن' })).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
    expect(screen.getAllByRole('link', { name: 'لوحة التحكم', hidden: true }).length).toBeGreaterThan(0);
  });

  it('a consultant landing on /app still sees the pharmacist dashboard', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations' ? Promise.resolve(emptyPage) : Promise.resolve(pharmacistEnt),
    );
    useAuthStore.getState().setSession(pharmacistSession);
    renderRouter(['/app']);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
    expect(screen.queryByText('مفيش صلاحية للصفحة دي')).toBeNull();
  });
});
