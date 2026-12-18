import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import { Readout, ReadoutStrip } from './Readout';
import { PageHeader } from './PageHeader';

describe('Readout / ReadoutStrip', () => {
  it('renders label, value and unit, and a dash for a missing value', async () => {
    renderWithProviders(
      <ReadoutStrip aria-label="آخر قراءة" caption="آخر قراءة 10:42">
        <Readout label="التنفس" unit="/min" value={18} />
        <Readout label="الحرارة" unit="°C" value={null} />
        <Readout label="NEWS2" value={7} alarm testId="news" />
      </ReadoutStrip>,
    );
    const strip = await screen.findByRole('group', { name: 'آخر قراءة' });
    expect(strip.textContent).toContain('التنفس');
    expect(strip.textContent).toContain('/min');
    expect(strip.textContent).toContain('18');
    expect(strip.textContent).toContain('—');
    expect(screen.getByTestId('news').textContent).toContain('7');
  });
});

describe('PageHeader', () => {
  it('renders the title as the page heading with back link, meta grid and actions', async () => {
    renderWithProviders(
      <PageHeader
        title="طلب دخول"
        subtitle="تفاصيل"
        back={{ to: '/app/x', label: 'كل الطلبات' }}
        actions={<button type="button">تحديث</button>}
        meta={[
          { label: 'المكان', value: 'غرفة 204', emphasis: true },
          { label: 'الطبيب', value: 'د. سامي' },
        ]}
        tabs={<div role="tablist" aria-label="أقسام" />}
      />,
    );
    expect(await screen.findByRole('heading', { level: 1, name: 'طلب دخول' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'كل الطلبات' }).getAttribute('href')).toBe('/app/x');
    expect(screen.getByRole('button', { name: 'تحديث' })).toBeTruthy();
    expect(screen.getByText('المكان').tagName).toBe('DT');
    expect(screen.getByText('غرفة 204').tagName).toBe('DD');
    expect(screen.getByRole('tablist', { name: 'أقسام' })).toBeTruthy();
  });
});
