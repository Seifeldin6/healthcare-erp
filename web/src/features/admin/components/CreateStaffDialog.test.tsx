import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import { CreateStaffDialog } from './CreateStaffDialog';
import type { CreateTenantStaffRequest } from '../api/tenantStaffApi';

function renderDialog(props: Partial<React.ComponentProps<typeof CreateStaffDialog>> = {}) {
  const onSubmit = vi.fn();
  const onClose = vi.fn();
  renderWithProviders(
    <CreateStaffDialog open submitting={false} onClose={onClose} onSubmit={onSubmit} {...props} />,
  );
  return { onSubmit, onClose };
}

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. New Staff');
  await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'staff@example.com');
  await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
  await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
}

describe('CreateStaffDialog', () => {
  it('renders the staff fields: name, email, phone, password, role, reason', () => {
    renderDialog();
    expect(screen.getByText('إضافة موظف')).toBeTruthy();
    expect(screen.getByLabelText(/الاسم الكامل/)).toBeTruthy();
    expect(screen.getByLabelText(/البريد الإلكتروني/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم الهاتف/)).toBeTruthy();
    expect(screen.getByLabelText(/كلمة المرور/)).toBeTruthy();
    expect(screen.getByRole('combobox', { name: 'الدور' })).toBeTruthy();
    expect(screen.getByLabelText(/سبب الإنشاء/)).toBeTruthy();
  });

  it('offers only the three provisionable roles (no TenantAdmin)', async () => {
    const user = userEvent.setup();
    renderDialog();
    await user.click(screen.getByRole('combobox', { name: 'الدور' }));
    expect(screen.getByRole('option', { name: 'طبيب' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'استقبال' })).toBeTruthy();
    expect(screen.getByRole('option', { name: 'ممرض' })).toBeTruthy();
    expect(screen.queryByRole('option', { name: 'TenantAdmin' })).toBeNull();
  });

  it('empty submit shows the required errors and calls nothing', async () => {
    const user = userEvent.setup();
    const { onSubmit } = renderDialog();
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));
    expect(await screen.findAllByText('الحقل ده مطلوب.')).toHaveLength(3);
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('an invalid email and a short password show their errors', async () => {
    const user = userEvent.setup();
    const { onSubmit } = renderDialog();
    await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. New Staff');
    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'not-an-email');
    await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
    await user.type(screen.getByLabelText(/كلمة المرور/), '123');
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));
    expect(await screen.findByText('دخّل بريد إلكتروني صحيح.')).toBeTruthy();
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('a valid submit sends the trimmed request with the chosen role and a null reason', async () => {
    const user = userEvent.setup();
    const { onSubmit } = renderDialog();
    await fillValidForm(user);
    await user.click(screen.getByRole('combobox', { name: 'الدور' }));
    await user.click(screen.getByRole('option', { name: 'ممرض' }));
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));
    expect(onSubmit).toHaveBeenCalledTimes(1);
    expect(onSubmit).toHaveBeenCalledWith({
      email: 'staff@example.com',
      phoneNumber: '+201234567890',
      password: 'secret123',
      fullName: 'Dr. New Staff',
      role: 'Nurse',
      reason: null,
    } satisfies CreateTenantStaffRequest);
  });

  it('a typed reason is sent, trimmed', async () => {
    const user = userEvent.setup();
    const { onSubmit } = renderDialog();
    await fillValidForm(user);
    await user.type(screen.getByLabelText(/سبب الإنشاء/), '  New hire  ');
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));
    expect(onSubmit).toHaveBeenCalledWith(
      expect.objectContaining({ reason: 'New hire' }),
    );
  });

  it('while submitting the submit button is disabled and shows the submitting text', () => {
    renderDialog({ submitting: true });
    const submit = screen.getByRole('button', { name: 'جارٍ الإنشاء…' });
    expect((submit as HTMLButtonElement).disabled).toBe(true);
  });

  it('cancel closes the dialog', async () => {
    const user = userEvent.setup();
    const { onClose, onSubmit } = renderDialog();
    await user.click(screen.getByRole('button', { name: 'إلغاء' }));
    expect(onClose).toHaveBeenCalledTimes(1);
    expect(onSubmit).not.toHaveBeenCalled();
  });
});
