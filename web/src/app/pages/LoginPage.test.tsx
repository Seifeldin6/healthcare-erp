import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore } from '@/app/store/authStore';
import { renderWithProviders } from '@/test/render';
import { LoginPage } from './LoginPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const base64Url = (value: string) =>
  btoa(value).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
const futureToken = () =>
  `header.${base64Url(JSON.stringify({ exp: Math.floor(Date.now() / 1000) + 3600 }))}.signature`;

function renderLogin(route = '/login') {
  return renderWithProviders(
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/" element={<div>Home page</div>} />
      <Route path="/app" element={<div>Console page</div>} />
      <Route path="/secret" element={<div>Secret page</div>} />
    </Routes>,
    { route },
  );
}

async function fillAndSubmit(email: string, password: string) {
  const user = userEvent.setup();
  await user.type(screen.getByLabelText(/الإيميل أو رقم الموبايل/), email);
  // Exact match: the show-password toggle's aria-label
  // ('إظهار كلمة المرور') also contains this text.
  await user.type(screen.getByLabelText(/^كلمة المرور$/), password);
  await user.click(screen.getByRole('button', { name: 'دخول' }));
}

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  vi.clearAllMocks();
});

describe('LoginPage', () => {
  it('logs in, stores the session and navigates to the console on success', async () => {
    mockApiFetch.mockResolvedValue({
      token: futureToken(),
      userId: 'user-1',
      role: 'Pharmacist',
      tenantId: 'tenant-1',
      patientId: null,
    });
    renderLogin();

    await fillAndSubmit('pharmacist@erp.local', 'secret');

    expect(await screen.findByText('Console page')).toBeTruthy();
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().user).toMatchObject({ id: 'user-1', role: 'Pharmacist' });
    expect(sessionStorage.getItem('merp.v2.session')).not.toBeNull();
  });

  it('returns to the page that required login (location.state.from)', async () => {
    mockApiFetch.mockResolvedValue({
      token: futureToken(),
      userId: 'user-1',
      role: 'Pharmacist',
      tenantId: null,
      patientId: null,
    });
    renderWithProviders(
      <Routes>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/secret" element={<div>Secret page</div>} />
      </Routes>,
      { route: { pathname: '/login', state: { from: { pathname: '/secret' } } } },
    );

    await fillAndSubmit('pharmacist@erp.local', 'secret');
    expect(await screen.findByText('Secret page')).toBeTruthy();
  });

  // The same message appears TWICE on failure: once as the inline Alert in
  // the form and once as the error toast (useLogin onError). Asserting both
  // proves both channels fire.
  it('shows an inline invalid-credentials error on 401 and stays on the login page', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(401, 'Unauthorized'));
    renderLogin();

    await fillAndSubmit('wrong@erp.local', 'wrong');

    expect(
      await screen.findAllByText(
        'البيانات دي مش صح. اتأكد من الإيميل أو رقم الموبايل وكلمة المرور.',
      ),
    ).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'دخول' })).toBeTruthy();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
  });

  it('shows the network error on a backend outage', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(0, 'Network request failed.'));
    renderLogin();

    await fillAndSubmit('a@erp.local', 'secret');

    expect(
      await screen.findAllByText('تعذّر الوصول إلى الخادم. تحقق من الاتصال وحاول مرة أخرى.'),
    ).toHaveLength(2);
  });

  it('shows the inactive-account error on 403', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(403, 'Forbidden'));
    renderLogin();

    await fillAndSubmit('a@erp.local', 'secret');

    expect(await screen.findAllByText('الحساب ده موقوف. كلّم المسؤول.')).toHaveLength(2);
  });

  it('rejects a patient login with the staff-only message and stores NO session', async () => {
    // The backend ACCEPTS these credentials (200 + a valid token) — the
    // console still refuses the patient: they belong to the Flutter app.
    mockApiFetch.mockResolvedValue({
      token: futureToken(),
      userId: 'patient-1',
      role: 'Patient',
      tenantId: null,
      patientId: '44444444-4444-4444-4444-444444444444',
    });
    renderLogin();

    await fillAndSubmit('patient@erp.local', 'secret');

    expect(
      await screen.findAllByText('المنصة دي للطاقم الطبي والإداري بس — المريض بيستخدم تطبيق الموبايل.'),
    ).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'دخول' })).toBeTruthy();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
  });

  it('the password visibility toggle switches the input type', async () => {
    const user = userEvent.setup();
    renderLogin();

    const password = screen.getByLabelText(/^كلمة المرور$/) as HTMLInputElement;
    expect(password.type).toBe('password');

    await user.click(screen.getByRole('button', { name: 'إظهار كلمة المرور' }));
    expect(password.type).toBe('text');

    await user.click(screen.getByRole('button', { name: 'إخفاء كلمة المرور' }));
    expect(password.type).toBe('password');
  });

  it('shows the White/Blue theme switch with White pressed by default', () => {
    renderLogin();

    expect(screen.getByRole('button', { name: /أبيض/ }).getAttribute('aria-pressed')).toBe('true');
    expect(screen.getByRole('button', { name: /أزرق/ }).getAttribute('aria-pressed')).toBe('false');
  });

  it('reports empty fields on submit with a visible message and does not call the API', async () => {
    const user = userEvent.setup();
    renderLogin();

    await user.click(screen.getByRole('button', { name: 'دخول' }));

    expect(await screen.findByText('اكتب الإيميل أو رقم الموبايل.')).toBeTruthy();
    expect(screen.getByText('اكتب كلمة المرور.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('moves focus to the error alert after a failed login', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(401, 'Unauthorized'));
    renderLogin();

    await fillAndSubmit('wrong@erp.local', 'wrong');

    const alerts = await screen.findAllByRole('alert');
    const inline = alerts.find((el) => el.tagName === 'DIV' && el.className.includes('MuiAlert'));
    expect(inline).toBeTruthy();
    expect(document.activeElement).toBe(inline);
  });

  it('the forgot-password link explains who can reset it', async () => {
    const user = userEvent.setup();
    renderLogin();

    expect(screen.queryByText(/مسؤول المؤسسة بتاعتك/)).toBeNull();
    await user.click(screen.getByRole('button', { name: 'نسيت كلمة المرور؟' }));
    expect(await screen.findByText(/مسؤول المؤسسة بتاعتك/)).toBeTruthy();
  });

  it('shows the brand panel headline and its three facts', () => {
    renderLogin();

    expect(screen.getByText('كل شغلك الطبي في مكان واحد')).toBeTruthy();
    expect(screen.getByText('صلاحيات لكل دور')).toBeTruthy();
    expect(screen.getByText('فرع لكل جلسة')).toBeTruthy();
    expect(screen.getByText('عربي وإنجليزي')).toBeTruthy();
  });
});
