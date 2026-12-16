import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';
import { ApproveRefundDialog } from './ApproveRefundDialog';

function payment(): AdminPaymentResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    patientId: '22222222-2222-2222-2222-222222222222',
    patientName: 'Ahmed Mahmoud',
    tenantId: null,
    providerUserId: '33333333-3333-3333-3333-333333333333',
    referenceEntityId: '44444444-4444-4444-4444-444444444444',
    referenceModule: 'Consultations',
    amount: 150,
    currency: 'EGP',
    gatewayProvider: 'MockGateway',
    gatewayTransactionId: 'txn-1',
    status: 'RefundPending',
    refundReferenceId: null,
    refundReason: null,
    refundedAtUtc: null,
    refundApprovedByUserId: null,
    manualReviewReason: 'Amount does not match the agreed fee.',
    createdAtUtc: '2026-12-09T10:00:00Z',
    paidAtUtc: '2026-12-09T10:05:00Z',
  };
}

describe('ApproveRefundDialog', () => {
  it('shows the confirm text with the amount and the optional-reason note', () => {
    renderWithProviders(
      <ApproveRefundDialog open payment={payment()} loading={false} onClose={vi.fn()} onConfirm={vi.fn()} />,
    );
    expect(screen.getByText('الموافقة على الاسترداد؟')).toBeTruthy();
    expect(
      screen.getByText('سيتم استرداد 150 ج.م. للمريض عبر بوابة الدفع. لا يمكن التراجع عن هذا الإجراء.'),
    ).toBeTruthy();
    expect(screen.getByText('اختياري — يُسجَّل في سجل التدقيق.')).toBeTruthy();
  });

  it('confirms with the typed reason', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    renderWithProviders(
      <ApproveRefundDialog open payment={payment()} loading={false} onClose={vi.fn()} onConfirm={onConfirm} />,
    );
    await user.type(screen.getByLabelText('سبب الاسترداد'), 'Duplicate charge');
    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    expect(onConfirm).toHaveBeenCalledWith('Duplicate charge');
  });

  it('confirms with null when no reason is typed (the backend falls back to the payment reason)', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    renderWithProviders(
      <ApproveRefundDialog open payment={payment()} loading={false} onClose={vi.fn()} onConfirm={onConfirm} />,
    );
    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    expect(onConfirm).toHaveBeenCalledWith(null);
  });

  it('disables both buttons while loading', () => {
    renderWithProviders(
      <ApproveRefundDialog open payment={payment()} loading onClose={vi.fn()} onConfirm={vi.fn()} />,
    );
    expect(
      (screen.getByRole('button', { name: 'جارٍ التحميل…' }) as HTMLButtonElement).disabled,
    ).toBe(true);
    expect((screen.getByRole('button', { name: 'إلغاء' }) as HTMLButtonElement).disabled).toBe(true);
  });
});
