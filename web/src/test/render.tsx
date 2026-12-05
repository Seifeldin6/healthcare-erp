import type { ReactElement } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, type RenderOptions } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { MemoryRouter, type InitialEntry } from 'react-router-dom';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';

interface RenderWithProvidersOptions extends Omit<RenderOptions, 'wrapper'> {
  route?: InitialEntry;
}

/**
 * Test render: a fresh QueryClient per test (no cache leaks), MemoryRouter,
 * i18n (Arabic by default, like the app) and the toast provider. MUI works
 * with its default theme here — no ThemeProvider/RTL cache needed in jsdom.
 */
export function renderWithProviders(ui: ReactElement, { route = '/', ...options }: RenderWithProvidersOptions = {}) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ToastProvider>
          <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>
    </I18nextProvider>,
    options,
  );
}
