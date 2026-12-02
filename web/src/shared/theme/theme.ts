import { createTheme, type Theme } from '@mui/material/styles';
import type { Direction, ThemeMode } from '@/shared/types/common';

/**
 * Design system — the OLD project's teal + navy look, with dark mode
 * restored (2026-11-30 redesign, replacing the design-v2 blue).
 *
 * Palette (exact old-project tokens):
 * - Teal primary #0E8C99 (dark mode: tealLight #3DB8C4) on a dark navy
 *   sidebar (#0B2545 light mode, #08182E dark mode) and a white top bar.
 * - Light page background #F4F7FA, dark #0A1424.
 *
 * Professional polish (2026-12-02): cards get a soft shadow + larger
 * radius instead of a flat outline, inputs a subtle fill, tabs/chips/
 * dialogs a consistent rounded treatment, and tables a row hover — all
 * token-level, so every page picks it up with no per-page restyle.
 * No colour, label, or behaviour changes: the look only.
 *
 * Spacing discipline carried from the rebuild: every card keeps the same
 * 20px content padding (MuiCardContent override below).
 */
export const tokens = {
  navy: '#0B2545',
  navyDeep: '#071A33',
  sidebarDark: '#08182E',
  teal: '#0E8C99',
  tealLight: '#3DB8C4',
  sidebarWidth: 288,
} as const;

