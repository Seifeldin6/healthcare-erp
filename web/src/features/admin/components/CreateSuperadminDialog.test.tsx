import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { AdminUserResponse } from '../api/adminSuperadminApi';
import { CreateSuperadminDialog } from './CreateSuperadminDialog';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function superadmin(overrides: Partial<AdminUserResponse> = {}): AdminUserResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    tenantId: null,
    email: 'admin@example.com',
    phoneNumber: '+201234567890',
    fullName: 'First Admin',
    role: 'SuperAdmin',
    isActive: true,
    createdAtUtc: '2026-12-08T20:00:00Z',
    ...overrides,
  };
}

const created = superadmin({
  id: '22222222-2222-2222-2222-222222222222',
  email: 'new.admin@example.com',
  phoneNumber: '+201112223334',
  fullName: 'New Admin',
});

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/الاسم الكامل/), 'New Admin');
  await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'new.admin@example.com');
  await user.type(screen.getByLabelText(/رقم الهاتف/), '+201112223334');
  await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
}

beforeEach(() => {
  vi.clearAllMocks();
});

function renderDialog(props: { onCreated?: (user: AdminUserResponse) => void } = {}) {
  const onCreated = props.onCreated ?? vi.fn();
  const onClose = vi.fn();
  renderWithProviders(
    <CreateSuperadminDialog open onClose={onClose} onCreated={onCreated} />,
  );
  return { onCreated, onClose };
}

describe('CreateSuperadminDialog', () => {
  it('renders the five fields and the submit button', async () => {
    renderDialog();
    expect(await screen.findByText('إضافة سوبر أدمن')).toBeTruthy();
    expect(screen.getByLabelText(/الاسم الكامل/)).toBeTruthy();
    expect(screen.getByLabelText(/البريد الإلكتروني/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم الهاتف/)).toBeTruthy();
    expect(screen.getByLabelText(/كلمة المرور/)).toBeTruthy();
    expect(screen.getByLabelText(/سبب الإنشاء/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' })).toBeTruthy();
  });

  it('validates: required fields, invalid email, short password', async () => {
    const user = userEvent.setup();
    renderDialog();
    await screen.findByText('إضافة سوبر أدمن');
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));

    // fullName / email / phone are required; the empty password hits
    // the min-6 rule instead of the required message.
    expect(await screen.findAllByText('الحقل ده مطلوب.')).toHaveLength(3);
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();

    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'not-an-email');
    await user.type(screen.getByLabelText(/كلمة المرور/), '12345');
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    expect(await screen.findByText('دخّل بريد إلكتروني صحيح.')).toBeTruthy();
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('submits the trimmed values (reason null when empty) and calls onCreated with the 201 response', async () => {
    const user = userEvent.setup();
    const { onCreated } = renderDialog();
    mockApiFetch.mockResolvedValue(created);
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));

    await vi.waitFor(() => expect(onCreated).toHaveBeenCalledWith(created));
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      method: 'POST',
      body: {
        email: 'new.admin@example.com',
        phoneNumber: '+201112223334',
        password: 'secret123',
        fullName: 'New Admin',
        reason: null,
      },
    });
  });

  it('sends the reason when filled', async () => {
    const user = userEvent.setup();
    renderDialog();
    mockApiFetch.mockResolvedValue(created);
    await fillValidForm(user);
    await user.type(screen.getByLabelText(/سبب الإنشاء/), 'Second admin for the platform');
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    await vi.waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
        method: 'POST',
        body: expect.objectContaining({ reason: 'Second admin for the platform' }),
      }),
    );
  });

  it('a 409 EMAIL_ALREADY_EXISTS shows the friendly message and keeps the dialog open', async () => {
    const user = userEvent.setup();
    const { onCreated } = renderDialog();
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    expect(await screen.findByText('البريد الإلكتروني ده مسجَّل قبل كده.')).toBeTruthy();
    expect(screen.getByText('إضافة سوبر أدمن')).toBeTruthy();
    expect(onCreated).not.toHaveBeenCalled();
  });

  it('a 409 PHONE_ALREADY_EXISTS shows the friendly message', async () => {
    const user = userEvent.setup();
    renderDialog();
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This phone number is already registered.', {
        code: 'PHONE_ALREADY_EXISTS',
        message: 'This phone number is already registered.',
      }),
    );
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    expect(await screen.findByText('رقم الهاتف ده مسجَّل قبل كده.')).toBeTruthy();
  });

  it('a 400 VALIDATION_ERROR shows the friendly message', async () => {
    const user = userEvent.setup();
    renderDialog();
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'Email, phone number, password, and full name are required.', {
        code: 'VALIDATION_ERROR',
        message: 'Email, phone number, password, and full name are required.',
      }),
    );
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    expect(await screen.findByText('الخادم رفض البيانات. راجع الحقول وحاول تاني.')).toBeTruthy();
  });

  it('an unknown error falls back to the raw backend message', async () => {
    const user = userEvent.setup();
    renderDialog();
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Something broke.'));
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء سوبر أدمن' }));
    expect(await screen.findByText('Something broke.')).toBeTruthy();
  });

  it('the dialog scope is the dialog: the cancel button is inside it', async () => {
    renderDialog();
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByRole('button', { name: 'إلغاء' })).toBeTruthy();
  });
});
