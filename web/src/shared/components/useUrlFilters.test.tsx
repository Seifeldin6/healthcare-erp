import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useLocation } from 'react-router-dom';
import { renderWithProviders } from '@/test/render';
import { useUrlFilters } from './useUrlFilters';
import { FilterChip } from './FilterChip';
import { FilterBar } from './FilterBar';

function Probe() {
  const { filters, setFilter, clear, activeCount } = useUrlFilters({ status: 'all', ward: [] as string[], mine: false, min: 0 }, { resetOnChange: ['page'] });
  const loc = useLocation();
  return (
    <FilterBar direction="row" onClear={clear} canClear={activeCount > 0} clearLabel="مسح">
      <FilterChip label="متاح" count={3} selected={filters.status === 'free'} onClick={() => setFilter('status', 'free')} indicator="dot" tone="success" />
      <FilterChip label="الكل" selected={filters.status === 'all'} onClick={() => setFilter('status', 'all')} />
      <FilterChip label="جناح" onClick={() => setFilter('ward', ['A', 'B'])} />
      <output data-testid="search">{loc.search}</output>
      <output data-testid="state">{JSON.stringify(filters)}</output>
    </FilterBar>
  );
}

describe('useUrlFilters + FilterChip + FilterBar', () => {
  it('reads typed values from the URL', async () => {
    renderWithProviders(<Probe />, { route: '/x?status=free&ward=A&ward=B&mine=true&min=5&page=3' });
    expect(JSON.parse((await screen.findByTestId('state')).textContent ?? '')).toEqual({ status: 'free', ward: ['A', 'B'], mine: true, min: 5 });
    expect(screen.getByRole('button', { name: /متاح/ }).getAttribute('aria-pressed')).toBe('true');
    expect(screen.getByRole('button', { name: 'الكل' }).getAttribute('aria-pressed')).toBe('false');
  });

  it('writes changes to the URL, drops defaults and reset params, and clears', async () => {
    const user = userEvent.setup();
    renderWithProviders(<Probe />, { route: '/x?page=2&keep=1' });
    const search = () => screen.getByTestId('search').textContent ?? '';
    expect(screen.queryByRole('button', { name: 'مسح' })).toBeNull();

    await user.click(screen.getByRole('button', { name: /متاح/ }));
    expect(search()).toBe('?keep=1&status=free');
    await user.click(screen.getByRole('button', { name: 'جناح' }));
    expect(search()).toBe('?keep=1&status=free&ward=A&ward=B');

    await user.click(screen.getByRole('button', { name: 'الكل' }));
    expect(search()).toBe('?keep=1&ward=A&ward=B');

    await user.click(screen.getByRole('button', { name: 'مسح' }));
    expect(search()).toBe('?keep=1');
    expect(screen.queryByRole('button', { name: 'مسح' })).toBeNull();
  });
});