export function createAppTheme(mode: ThemeMode, direction: Direction): Theme {
  const dark = mode === 'dark';
  const fontLatin = '"IBM Plex Sans"';
  const fontArabic = '"IBM Plex Sans Arabic"';
  const family =
    direction === 'rtl'
      ? `${fontArabic}, ${fontLatin}, "Segoe UI", Tahoma, sans-serif`
      : `${fontLatin}, ${fontArabic}, "Segoe UI", Roboto, sans-serif`;

  return createTheme({
    direction,
    palette: {
      mode,
      primary: { main: dark ? tokens.tealLight : tokens.teal, contrastText: dark ? '#04202A' : '#FFFFFF' },
      secondary: { main: dark ? '#9DB7DB' : tokens.navy },
      success: { main: dark ? '#4CC38A' : '#1E8E5A' },
      warning: { main: dark ? '#F0B54A' : '#B7791F' },
      error: { main: dark ? '#F28B82' : '#C0392B' },
      info: { main: dark ? '#6FB3F2' : '#2467B3' },
      background: dark
        ? { default: '#0A1424', paper: '#101D33' }
        : { default: '#F4F7FA', paper: '#FFFFFF' },
      text: dark
        ? { primary: '#E8EEF8', secondary: '#A9B8CF' }
        : { primary: '#12233D', secondary: '#5B6B82' },
      divider: dark ? 'rgba(154,171,196,0.2)' : '#E1E7EF',
    },
    shape: { borderRadius: 10 },
    typography: {
      fontFamily: family,
      body1: { lineHeight: direction === 'rtl' ? 1.7 : 1.55 },
      body2: { lineHeight: direction === 'rtl' ? 1.65 : 1.5 },
      h4: { fontWeight: 650, fontSize: '1.75rem', lineHeight: direction === 'rtl' ? 1.5 : 1.3, letterSpacing: direction === 'rtl' ? 0 : '-0.015em' },
      h5: { fontWeight: 650, fontSize: '1.35rem', lineHeight: direction === 'rtl' ? 1.5 : 1.35 },
      h6: { fontWeight: 650, fontSize: '1.1rem', lineHeight: direction === 'rtl' ? 1.6 : 1.4 },
      subtitle1: { fontWeight: 500 },
      subtitle2: { fontWeight: 500, fontSize: '0.875rem' },
      button: { textTransform: 'none', fontWeight: 600 },
    },
    components: {
      MuiCssBaseline: {
        styleOverrides: {
          body: { fontVariantNumeric: 'tabular-nums' },
          '*:focus-visible': { outline: `2px solid ${dark ? tokens.tealLight : tokens.teal}`, outlineOffset: 2 },
        },
      },
      MuiButton: {
        defaultProps: { disableElevation: true },
        styleOverrides: { root: { borderRadius: 10, paddingInline: 20, minHeight: 40 } },
      },
      MuiPaper: { styleOverrides: { root: { backgroundImage: 'none' } } },
      // Cards: a soft shadow + larger radius in light mode (the flat
      // outline read as unfinished); dark mode stays flat with a
      // slightly lighter hairline, since shadows do not read on dark.
      MuiCard: {
        defaultProps: { variant: 'outlined' },
        styleOverrides: {
          root: {
            borderRadius: 16,
            borderColor: dark ? 'rgba(154,171,196,0.16)' : '#E6EBF1',
            boxShadow: dark ? 'none' : '0 1px 2px rgba(16,24,40,0.04), 0 2px 8px rgba(16,24,40,0.04)',
          },
        },
      },
      // One uniform card padding across the whole console (20px) —
      // no card gets the MUI default 16px/24px mix, so every card
      // edge lines up with the same grid.
      MuiCardContent: {
        styleOverrides: { root: { padding: 20, '&:last-child': { paddingBottom: 20 } } },
      },
      MuiLinearProgress: { styleOverrides: { root: { backgroundColor: dark ? 'rgba(154,171,196,0.18)' : '#E6ECF3' } } },
      MuiChip: {
        styleOverrides: {
          root: { borderRadius: 8, fontWeight: 600 },
          outlined: { borderColor: dark ? 'rgba(154,171,196,0.35)' : '#CBD5E1' },
        },
      },
      MuiTableCell: {
        styleOverrides: {
          root: { paddingBlock: 14, fontSize: 14 },
          head: { fontWeight: 600, fontSize: 13, color: dark ? '#B4C2D8' : '#4A5A71', backgroundColor: dark ? '#0D1829' : '#F8FAFC' },
        },
      },
      MuiTableRow: {
        styleOverrides: { root: { '&:hover': { backgroundColor: dark ? 'rgba(154,171,196,0.06)' : '#F8FAFC' } } },
      },
      // Inputs: a subtle fill so fields read as fields on white cards,
      // turning solid on focus.
      MuiOutlinedInput: {
        styleOverrides: {
          root: {
            borderRadius: 10,
            backgroundColor: dark ? 'rgba(255,255,255,0.04)' : '#F8FAFC',
            '&.Mui-focused': { backgroundColor: dark ? 'rgba(255,255,255,0.06)' : '#FFFFFF' },
          },
        },
      },
      MuiTabs: {
        styleOverrides: { indicator: { height: 3, borderRadius: '3px 3px 0 0' } },
      },
      MuiTab: {
        styleOverrides: { root: { textTransform: 'none', fontWeight: 600, fontSize: 14, minHeight: 46, '&.Mui-selected': { fontWeight: 700 } } },
      },
      MuiAlert: { styleOverrides: { root: { borderRadius: 10 } } },
      MuiDialog: { styleOverrides: { paper: { borderRadius: 16 } } },
      MuiMenu: {
        styleOverrides: {
          paper: {
            borderRadius: 12,
            boxShadow: dark ? 'none' : '0 4px 16px rgba(16,24,40,0.10)',
          },
        },
      },
      // The availability toggle: the selected side gets a teal tint so
      // the current state is unmistakable (MUI's default is barely visible).
      MuiToggleButton: {
        styleOverrides: {
          root: {
            borderRadius: 10,
            textTransform: 'none',
            fontWeight: 600,
            '&.Mui-selected': {
              backgroundColor: dark ? 'rgba(61,184,196,0.22)' : 'rgba(14,140,153,0.12)',
              color: dark ? tokens.tealLight : tokens.teal,
              '&:hover': { backgroundColor: dark ? 'rgba(61,184,196,0.28)' : 'rgba(14,140,153,0.16)' },
            },
          },
        },
      },
    },
  });
}
