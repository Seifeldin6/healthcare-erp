import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useLocation } from 'react-router-dom';
import { renderWithProviders } from '@/test/render';
import { DeskSection, dayEndIso, dayStartIso, nextDayStartIso, useUrlPage } from './deskUi';

function PageProbe() {
  const [page, setPage] = useUrlPage();
  const loc = useLocation();
  return (
    <DeskSection id="probe" title="الورديات" actions={<button type="button" onClick={() => setPage(page + 1)}>التالي</button>}>
      <output data-testid="page">{page}</output>
      <output data-testid="search">{loc.search}</output>
      <button type="button" onClick={() => setPage(1)}>الأولى</button>
    </DeskSection>
  );
}

describe('deskUi', () => {
  it('converts local days to ISO bounds and rejects bad input', () => {
    const start = dayStartIso('2026-12-12');
    const end = dayEndIso('2026-12-12');
    const next = nextDayStartIso('2026-12-12');
    expect(start).toBeDefined();
    expect(new Date(end!).getTime() - new Date(start!).getTime()).toBe(86_400_000 - 1);
    expect(new Date(next!).getTime()).toBe(new Date(end!).getTime() + 1);
    expect(dayStartIso('')).toBeUndefined();
    expect(dayEndIso('12/12/2026')).toBeUndefined();
    expect(nextDayStartIso('2026-13-45')).toBeUndefined();
  });

  it('renders a labelled section and keeps the page in the URL', async () => {
    const user = userEvent.setup();
    renderWithProviders(<PageProbe />, { route: '/x?keep=1&page=2' });
    expect(screen.getByRole('region', { name: 'الورديات' })).toBeTruthy();
    expect(screen.getByRole('heading', { level: 2, name: 'الورديات' })).toBeTruthy();
    expect(screen.getByTestId('page').textContent).toBe('2');
    await user.click(screen.getByRole('button', { name: 'التالي' }));
    expect(screen.getByTestId('search').textContent).toBe('?keep=1&page=3');
    await user.click(screen.getByRole('button', { name: 'الأولى' }));
    expect(screen.getByTestId('search').textContent).toBe('?keep=1');
  });
});
