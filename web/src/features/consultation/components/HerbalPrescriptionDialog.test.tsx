import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '@/test/render';
import { useUiStore } from '@/app/store/uiStore';
import { HerbalPrescriptionDialog } from './HerbalPrescriptionDialog';

function renderDialog(onConfirm = vi.fn()) {
  const utils = renderWithProviders(
    <HerbalPrescriptionDialog open loading={false} onClose={() => undefined} onConfirm={onConfirm} />,
  );
  return { ...utils, onConfirm };
}

async function addMedicine(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole('button', { name: 'إضافة دواء' }));
}

describe('HerbalPrescriptionDialog', () => {
  it('blocks submit with no medicines and sends nothing', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();

    await user.click(screen.getByRole('button', { name: 'إصدار الوصفة' }));
    expect(await screen.findByText('ضيف دواء واحد على الأقل.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('has no catalog search — every field is typed free text', () => {
    renderDialog();
    expect(screen.queryByRole('combobox')).toBeNull();
    expect(screen.queryByLabelText('ابحث عن دواء…')).toBeNull();
    expect(screen.getByRole('button', { name: 'إضافة دواء' })).toBeTruthy();
  });

  it('add-medicine appends a typed row', async () => {
    const user = userEvent.setup();
    renderDialog();

    await addMedicine(user);
    expect(screen.getByLabelText('اسم الدواء')).toBeTruthy();
    expect(screen.getByLabelText('الجرعة')).toBeTruthy();
    expect(screen.getByLabelText('طريقة التحضير')).toBeTruthy();
  });

  it('requires a name, dosage and preparation per medicine', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();

    await addMedicine(user);
    await user.click(screen.getByRole('button', { name: 'إصدار الوصفة' }));
    expect(await screen.findByText('اسم الدواء مطلوب.')).toBeTruthy();
    expect(await screen.findByText('الجرعة مطلوبة.')).toBeTruthy();
    expect(await screen.findByText('طريقة التحضير مطلوبة.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('blocks submit when a medicine has no name', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();

    await addMedicine(user);
    await user.type(screen.getByLabelText('الجرعة'), '1 tsp');
    await user.type(screen.getByLabelText('طريقة التحضير'), 'Boil in water');
    await user.click(screen.getByRole('button', { name: 'إصدار الوصفة' }));

    expect(await screen.findByText('اسم الدواء مطلوب.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('blocks durationDays <= 0', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();

    await addMedicine(user);
    await user.type(screen.getByLabelText('اسم الدواء'), 'بابونج');
    await user.type(screen.getByLabelText('الجرعة'), '1 tsp');
    await user.type(screen.getByLabelText('طريقة التحضير'), 'Boil in water');
    const duration = screen.getByLabelText('مدة الوصفة (أيام)') as HTMLInputElement;
    await user.clear(duration);
    await user.type(duration, '0');
    await user.click(screen.getByRole('button', { name: 'إصدار الوصفة' }));
    expect(await screen.findByText('مدة الوصفة لازم تكون عدد أيام أكبر من صفر.')).toBeTruthy();
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it('submits the medicines array with the duration (never the JSON string)', async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();

    await addMedicine(user);
    await user.type(screen.getByLabelText('اسم الدواء'), 'بابونج');
    await user.type(screen.getByLabelText('الجرعة'), '1 tsp');
    await user.type(screen.getByLabelText('طريقة التحضير'), 'Boil in water');
    await user.type(screen.getByLabelText('التكرار (اختياري)'), 'twice daily');
    const duration = screen.getByLabelText('مدة الوصفة (أيام)') as HTMLInputElement;
    await user.clear(duration);
    await user.type(duration, '7');
    await user.type(screen.getByLabelText('ملخص التشخيص (اختياري)'), 'صداع مزمن');

    await user.click(screen.getByRole('button', { name: 'إصدار الوصفة' }));

    await waitFor(() =>
      expect(onConfirm).toHaveBeenCalledWith({
        herbs: [
          {
            herbId: null,
            herbName: 'بابونج',
            dosage: '1 tsp',
            preparationInstructions: 'Boil in water',
            frequency: 'twice daily',
            durationDays: null,
          },
        ],
        durationDays: 7,
        clinicalDiagnosisSummary: 'صداع مزمن',
        drugHerbInteractionWarnings: null,
        dietaryAndLifestyleInstructions: null,
      }),
    );
  });

  it('removes a medicine row', async () => {
    const user = userEvent.setup();
    renderDialog();

    await addMedicine(user);
    await user.type(screen.getByLabelText('اسم الدواء'), 'بابونج');
    await addMedicine(user);
    const names = screen.getAllByLabelText('اسم الدواء');
    expect(names).toHaveLength(2);
    for (const field of names) {
      if ((field as HTMLInputElement).value === '') {
        await user.type(field, 'نعناع');
      }
    }
    await user.click(screen.getByRole('button', { name: 'حذف الدواء نعناع' }));
    expect(screen.getAllByLabelText('الجرعة')).toHaveLength(1);
    expect(screen.getByDisplayValue('بابونج')).toBeTruthy();
  });

  it('shows the honest medicine interaction hint', () => {
    renderDialog();
    expect(
      screen.getByText(/بيتفحص تفاعل الدواء بس لو الاسم المكتوب طابق دواء في الكتالوج/),
    ).toBeTruthy();
  });

  it('in English the add flow uses English labels and sends the typed name', async () => {
    const user = userEvent.setup();
    useUiStore.getState().setLanguage('en');
    try {
      const { onConfirm } = renderDialog();
      expect(screen.queryByRole('combobox')).toBeNull();
      await user.click(screen.getByRole('button', { name: 'Add a medicine' }));
      await user.type(screen.getByLabelText('Medicine name'), 'Chamomile');
      await user.type(screen.getByLabelText('Dosage'), '1 tsp');
      await user.type(screen.getByLabelText('Preparation instructions'), 'Boil in water');
      await user.click(screen.getByRole('button', { name: 'Issue prescription' }));
      await waitFor(() =>
        expect(onConfirm).toHaveBeenCalledWith(
          expect.objectContaining({
            herbs: [expect.objectContaining({ herbId: null, herbName: 'Chamomile' })],
          }),
        ),
      );
    } finally {
      useUiStore.getState().setLanguage('ar');
    }
  });
});
