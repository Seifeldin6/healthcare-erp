import type { ReactElement } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, type RenderOptions } from '@testing-library/react';
import { I18nextProvider } from 'react-i18next';
import { MemoryRouter, type InitialEntry } from 'react-router-dom';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { ThemeProvider } from '@mui/material/styles';
import { createAppTheme } from '@/shared/theme/theme';

/** The app's own theme (custom palette keys), built once for all tests. */
const testTheme = createAppTheme('light', 'rtl');

interface RenderWithProvidersOptions extends Omit<RenderOptions, 'wrapper'> {
  route?: InitialEntry;
}

/**
 * Test render: a fresh QueryClient per test (no cache leaks), MemoryRouter,
 * i18n (Arabic by default, like the app), the app theme (components read
 * its custom palette keys) and the toast provider. No RTL cache in jsdom.
 */
export function renderWithProviders(ui: ReactElement, { route = '/', ...options }: RenderWithProvidersOptions = {}) {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
  return render(
    <ThemeProvider theme={testTheme}>
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={queryClient}>
        <ToastProvider>
          <MemoryRouter initialEntries={[route]}>{ui}</MemoryRouter>
        </ToastProvider>
      </QueryClientProvider>
    </I18nextProvider>
    </ThemeProvider>,
    options,
  );
}
