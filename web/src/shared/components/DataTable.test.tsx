import { describe, expect, it } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { renderWithProviders } from '@/test/render';
import { DataTable, type Column } from './DataTable';

interface Row {
  id: string;
  name: string;
  at: string;
}

const rows: Row[] = [
  { id: 'a', name: 'أول', at: '2026-11-29T10:00:00Z' },
  { id: 'b', name: 'ثاني', at: '2026-11-30T10:00:00Z' },
];

const columns: Column<Row>[] = [
  { id: 'name', header: 'الاسم', render: (r) => r.name },
  {
    id: 'at',
    header: 'الوقت',
    sortValue: (r) => Date.parse(r.at),
    render: (r) => r.at,
  },
];

describe('DataTable', () => {
  it('renders rows as a table and sorts the loaded rows client-side', async () => {
    const user = userEvent.setup();
    renderWithProviders(
      <DataTable columns={columns} rows={rows} getRowId={(r) => r.id} defaultSort={{ id: 'at', dir: 'desc' }} />,
    );

    const dataRows = () => screen.getAllByRole('row').slice(1);
    expect(dataRows()[0]?.textContent).toContain('ثاني');
    expect(dataRows()[1]?.textContent).toContain('أول');

    await user.click(screen.getByRole('button', { name: 'الوقت' }));
    expect(dataRows()[0]?.textContent).toContain('أول');
    expect(dataRows()[1]?.textContent).toContain('ثاني');
  });

  it('shows the empty state when there are no rows', async () => {
    renderWithProviders(
      <DataTable
        columns={columns}
        rows={[]}
        getRowId={(r) => r.id}
        emptyTitle="مفيش بيانات"
        emptyDescription="جرّب تاني."
      />,
    );

    expect(await screen.findByText('مفيش بيانات')).toBeTruthy();
    expect(screen.getByText('جرّب تاني.')).toBeTruthy();
  });

  it('shows the error state with retry', async () => {
    const user = userEvent.setup();
    let retried = false;
    renderWithProviders(
      <DataTable
        columns={columns}
        rows={undefined}
        getRowId={(r) => r.id}
        error
        onRetry={() => {
          retried = true;
        }}
      />,
    );

    await user.click(await screen.findByRole('button', { name: 'إعادة المحاولة' }));
    expect(retried).toBe(true);
  });

  it('renders mobile cards below the md breakpoint', async () => {
    const originalMatchMedia = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: query.includes('max-width'),
      media: query,
      onchange: null,
      addListener() {},
      removeListener() {},
      addEventListener() {},
      removeEventListener() {},
      dispatchEvent: () => false,
    })) as unknown as typeof window.matchMedia;
    try {
      renderWithProviders(
        <DataTable
          columns={columns}
          rows={rows}
          getRowId={(r) => r.id}
          renderCard={(r) => <span>بطاقة {r.name}</span>}
        />,
      );

      expect(await screen.findByText('بطاقة أول')).toBeTruthy();
      expect(screen.getByText('بطاقة ثاني')).toBeTruthy();
      expect(screen.queryByRole('table')).toBeNull();
    } finally {
      window.matchMedia = originalMatchMedia;
    }
  });
});
