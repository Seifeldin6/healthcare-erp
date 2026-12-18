import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { renderWithProviders } from '@/test/render';
import { EntitlementsProvider } from './EntitlementsProvider';
import { useAccess } from '../hooks/useAccess';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const pharmacistSession: Session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const pharmacistPayload = {
  userId: 'user-1',
  role: 'Pharmacist',
  fullName: 'Pharma Cist',
  tenantId: 'tenant-1',
  tenantName: 'Example Clinic',
  modules: [{ name: 'Consultations', access: 'Enabled' }],
};

function Probe() {
  const { status, entitlements, hasModule, moduleAccess } = useAccess();
  return (
    <div>
      <div>status:{status}</div>
      <div>modules:{entitlements?.modules.join(',')}</div>
      <div>tenant:{entitlements?.tenant?.name}</div>
      <div>hasConsultation:{String(hasModule('consultation'))}</div>
      <div>inpatient:{moduleAccess?.('inpatient')}</div>
    </div>
  );
}

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  vi.clearAllMocks();
});

describe('EntitlementsProvider', () => {
  it('fetches once logged in and provides normalized entitlements to children', async () => {
    mockApiFetch.mockResolvedValue(pharmacistPayload);
    useAuthStore.getState().setSession(pharmacistSession);

    renderWithProviders(
      <EntitlementsProvider>
        <Probe />
      </EntitlementsProvider>,
    );

    expect(await screen.findByText('status:ready')).toBeTruthy();
    expect(screen.getByText('modules:consultation')).toBeTruthy();
    expect(screen.getByText('tenant:Example Clinic')).toBeTruthy();
    expect(screen.getByText('hasConsultation:true')).toBeTruthy();
    expect(screen.getByText('inpatient:NotEnabled')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/core/me');
  });

  it('shows a loading state while the query is pending', async () => {
    mockApiFetch.mockReturnValue(new Promise(() => {}));
    useAuthStore.getState().setSession(pharmacistSession);

    renderWithProviders(
      <EntitlementsProvider>
        <Probe />
      </EntitlementsProvider>,
    );

    expect(await screen.findByText('جارٍ تحميل صلاحياتك…')).toBeTruthy();
    expect(screen.queryByText(/status:/)).toBeNull();
  });

  it('shows an error state with retry on failure, and retry refetches', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(0, 'Network request failed.'));
    useAuthStore.getState().setSession(pharmacistSession);

    renderWithProviders(
      <EntitlementsProvider>
        <Probe />
      </EntitlementsProvider>,
    );

    expect(await screen.findByText('تعذّر تحميل صلاحياتك.')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(1);

    mockApiFetch.mockResolvedValue(pharmacistPayload);
    await userEvent.setup().click(screen.getByRole('button', { name: 'إعادة المحاولة' }));

    expect(await screen.findByText('status:ready')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('does not fetch at all while logged out and renders children untouched', async () => {
    renderWithProviders(
      <EntitlementsProvider>
        <Probe />
      </EntitlementsProvider>,
    );

    expect(await screen.findByText('status:idle')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });
});
