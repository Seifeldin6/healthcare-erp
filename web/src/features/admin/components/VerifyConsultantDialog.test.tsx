import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import type { ConsultantResponse } from '@/features/consultation/api/consultantApi';
import { VerifyConsultantDialog } from './VerifyConsultantDialog';
import type { VerifyConsultantRequest } from '../api/adminConsultantApi';

function consultant(overrides: Partial<ConsultantResponse> = {}): ConsultantResponse {
  return {
    id: '77777777-7777-7777-7777-777777777777',
    userId: '88888888-8888-8888-8888-888888888888',
    tenantId: null,
    syndicateLicenseNumber: 'LIC-2026-001',
    issuingAuthority: null,
    licenseDocumentUrl: null,
    verificationStatus: 'PendingReview',
    specialization: 'Cardiology',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: null,
    bio: null,
    consultationFee: 200,
    isAvailableForRequests: false,
    verifiedAtUtc: null,
    fullName: 'Dr. New Consultant',
    ...overrides,
  };
}

function renderDialog(props: Partial<React.ComponentProps<typeof VerifyConsultantDialog>> = {}) {
  const onConfirm = vi.fn<(request: VerifyConsultantRequest) => void>();
  const onClose = vi.fn();
  renderWithProviders(
    <VerifyConsultantDialog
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

describe('VerifyConsultantDialog', () => {
  it('defaults to approve, and an approval without a reason is blocked (the backend requires one)', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    expect(screen.getByText('توثيق رخصة الاستشاري/صيدلي — Dr. New Consultant')).toBeTruthy();
    expect(screen.getByRole('combobox', { name: 'القرار' }).textContent).toContain('موافقة');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(await screen.findByText('سبب القرار مطلوب.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('approve with a reason sends the trimmed reason', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.type(screen.getByLabelText(/سبب القرار/), '  رخصة سارية  ');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(onConfirm).toHaveBeenCalledWith({ approve: true, reason: 'رخصة سارية' });
  });

  it('reject without a reason shows the required error and does not confirm', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    // Switch the decision to reject (MUI Select opens a listbox).
    await user.click(screen.getByRole('combobox', { name: 'القرار' }));
    await user.click(await screen.findByRole('option', { name: 'رفض' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(await screen.findByText('سبب القرار مطلوب.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('reject with a reason confirms the rejection', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.click(screen.getByRole('combobox', { name: 'القرار' }));
    await user.click(await screen.findByRole('option', { name: 'رفض' }));
    await user.type(screen.getByLabelText(/سبب القرار/), 'الرخصة منتهية');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(onConfirm).toHaveBeenCalledWith({ approve: false, reason: 'الرخصة منتهية' });
  });

  it('while loading the submit button is disabled and shows the submitting text', () => {
    renderDialog({ loading: true });
    const submit = screen.getByRole('button', { name: 'جارٍ الحفظ…' });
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
