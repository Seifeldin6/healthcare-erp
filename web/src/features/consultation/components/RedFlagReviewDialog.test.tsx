import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import { RedFlagReviewDialog } from './RedFlagReviewDialog';

describe('RedFlagReviewDialog', () => {
  it('preselects Cleared, shows both decisions with hints and the optional notes field', async () => {
    renderWithProviders(
      <RedFlagReviewDialog open loading={false} onClose={() => {}} onConfirm={() => {}} />,
    );

    const dialog = await screen.findByRole('dialog');
    expect(dialog).toBeTruthy();
    expect(screen.getByText('مراجعة العلامة الحمراء')).toBeTruthy();
    const cleared = screen.getByRole('radio', { name: 'لا خطر — متابعة آمنة' }) as HTMLInputElement;
    const emergency = screen.getByRole('radio', { name: 'تحويل طارئ' }) as HTMLInputElement;
    expect(cleared.checked).toBe(true);
    expect(emergency.checked).toBe(false);
    expect(screen.getByText('الأعراض أُعيد تقييمها ولا تمنع المتابعة — القبول وإصدار الوصفة هيتفتحوا.')).toBeTruthy();
    expect(screen.getByText('المريض محتاج طوارئ — الاستشارة هتترفض بالسبب اللي هتكتبه.')).toBeTruthy();
    expect(screen.getByLabelText(/ملاحظات المراجعة/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'تأكيد المراجعة' })).toBeTruthy();
  });

  it('confirms Cleared with the typed notes', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    renderWithProviders(
      <RedFlagReviewDialog open loading={false} onClose={() => {}} onConfirm={onConfirm} />,
    );

    await user.type(screen.getByLabelText(/ملاحظات المراجعة/), 'أُعيد التقييم — غير قلبي.');
    await user.click(screen.getByRole('button', { name: 'تأكيد المراجعة' }));
    expect(onConfirm).toHaveBeenCalledWith('Cleared', 'أُعيد التقييم — غير قلبي.');
  });

  it('switching to EmergencyReferral confirms that decision (notes stay optional)', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    renderWithProviders(
      <RedFlagReviewDialog open loading={false} onClose={() => {}} onConfirm={onConfirm} />,
    );

    await user.click(screen.getByRole('radio', { name: 'تحويل طارئ' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد المراجعة' }));
    expect(onConfirm).toHaveBeenCalledWith('EmergencyReferral', '');
  });

  it('cancel closes without confirming', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    const onConfirm = vi.fn();
    renderWithProviders(
      <RedFlagReviewDialog open loading={false} onClose={onClose} onConfirm={onConfirm} />,
    );

    await user.click(screen.getByRole('button', { name: 'إلغاء' }));
    expect(onClose).toHaveBeenCalled();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('loading disables both buttons', async () => {
    renderWithProviders(
      <RedFlagReviewDialog open loading onClose={() => {}} onConfirm={() => {}} />,
    );

    expect((screen.getByRole('button', { name: 'إلغاء' }) as HTMLButtonElement).disabled).toBe(true);
    expect(
      (screen.getByRole('button', { name: 'جارٍ التحميل…' }) as HTMLButtonElement).disabled,
    ).toBe(true);
  });
});
