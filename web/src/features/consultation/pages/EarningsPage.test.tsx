import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import { renderWithProviders } from '@/test/render';
import { EarningsPage } from './EarningsPage';

describe('EarningsPage', () => {
  it('shows the honest not-computed note — no fake earnings', async () => {
    renderWithProviders(<EarningsPage />);

    expect(await screen.findByText('الأرباح')).toBeTruthy();
    expect(screen.getByText('أتعاب استشاراتك المكتملة.')).toBeTruthy();
    expect(screen.getByText(/الباك اند لسه مش بيحسب الأرباح/)).toBeTruthy();
    expect(screen.queryByText(/ج\.م\./)).toBeNull();
  });
});
