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
  expiresAt: Date.now() + 3600_000,
};

const pharmacistPayload = {
  tenant: { id: 'tenant-1', name: 'Example Clinic' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['TelePharmacy'],
  permissions: ['consultation.case.view', 'consultation.case.manage'],
};

function Probe() {
  const { status, entitlements, hasModule, can } = useAccess();
  return (
    <div>
      <div>status:{status}</div>
      <div>modules:{entitlements?.modules.join(',')}</div>
      <div>plan:{entitlements?.planName}</div>
      <div>hasConsultation:{String(hasModule('consultation'))}</div>
      <div>canManage:{String(can('consultation.case.manage'))}</div>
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
    expect(screen.getByText('plan:Pro')).toBeTruthy();
    expect(screen.getByText('hasConsultation:true')).toBeTruthy();
    expect(screen.getByText('canManage:true')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/core/access/me/entitlements');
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
