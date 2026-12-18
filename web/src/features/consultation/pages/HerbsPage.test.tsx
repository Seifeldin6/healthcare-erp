import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import i18n from '@/shared/i18n';
import { renderWithProviders } from '@/test/render';
import { evaluateAccess } from '@/features/access-control/policy';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import type { HerbResponse } from '@/features/consultation/api/herbApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { consultExtraLocale } from '@/shared/i18n/locales/modules/consultExtra';
import { HerbsPage } from './HerbsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

// The consultExtra strings are registered by the app's locale index; add
// them here too (without overwriting) so the page renders real Arabic text
// whether or not the module is registered yet.
i18n.addResourceBundle('ar', 'translation', { consultExtra: consultExtraLocale.ar }, true, false);

const consultantEnt: Entitlements = {
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [],
};

function accessValue(role: string): AccessContextValue {
  const ent: Entitlements = role === 'SuperAdmin' ? { ...consultantEnt, tenant: null, modules: [] } : consultantEnt;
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

/** Pharmacist by default — the catalog is readable by every role; only SuperAdmin adds. */
function renderHerbs(role = 'Pharmacist', route = '/') {
  return renderWithProviders(
    <AccessContext.Provider value={accessValue(role)}>
      <HerbsPage />
    </AccessContext.Provider>,
    { route },
  );
}

function herb(overrides: Partial<HerbResponse> = {}): HerbResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    scientificName: 'Zingiber officinale',
    arabicCommonName: 'زنجبيل',
    englishCommonName: 'Ginger',
    activeIngredients: 'Gingerol, shogaol',
    contraindicationsJson: JSON.stringify(['الحمل', 'سيولة الدم']),
    standardPreparationForms: 'شاي، كبسولات',
    isApprovedForPrescription: true,
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('HerbsPage (herb catalog management)', () => {
  it('renders the catalog with no approved filter by default', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        herb(),
        herb({
          id: '22222222-2222-2222-2222-222222222222',
          scientificName: 'Matricaria chamomilla',
          arabicCommonName: 'بابونج',
          englishCommonName: 'Chamomile',
          isApprovedForPrescription: false,
        }),
      ]),
    );
    renderHerbs();

    expect(await screen.findByText('الأعشاب')).toBeTruthy();
    expect(await screen.findByText('زنجبيل')).toBeTruthy();
    expect(screen.getByText('Ginger')).toBeTruthy();
    expect(screen.getByText('Zingiber officinale')).toBeTruthy();
    expect(screen.getByText('بابونج')).toBeTruthy();
    // 'معتمدة للوصف' is both the approved column header and the
    // approved badge; 'غير معتمدة' is only the not-approved badge.
    expect(screen.getAllByText('معتمدة للوصف')).toHaveLength(2);
    expect(screen.getByText('غير معتمدة')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
      query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: undefined },
    });
  });

  it('typing a search refetches with the debounced search param', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([herb()]));
    renderHerbs();
    expect(await screen.findByText('زنجبيل')).toBeTruthy();

    await user.type(screen.getByLabelText('بحث'), 'زنجبيل');
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
        query: { pageNumber: 1, pageSize: 20, search: 'زنجبيل', isApprovedForPrescription: undefined },
      }),
    );
  });

  it('the approved-only filter refetches with isApprovedForPrescription: true', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([herb()]));
    renderHerbs();
    expect(await screen.findByText('زنجبيل')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'معتمدة للوصف فقط' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
        query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: true },
      }),
    );
  });

  it('the not-approved filter refetches with isApprovedForPrescription: false', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([herb()]));
    renderHerbs();
    expect(await screen.findByText('زنجبيل')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'غير معتمدة' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
        query: { pageNumber: 1, pageSize: 20, search: undefined, isApprovedForPrescription: false },
      }),
    );
  });

  it('View fetches GET /consultations/herbs/{id} and shows every field of the server copy', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/herbs/11111111-1111-1111-1111-111111111111'
        ? Promise.resolve(herb())
        : Promise.resolve(page([herb({ activeIngredients: 'stale list copy' })])),
    );
    renderHerbs();
    expect(await screen.findByText('زنجبيل')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'عرض: زنجبيل' }));
    const dialog = await screen.findByRole('dialog');
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs/11111111-1111-1111-1111-111111111111'),
    );
    expect(await within(dialog).findByText('Gingerol, shogaol')).toBeTruthy();
    expect(within(dialog).getByText('تفاصيل العشبة')).toBeTruthy();
    expect(within(dialog).getByText('زنجبيل')).toBeTruthy();
    expect(within(dialog).getByText('Ginger')).toBeTruthy();
    expect(within(dialog).getByText('Zingiber officinale')).toBeTruthy();
    expect(within(dialog).getByText('Gingerol, shogaol')).toBeTruthy();
    expect(within(dialog).getByText('الحمل')).toBeTruthy();
    expect(within(dialog).getByText('سيولة الدم')).toBeTruthy();
    expect(within(dialog).getByText('شاي، كبسولات')).toBeTruthy();
    expect(within(dialog).getByText('معتمدة للوصف')).toBeTruthy();
  });

  it('an empty catalog shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderHerbs();
    expect(await screen.findByText('لا توجد أعشاب مطابقة')).toBeTruthy();
    // Unfiltered empty catalog: the 'try another search' hint is for filtered views only.
    expect(screen.queryByText('جرّب بحثًا آخر أو غيّر الفلتر.')).toBeNull();
  });

  it('a deep link ?herb={id} opens the detail without a list click', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/herbs/11111111-1111-1111-1111-111111111111'
        ? Promise.resolve(herb())
        : Promise.resolve(page([])),
    );
    renderHerbs('Pharmacist', '/?herb=11111111-1111-1111-1111-111111111111');
    // A loading dialog first (no list row to show), then the server copy.
    expect(await screen.findByText('Gingerol, shogaol')).toBeTruthy();
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText('تفاصيل العشبة')).toBeTruthy();
    expect(within(dialog).getByText('زنجبيل')).toBeTruthy();
  });

  it('a 404 HERB_NOT_FOUND detail shows the not-found message instead of a blank dialog', async () => {
    mockApiFetch.mockImplementation((path: string) =>
      path === '/consultations/herbs/99999999-9999-9999-9999-999999999999'
        ? Promise.reject(new ApiError(404, 'Not found', { code: 'HERB_NOT_FOUND' }))
        : Promise.resolve(page([])),
    );
    renderHerbs('Pharmacist', '/?herb=99999999-9999-9999-9999-999999999999');
    const dialog = await screen.findByRole('dialog');
    expect(await within(dialog).findByText('العشبة غير موجودة.')).toBeTruthy();
  });

  it('only the SuperAdmin can add herbs — POST /consultations/herbs is SuperAdmin-only', async () => {
    mockApiFetch.mockResolvedValue(page([herb()]));
    renderHerbs('Pharmacist');
    expect(await screen.findByText('زنجبيل')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'إضافة عشبة' })).toBeNull();
  });

  it('Add opens the create dialog, validation blocks empty names, and submit posts the body (SuperAdmin)', async () => {
    // No per-keystroke delay: six fields are typed, and the default delay
    // pushed this test past the 15s timeout on a busy machine.
    const user = userEvent.setup({ delay: null });
    const created = herb({ id: '33333333-3333-3333-3333-333333333333' });
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') return Promise.resolve(created);
      return Promise.resolve(page([herb()]));
    });
    renderHerbs('SuperAdmin');
    expect(await screen.findByText('زنجبيل')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة عشبة' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('إضافة عشبة جديدة')).toBeTruthy();

    // Empty names are blocked client-side — nothing is posted.
    await user.click(within(dialog).getByRole('button', { name: 'إضافة' }));
    expect(within(dialog).getAllByText('هذا الحقل مطلوب')).toHaveLength(3);
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      '/consultations/herbs',
      expect.objectContaining({ method: 'POST' }),
    );

    // The required name labels render with a trailing asterisk, so
    // match them with a regex instead of an exact string.
    await user.type(within(dialog).getByLabelText(/الاسم العلمي/), 'Panax ginseng');
    await user.type(within(dialog).getByLabelText(/الاسم العربي/), 'جينسنغ');
    await user.type(within(dialog).getByLabelText(/الاسم الإنجليزي/), 'Ginseng');
    await user.type(within(dialog).getByLabelText('المكونات الفعالة'), 'Ginsenosides');
    await user.type(within(dialog).getByLabelText('موانع الاستعمال'), 'الحمل\nارتفاع الضغط');
    await user.type(within(dialog).getByLabelText('أشكال التحضير'), 'كبسولات');
    await user.click(within(dialog).getByRole('button', { name: 'إضافة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/herbs', {
        method: 'POST',
        body: {
          scientificName: 'Panax ginseng',
          arabicCommonName: 'جينسنغ',
          englishCommonName: 'Ginseng',
          activeIngredients: 'Ginsenosides',
          contraindicationsJson: JSON.stringify(['الحمل', 'ارتفاع الضغط']),
          standardPreparationForms: 'كبسولات',
          isApprovedForPrescription: true,
        },
      }),
    );
    // Success closes the dialog and toasts.
    expect(await screen.findByText('تمت إضافة العشبة.')).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });
});
