import { beforeAll, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import i18n from '@/shared/i18n';
import { adminPayoutsLocale } from '@/shared/i18n/locales/modules/adminPayouts';
import { renderWithProviders } from '@/test/render';
import { ConsultantStatusDialog } from './ConsultantSubscriptionDialog';
import type { AdminConsultantResponse, UpdateConsultantStatusRequest } from '../api/adminConsultantApi';

const L = adminPayoutsLocale.ar;

// The coordinator registers the module under `adminPayouts`; register it here
// too so the assertions read the real Arabic strings.
beforeAll(() => {
  i18n.addResourceBundle('ar', 'translation', { adminPayouts: adminPayoutsLocale.ar }, true, false);
});

function consultant(overrides: Partial<AdminConsultantResponse> = {}): AdminConsultantResponse {
  return {
    id: '77777777-7777-7777-7777-777777777777',
    userId: '88888888-8888-8888-8888-888888888888',
    tenantId: null,
    syndicateLicenseNumber: 'LIC-2026-001',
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
    fullName: 'Dr. New Consultant',
    accountStatus: 'Active',
    statusReason: null,
    statusChangedAtUtc: null,
    ...overrides,
  };
}

function renderDialog(props: Partial<React.ComponentProps<typeof ConsultantStatusDialog>> = {}) {
  const onConfirm = vi.fn<(request: UpdateConsultantStatusRequest) => void>();
  const onClose = vi.fn();
  renderWithProviders(
    <ConsultantStatusDialog
      open
      consultant={consultant()}
      loading={false}
      onClose={onClose}
      onConfirm={onConfirm}
      {...props}
    />,
  );
  return { onConfirm, onClose };
}

describe('ConsultantStatusDialog (PATCH /api/admin/consultants/{id}/status)', () => {
  it('titles the consultant and pre-selects the other status (Active -> Suspended)', () => {
    renderDialog();
    expect(screen.getByText(i18n.t('adminPayouts.status.title', { name: 'Dr. New Consultant' }))).toBeTruthy();
    expect(screen.getByRole('combobox', { name: L.status.status }).textContent).toContain(L.accountStatus.Suspended);
  });

  it('pre-selects Active for a suspended consultant', () => {
    renderDialog({ consultant: consultant({ accountStatus: 'Suspended', subscriptionStatus: 'Suspended' }) });
    expect(screen.getByRole('combobox', { name: L.status.status }).textContent).toContain(L.accountStatus.Active);
  });

  it('offers only Active and Suspended — no subscription expiry, name, fee or specialization fields', async () => {
    const user = userEvent.setup();
    renderDialog();
    expect(screen.queryByLabelText(/ينتهي الاشتراك في/)).toBeNull();
    expect(screen.queryByLabelText(/الاسم الكامل/)).toBeNull();
    expect(screen.queryByText('رسوم الاستشارة')).toBeNull();
    await user.click(screen.getByRole('combobox', { name: L.status.status }));
    const options = screen.getAllByRole('option').map((o) => o.textContent);
    expect(options).toEqual([L.accountStatus.Active, L.accountStatus.Suspended]);
  });

  it('an empty reason blocks the submit (the backend 400s without one)', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.click(screen.getByRole('button', { name: L.status.submit }));
    expect(await screen.findByText(L.common.reasonRequired)).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('submit sends exactly status + trimmed reason', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.type(screen.getByLabelText(new RegExp(L.status.reason)), '  Repeated complaints  ');
    await user.click(screen.getByRole('button', { name: L.status.submit }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    expect(onConfirm).toHaveBeenCalledWith({ status: 'Suspended', reason: 'Repeated complaints' });
  });

  it('warns when the chosen status is the current one (saving it changes nothing)', async () => {
    const user = userEvent.setup();
    renderDialog();
    expect(screen.queryByText(L.status.unchanged)).toBeNull();
    await user.click(screen.getByRole('combobox', { name: L.status.status }));
    await user.click(screen.getByRole('option', { name: L.accountStatus.Active }));
    expect(screen.getByText(L.status.unchanged)).toBeTruthy();
  });

  it('while loading the submit button is disabled and shows the submitting text', () => {
    renderDialog({ loading: true });
    const submit = screen.getByRole('button', { name: L.status.submitting });
    expect((submit as HTMLButtonElement).disabled).toBe(true);
  });

  it('cancel closes the dialog without confirming', async () => {
    const user = userEvent.setup();
    const { onClose, onConfirm } = renderDialog();
    await user.click(screen.getByRole('button', { name: 'إلغاء' }));
    expect(onClose).toHaveBeenCalledTimes(1);
    expect(onConfirm).not.toHaveBeenCalled();
  });
});
