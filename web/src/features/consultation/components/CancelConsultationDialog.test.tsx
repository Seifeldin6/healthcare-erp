import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import { CancelConsultationDialog } from './CancelConsultationDialog';

describe('CancelConsultationDialog', () => {
  function renderDialog(scheduledStartUtc: string | null = null) {
    const onConfirm = vi.fn();
    renderWithProviders(
      <CancelConsultationDialog
        open
        loading={false}
        scheduledStartUtc={scheduledStartUtc}
        onClose={() => undefined}
        onConfirm={onConfirm}
      />,
    );
    return { onConfirm };
  }

  it('requires a reason before confirming', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.click(screen.getByRole('button', { name: 'إلغاء الاستشارة' }));
    expect(await screen.findByText('سبب الإلغاء مطلوب.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('confirms with the typed reason', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await user.type(screen.getByLabelText(/سبب الإلغاء/), 'المريض طلب الإلغاء');
    await user.click(screen.getByRole('button', { name: 'إلغاء الاستشارة' }));
    expect(onConfirm).toHaveBeenCalledWith('المريض طلب الإلغاء');
  });

  it('disables the form while cancelling', () => {
    renderWithProviders(
      <CancelConsultationDialog
        open
        loading
        scheduledStartUtc={null}
        onClose={() => undefined}
        onConfirm={() => undefined}
      />,
    );
    expect((screen.getByRole('button', { name: 'جارٍ التحميل…' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('shows the refund-eligible line when the scheduled start is 24h or more away', () => {
    const start = new Date(Date.now() + 48 * 3600_000).toISOString();
    renderDialog(start);
    expect(
      screen.getByText('إلغاء المريض قبل الموعد بـ 24 ساعة أو أكتر: المبلغ المدفوع هيتردّ للمريض.'),
    ).toBeTruthy();
  });

  it('shows the not-refundable line when the scheduled start is less than 24h away', () => {
    const start = new Date(Date.now() + 2 * 3600_000).toISOString();
    renderDialog(start);
    expect(
      screen.getByText('إلغاء المريض قبل الموعد بأقل من 24 ساعة: المبلغ المدفوع هيفضل مدفوع ومش هيتردّ.'),
    ).toBeTruthy();
  });

  it('shows the generic refund rule when there is no scheduled start', () => {
    renderDialog(null);
    expect(
      screen.getByText(
        'قاعدة الاسترداد: إلغاء المريض قبل الموعد بـ 24 ساعة أو أكتر بيردّ المبلغ، وإلغاء المريض قبلها بأقل من 24 ساعة مش بيردّه.',
      ),
    ).toBeTruthy();
  });
});
