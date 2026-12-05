import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import { ConfirmDialog } from './ConfirmDialog';

describe('ConfirmDialog', () => {
  it('renders title + message and calls onConfirm', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    renderWithProviders(
      <ConfirmDialog
        open
        title="تغيير حالة التوفر؟"
        message="أثناء كونك غير متصل لن تُعيَّن لك أي استشارات جديدة."
        confirmLabel="تغيير الحالة"
        onConfirm={onConfirm}
        onClose={onClose}
      />,
    );

    expect(await screen.findByText('تغيير حالة التوفر؟')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'تغيير الحالة' }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    expect(onClose).not.toHaveBeenCalled();
  });

  it('cancel calls onClose and uses the default labels when none are given', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();
    const onClose = vi.fn();
    renderWithProviders(
      <ConfirmDialog open title="عنوان" message="رسالة" onConfirm={onConfirm} onClose={onClose} />,
    );

    await user.click(screen.getByRole('button', { name: 'إلغاء' }));
    expect(onClose).toHaveBeenCalledTimes(1);
    expect(onConfirm).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'تأكيد' })).toBeTruthy();
  });

  it('loading disables both buttons', async () => {
    renderWithProviders(
      <ConfirmDialog
        open
        title="عنوان"
        message="رسالة"
        loading
        onConfirm={vi.fn()}
        onClose={vi.fn()}
      />,
    );

    expect((await screen.findByRole('button', { name: 'تأكيد' }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'إلغاء' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('renders nothing when closed', () => {
    renderWithProviders(
      <ConfirmDialog open={false} title="عنوان" message="رسالة" onConfirm={vi.fn()} onClose={vi.fn()} />,
    );
    expect(screen.queryByText('عنوان')).toBeNull();
  });
});
