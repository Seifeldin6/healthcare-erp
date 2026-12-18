import { useEffect, useMemo, type ReactNode } from 'react';
import { CssBaseline, ThemeProvider, createTheme } from '@mui/material';
import createCache from '@emotion/cache';
import { CacheProvider } from '@emotion/react';
import { prefixer } from 'stylis';
import rtlPlugin from 'stylis-plugin-rtl';
import { QueryClientProvider } from '@tanstack/react-query';
import { I18nextProvider } from 'react-i18next';
import i18n from '@/shared/i18n';
import { queryClient } from '@/shared/api/queryClient';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { EntitlementsProvider } from '@/features/access-control/components/EntitlementsProvider';
import { createAppTheme } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';

// Emotion cache keys may only contain lowercase letters and '-' — no
// digits at all, so the keys stay 'merp-ltr' / 'merp-rtl' as in the old project.
const cacheLtr = createCache({ key: 'merp-ltr' });
const cacheRtl = createCache({ key: 'merp-rtl', stylisPlugins: [prefixer, rtlPlugin] });

export function AppProviders({ children }: { children: ReactNode }) {
  const { direction, language, mode } = useUiStore();
  const theme = useMemo(() => {
    const base = createAppTheme(mode, direction);
    if (direction !== 'rtl') return base;
    // Built-in MUI texts (Autocomplete's "No options", "Loading…") in Arabic.
    return createTheme(base, {
      components: {
        MuiAutocomplete: {
          defaultProps: { noOptionsText: 'لا توجد نتائج', loadingText: 'جارٍ التحميل…', clearText: 'مسح', openText: 'فتح', closeText: 'إغلاق' },
        },
      },
    });
  }, [mode, direction]);

  useEffect(() => {
    document.documentElement.dir = direction;
    document.documentElement.lang = language;
  }, [direction, language]);

  return (
    <I18nextProvider i18n={i18n}>
      <CacheProvider value={direction === 'rtl' ? cacheRtl : cacheLtr}>
        <ThemeProvider theme={theme}>
          <CssBaseline />
          <QueryClientProvider client={queryClient}>
            <ToastProvider>
              {/* Entitlements live above the router: the /app shell reads
                  them from context, and the provider replaces the whole app
                  with a loading/error screen while they are unknown. It only
                  fetches while a session exists (see the provider). */}
              <EntitlementsProvider>{children}</EntitlementsProvider>
            </ToastProvider>
          </QueryClientProvider>
        </ThemeProvider>
      </CacheProvider>
    </I18nextProvider>
  );
}
