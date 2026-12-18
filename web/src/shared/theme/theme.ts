import type { CSSProperties } from 'react';
import { createTheme, type Shadows, type Theme } from '@mui/material/styles';
import type { Direction, ThemeMode } from '@/shared/types/common';

/**
 * Design system: "precision instrument" (c-instrument, rev 2).
 *
 * The ERP borrows the look of a bedside monitor. Every page opens with a
 * pale Signal Blue "faceplate" band under a plain top bar, over one work
 * surface divided by headings and hairlines (not a stack of cards).
 *
 * Two themes, same token names:
 * - light ('light'): white surfaces, Signal Blue #0B5CAD.
 * - dark ('dark'): the eye-comfort deep-blue theme: soft slate-blue
 *   surfaces, off-white text, lighter blue #82B1E6. Never black or grey.
 *
 * Depth comes from tone (faceplate / surface / sunk), never from resting
 * shadows. One crisp shadow (plus a 1px border) is kept for real overlays:
 * menus, popovers, dialogs, drawers, snackbars. No gradients, no glows.
 *
 * Radius follows hierarchy: 0 for full-bleed bands, 6 for things you act
 * on or that frame one unit, 3 for badges and tags, 2 for indicators,
 * 10 for dialogs.
 *
 * RTL note: the app's RTL emotion cache runs stylis-plugin-rtl, which
 * flips physical values (left/right, `inset 3px 0 0` box-shadows,
 * translate X). So styles here are written in LTR terms and mirror
 * automatically. To pin a physical value, append `/* @noflip *\/` to the
 * value, e.g. `textAlign: 'right /* @noflip *\/'` (see numericAlignSx).
 */

/* ------------------------------------------------------------------ */
/* Raw colour tokens per mode                                          */
/* ------------------------------------------------------------------ */

interface ModeColors {
  // brand blue
  primary: string;
  primaryHover: string;
  primaryTint: string;
  primaryLine: string;
  primarySolid: string;
  primarySolidHover: string;
  onPrimarySolid: string;
  // surfaces
  chrome: string;
  sidebar: string;
  surface: string;
  sunk: string;
  faceplate: string;
  faceplateLine: string;
  // text
  text: string;
  text2: string;
  text3: string;
  // lines
  line: string;
  line2: string;
  frame: string;
  // interaction
  rowHover: string;
  selectedHover: string;
  controlBg: string;
  controlBorder: string;
  controlBorderHover: string;
  inputBorder: string;
  inputBorderHover: string;
  overlayBorder: string;
  tooltip: string;
  onTooltip: string;
  backdrop: string;
  overlayShadow: string;
  disabled: string;
  disabledBg: string;
  // status
  occupied: string;
  ok: string;
  okHover: string;
  okFill: string;
  okLine: string;
  okTint: string;
  okTintLine: string;
  warn: string;
  warnDot: string;
  warnFill: string;
  warnLine: string;
  warnTint: string;
  alarm: string;
  alarmHover: string;
  alarmSolid: string;
  onAlarmSolid: string;
  alarmTint: string;
  alarmLine: string;
  off: string;
  offFill: string;
  offHatch: string;
  reservedFill: string;
  reservedLine: string;
  infoTint: string;
  neutralTint: string;
  onSolid: string;
}

const light: ModeColors = {
  primary: '#0B1F4B',
  primaryHover: '#16306A',
  primaryTint: '#EEF2F8',
  primaryLine: '#C2CCE0',
  primarySolid: '#0B1F4B',
  primarySolidHover: '#1A3570',
  onPrimarySolid: '#FFFFFF',
  chrome: '#FFFFFF',
  surface: '#FFFFFF',
  sunk: '#F9FAFB',
  faceplate: '#FFFFFF',
  faceplateLine: '#EAECF0',
  text: '#101828',
  text2: '#475467',
  text3: '#667085',
  line: '#EAECF0',
  line2: '#F2F4F7',
  frame: '#D0D5DD',
  rowHover: '#F9FAFB',
  selectedHover: '#E3E8F2',
  controlBg: '#FFFFFF',
  controlBorder: '#D0D5DD',
  controlBorderHover: '#98A2B3',
  inputBorder: '#D0D5DD',
  inputBorderHover: '#98A2B3',
  overlayBorder: '#EAECF0',
  tooltip: '#101828',
  onTooltip: '#FFFFFF',
  backdrop: 'rgba(16, 24, 40, 0.45)',
  overlayShadow: '0 12px 16px -4px rgba(16, 24, 40, 0.10), 0 4px 6px -2px rgba(16, 24, 40, 0.05)',
  disabled: '#98A2B3',
  disabledBg: '#F2F4F7',
  occupied: '#0B1F4B',
  ok: '#067647',
  okHover: '#05603A',
  okFill: '#DCFAE6',
  okLine: '#75E0A7',
  okTint: '#ECFDF3',
  okTintLine: '#ABEFC6',
  warn: '#B54708',
  warnDot: '#F79009',
  warnFill: '#FEF0C7',
  warnLine: '#FEC84B',
  warnTint: '#FFFAEB',
  alarm: '#B42318',
  alarmHover: '#912018',
  alarmSolid: '#D92D20',
  onAlarmSolid: '#FFFFFF',
  alarmTint: '#FEF3F2',
  alarmLine: '#FECDCA',
  off: '#667085',
  offFill: '#F2F4F7',
  offHatch: '#E4E7EC',
  reservedFill: '#EFF4FF',
  reservedLine: '#84ADFF',
  infoTint: '#EFF8FF',
  neutralTint: '#F2F4F7',
  onSolid: '#FFFFFF',
  sidebar: '#F8F9FB',
};

/** The approved eye-comfort deep-blue theme (soft slate-blue, off-white text). */
const blue: ModeColors = {
  primary: '#82B1E6',
  primaryHover: '#9CC2EC',
  primaryTint: '#243A59',
  primaryLine: '#40597E',
  primarySolid: '#6A9FDB',
  primarySolidHover: '#82B1E6',
  onPrimarySolid: '#0F1828',
  chrome: '#151E2E',
  surface: '#192232',
  sunk: '#1D2739',
  faceplate: '#1F2C42',
  faceplateLine: '#2F3F5A',
  text: '#D9E1EC',
  text2: '#A8B5C7',
  text3: '#8A98AC',
  line: '#2B384D',
  line2: '#222D40',
  frame: '#3A4A64',
  rowHover: '#1F2A3D',
  selectedHover: '#2A4466',
  controlBg: '#1C2638',
  controlBorder: '#3E4D66',
  controlBorderHover: '#566A88',
  inputBorder: '#3E4D66',
  inputBorderHover: '#566A88',
  overlayBorder: '#3A4A64',
  tooltip: '#2F3D55',
  onTooltip: '#E6ECF3',
  backdrop: 'rgba(8, 12, 20, 0.62)',
  overlayShadow: '0 12px 32px -8px rgba(5, 9, 16, 0.6)',
  disabled: '#5E6C82',
  disabledBg: '#222D40',
  occupied: '#82B1E6',
  ok: '#73C69C',
  okHover: '#8FD3AF',
  okFill: '#1C3532',
  okLine: '#356A56',
  okTint: '#1C3532',
  okTintLine: '#356A56',
  warn: '#E2BE7C',
  warnDot: '#D3A552',
  warnFill: '#352F23',
  warnLine: '#76603A',
  warnTint: '#342F24',
  alarm: '#EE9AA1',
  alarmHover: '#F3B4B9',
  alarmSolid: '#C9505B',
  onAlarmSolid: '#FBF1F2',
  alarmTint: '#36242E',
  alarmLine: '#76404C',
  off: '#93A0B2',
  offFill: '#1D2739',
  offHatch: '#2B384D',
  reservedFill: '#1F2F48',
  reservedLine: '#6F95C4',
  infoTint: '#21324D',
  neutralTint: '#212C3F',
  onSolid: '#0F1828',
  sidebar: '#151E2E',
};

/** Raw colour tokens for each ThemeMode ('dark' = the deep-blue theme). Prefer `theme.palette.*` in components. */
export const modeColors: Record<ThemeMode, ModeColors> = { light, dark: blue };

/* ------------------------------------------------------------------ */
/* Palette augmentation                                                */
/* ------------------------------------------------------------------ */

/** Structural surfaces and control colours. Same keys in both modes. */
export interface SurfacePalette {
  /** Sidebar + top bar background (white / #151E2E). */
  chrome: string;
  /** Navigation sidebar background (#F8F9FB / #151E2E). */
  sidebar: string;
  /** The page-header band every page opens with (#EBF2FA / #1F2C42). */
  faceplate: string;
  /** Rules inside and under the faceplate (#C9D9EC / #2F3F5A). */
  faceplateLine: string;
  /** Third tone: table headers, date-group rows, docked panels (#F6F8FB / #1D2739). */
  sunk: string;
  /** Border of a framed unit: room frame, monitor strip (#C6D0DB / #3A4A64). */
  frame: string;
  /** Inner separators between cells / body rows (#ECEFF3 / #222D40). */
  line2: string;
  /** Hover background of body table rows (#F8FAFC / #1F2A3D). */
  rowHover: string;
  /** Hover background of a selected row / nav item (#D8E6F6 / #2A4466). */
  selectedHover: string;
  /** Blue hairline: info badges, reserved outline, segmented selected ring (#AFC8E6 / #40597E). */
  primaryLine: string;
  /** Background of solid primary controls (#0B5CAD / #6A9FDB). */
  primarySolid: string;
  /** Hover of solid primary controls (#094B8E / #82B1E6). */
  primarySolidHover: string;
  /** Text/icon on primarySolid (#FFFFFF / #0F1828). */
  onPrimarySolid: string;
  /** Background of outlined buttons (#FFFFFF / #1C2638). */
  controlBg: string;
  /** Border of outlined buttons (#C5CFDA / #3E4D66). */
  controlBorder: string;
  /** Hover border of outlined buttons (#9FAEBF / #566A88). */
  controlBorderHover: string;
  /** Border of text inputs (#BFC9D5 / #3E4D66). */
  inputBorder: string;
  /** 1px border on overlays: menus, dialogs, popovers (#DCE2E9 / #3A4A64). */
  overlayBorder: string;
  /** Tooltip background / text. */
  tooltip: string;
  onTooltip: string;
  /** The one overlay shadow (menus, dialogs, drawers). */
  overlayShadow: string;
}

/** Clinical / bed-state colours. Same keys in both modes. Red is for real alarms only. */
export interface StatusPalette {
  /** Occupied bed segment / dot (= primary blue). */
  occupied: string;
  /** Available / normal: text + dot (#16794F / #73C69C). */
  ok: string;
  /** Available bed fill (#DDF0E5 / #1C3532). */
  okFill: string;
  /** Available bed outline (#93C9AA / #356A56). */
  okLine: string;
  /** Soft success badge background / border. */
  okTint: string;
  okTintLine: string;
  /** Cleaning / caution text (#8A5300 / #E2BE7C). */
  warn: string;
  /** Cleaning diamond / caution dot (#C98A12 / #D3A552). */
  warnDot: string;
  /** Cleaning bed fill (#FBEBCB / #352F23). */
  warnFill: string;
  /** Caution outline (#E2BC74 / #76603A). */
  warnLine: string;
  /** Soft warning badge background (#FFF7E8 / #342F24). */
  warnTint: string;
  /** Alarm text and indicator (#BC2430 / #EE9AA1). */
  alarm: string;
  /** Solid alarm fill: notification counts, high-band segments (#BC2430 / #C9505B). */
  alarmSolid: string;
  /** Text on alarmSolid (#FFFFFF / #FBF1F2). */
  onAlarmSolid: string;
  /** Open-alert row / NEWS2 cell tint (#FDF1F2 / #36242E). */
  alarmTint: string;
  /** Alarm outline (#EDB3B8 / #76404C). */
  alarmLine: string;
  /** Out-of-service indicator (#6E7A88 / #93A0B2). */
  off: string;
  /** Out-of-service hatch: base + stripe colours. */
  offFill: string;
  offHatch: string;
  /** Reserved bed fill (#F1F6FC / #1F2F48) and dashed inner outline. */
  reservedFill: string;
  reservedLine: string;
  /** Soft info badge background (#F1F6FC / #21324D). */
  infoTint: string;
  /** Soft neutral badge background (#F4F6F8 / #212C3F). */
  neutralTint: string;
}

declare module '@mui/material/styles' {
  interface Palette {
    surface: SurfacePalette;
    status: StatusPalette;
  }
  interface PaletteOptions {
    surface?: SurfacePalette;
    status?: StatusPalette;
  }
  interface TypographyVariants {
    readout: CSSProperties;
  }
  interface TypographyVariantsOptions {
    readout?: CSSProperties;
  }
}

declare module '@mui/material/Typography' {
  interface TypographyPropsVariantOverrides {
    readout: true;
  }
}

/* ------------------------------------------------------------------ */
/* Typography helpers                                                  */
/* ------------------------------------------------------------------ */

/** Archivo first so every Latin character and digit comes from it; Arabic falls through to Noto. */
export const fontStack = '"Archivo", "Noto Sans Arabic", system-ui, sans-serif';
/** Arabic-first stack, used for Arabic page titles (Noto's word spacing). */
export const fontStackArabic = '"Noto Sans Arabic", "Archivo", system-ui, sans-serif';

/** Tabular, lining figures in the Archivo face: codes, file numbers, times, table numbers. */
export const numericSx = {
  fontFamily: fontStack,
  fontVariantNumeric: 'tabular-nums lining-nums',
} as const;

/**
 * Instrument readout numerals (monitor strip, occupancy figure): Archivo
 * semi-condensed (stretch 88%), weight 500, tabular lining. Pair with a
 * size, e.g. `{ ...readoutSx, fontSize: tokens.readoutSize.lg }`.
 */
export const readoutSx = {
  fontFamily: fontStack,
  fontStretch: '88%',
  fontWeight: 500,
  fontVariantNumeric: 'tabular-nums lining-nums',
  letterSpacing: '-0.01em',
  lineHeight: 1.1,
} as const;

/** The unit beside a readout ("%", "mmHg"): 11.5px tertiary text. */
export const readoutUnitSx = {
  fontFamily: fontStack,
  fontSize: 11.5,
  fontWeight: 400,
  color: 'text.disabled',
  fontStretch: '100%',
} as const;

/** Digits inside Arabic running text: slightly lighter and smaller so they sit with Noto's colour. */
export const inlineNumSx = {
  fontFamily: fontStack,
  fontWeight: 450,
  fontSize: '0.96em',
  fontVariantNumeric: 'tabular-nums lining-nums',
} as const;

/** Codes, ranges and IDs inside RTL text (IP-2612-0417, 1–10, 11/15). */
export const ltrIsolateSx = {
  direction: 'ltr',
  unicodeBidi: 'isolate',
  display: 'inline-block',
} as const;

/**
 * Numeric table columns: physical right in BOTH directions so ones digits
 * line up. The `@noflip` comment keeps stylis-plugin-rtl from mirroring it.
 */
export const numericAlignSx = {
  textAlign: 'right /* @noflip */',
} as const;

/* ------------------------------------------------------------------ */
/* Layout tokens                                                       */
/* ------------------------------------------------------------------ */

export const tokens = {
  /** Sidebar width in px (number: use as `width: tokens.sidebarWidth`). */
  sidebarWidth: 264,
  /** Top bar (and sidebar brand row) height in px. */
  topBarHeight: 56,
  /**
   * Horizontal page padding shared by the shell, the PageHeader faceplate
   * and the work surface. Strings with units on purpose: MUI multiplies
   * bare numbers in padding/margin keys by the spacing unit.
   * Use as `px: tokens.pagePadX` / `mx: tokens.pagePadXNegative`.
   */
  pagePadX: { xs: '16px', md: '28px' },
  /** Negative of pagePadX: lets a full-bleed band escape the page padding. */
  pagePadXNegative: { xs: '-16px', md: '-28px' },
  /** Space above the page content (faceplate top padding / work surface top). */
  pagePadTop: '16px',
  /** Space below the page content. */
  pagePadBottom: '24px',
  /** Vertical gap between sections on the work surface. */
  sectionGap: '20px',
  /** Under this width the registry's docked panel becomes a Drawer. */
  dockBreakpoint: 1100,
  /** Radii by hierarchy (strings, safe in any sx key). */
  radius: '6px',
  radiusSm: '3px',
  radiusXs: '2px',
  radiusLg: '10px',
  /** Readout figure sizes (px). */
  readoutSize: { sm: 22, md: 28, lg: 32, xl: 36 },

  // ---- Deprecated: names kept from the old teal/navy theme so existing
  // imports keep compiling. They map to the new palette; prefer
  // theme.palette.* (which follows light/blue mode) in new code.
  /** @deprecated use theme.palette.text.primary */
  navy: '#18222F',
  /** @deprecated use theme.palette.surface.chrome */
  navyDeep: '#151E2E',
  /** @deprecated use theme.palette.surface.chrome */
  sidebarDark: '#151E2E',
  /** @deprecated use theme.palette.primary.main */
  teal: '#0B5CAD',
  /** @deprecated use theme.palette.primary.main (blue mode value) */
  tealLight: '#82B1E6',
  /** @deprecated use theme.palette.primary.dark */
  blueDeep: '#094B8E',
  /** @deprecated use theme.palette.surface.faceplate */
  skyTint: '#EBF2FA',
} as const;

/* ------------------------------------------------------------------ */
/* Theme                                                               */
/* ------------------------------------------------------------------ */

type ToneColor = 'primary' | 'secondary' | 'info' | 'success' | 'warning' | 'error';
const toneColors: ToneColor[] = ['primary', 'secondary', 'info', 'success', 'warning', 'error'];

interface Tone {
  text: string;
  tint: string;
  line: string;
  solid: string;
  solidHover: string;
  onSolid: string;
}

function tones(c: ModeColors): Record<ToneColor | 'default', Tone> {
  const isLight = c === light;
  const info: Tone = {
    text: c.primary,
    tint: c.infoTint,
    line: c.primaryLine,
    solid: c.primarySolid,
    solidHover: c.primarySolidHover,
    onSolid: c.onPrimarySolid,
  };
  const neutral: Tone = { text: c.text2, tint: c.neutralTint, line: c.line, solid: c.text2, solidHover: c.text, onSolid: c.surface };
  return {
    primary: info,
    info,
    secondary: neutral,
    default: neutral,
    success: { text: c.ok, tint: c.okTint, line: c.okTintLine, solid: c.ok, solidHover: c.okHover, onSolid: c.onSolid },
    warning: {
      text: c.warn,
      tint: c.warnTint,
      line: c.warnLine,
      solid: c.warnDot,
      solidHover: isLight ? '#B57B0E' : '#E2BE7C',
      onSolid: isLight ? c.text : c.onSolid,
    },
    error: {
      text: c.alarm,
      tint: c.alarmTint,
      line: c.alarmLine,
      solid: c.alarmSolid,
      solidHover: isLight ? c.alarmHover : '#D4646E',
      onSolid: c.onAlarmSolid,
    },
  };
}

export function createAppTheme(mode: ThemeMode, direction: Direction): Theme {
  const dark = mode === 'dark';
  const c = dark ? blue : light;
  const tone = tones(c);
  const rtl = direction === 'rtl';

  const lh = {
    body1: rtl ? 1.7 : 1.5,
    body2: rtl ? 1.65 : 1.5,
    caption: rtl ? 1.6 : 1.4,
    heading: rtl ? 1.45 : 1.3,
  };
  // Page titles: Noto first in Arabic (as in the mockups); Archivo 650 in English.
  const pageTitle = rtl
    ? { fontFamily: fontStackArabic, fontWeight: 800, fontSize: '1.75rem', lineHeight: lh.heading, textWrap: 'balance' as const }
    : { fontFamily: fontStack, fontWeight: 800, fontSize: '1.75rem', lineHeight: 1.25, letterSpacing: '-0.015em', textWrap: 'balance' as const };

  // Resting elevations have no shadow; elevation 8+ (menus, popovers,
  // drawers, dialogs) gets the single crisp overlay shadow.
  const shadows = Array.from({ length: 25 }, (_, i) => (i >= 8 ? c.overlayShadow : 'none')) as Shadows;

  const overlayPaper = {
    border: `1px solid ${c.overlayBorder}`,
    boxShadow: c.overlayShadow,
    backgroundImage: 'none',
  };

  const tableCellPadX = 14;

  return createTheme({
    direction,
    focusVisible: true,
    palette: {
      mode,
      primary: { main: c.primary, dark: c.primaryHover, light: c.primaryTint, contrastText: c.onPrimarySolid },
      secondary: { main: c.text2, dark: c.text, light: c.neutralTint, contrastText: c.surface },
      info: { main: c.primary, dark: c.primaryHover, light: c.infoTint, contrastText: c.onPrimarySolid },
      success: { main: c.ok, dark: c.okHover, light: c.okFill, contrastText: c.onSolid },
      warning: { main: c.warnDot, dark: c.warn, light: c.warnFill, contrastText: dark ? c.onSolid : c.text },
      error: { main: c.alarm, dark: c.alarmHover, light: c.alarmTint, contrastText: dark ? c.onSolid : '#FFFFFF' },
      text: { primary: c.text, secondary: c.text2, disabled: c.text3 },
      divider: c.line,
      background: { default: c.surface, paper: c.surface },
      action: {
        hover: c.line2,
        selected: c.primaryTint,
        disabled: c.disabled,
        disabledBackground: c.disabledBg,
      },
      surface: {
        chrome: c.chrome,
        sidebar: c.sidebar,
        faceplate: c.faceplate,
        faceplateLine: c.faceplateLine,
        sunk: c.sunk,
        frame: c.frame,
        line2: c.line2,
        rowHover: c.rowHover,
        selectedHover: c.selectedHover,
        primaryLine: c.primaryLine,
        primarySolid: c.primarySolid,
        primarySolidHover: c.primarySolidHover,
        onPrimarySolid: c.onPrimarySolid,
        controlBg: c.controlBg,
        controlBorder: c.controlBorder,
        controlBorderHover: c.controlBorderHover,
        inputBorder: c.inputBorder,
        overlayBorder: c.overlayBorder,
        tooltip: c.tooltip,
        onTooltip: c.onTooltip,
        overlayShadow: c.overlayShadow,
      },
      status: {
        occupied: c.occupied,
        ok: c.ok,
        okFill: c.okFill,
        okLine: c.okLine,
        okTint: c.okTint,
        okTintLine: c.okTintLine,
        warn: c.warn,
        warnDot: c.warnDot,
        warnFill: c.warnFill,
        warnLine: c.warnLine,
        warnTint: c.warnTint,
        alarm: c.alarm,
        alarmSolid: c.alarmSolid,
        onAlarmSolid: c.onAlarmSolid,
        alarmTint: c.alarmTint,
        alarmLine: c.alarmLine,
        off: c.off,
        offFill: c.offFill,
        offHatch: c.offHatch,
        reservedFill: c.reservedFill,
        reservedLine: c.reservedLine,
        infoTint: c.infoTint,
        neutralTint: c.neutralTint,
      },
    },
    shape: { borderRadius: 6 },
    shadows,
    typography: {
      fontFamily: fontStack,
      fontSize: 14,
      fontWeightRegular: 400,
      fontWeightMedium: 500,
      fontWeightBold: 700,
      // Page title.
      h1: pageTitle,
      // Panel name (registry patient panel, dialog-level headings).
      h2: { fontWeight: 600, fontSize: '1.125rem', lineHeight: lh.heading },
      // Section / ward title.
      h3: { fontWeight: 600, fontSize: '1rem', lineHeight: lh.heading },
      // Existing pages use h4 as the page title, h5 for panel names and
      // key figures, h6 for section headings.
      h4: pageTitle,
      h5: { fontWeight: 600, fontSize: '1.125rem', lineHeight: lh.heading },
      h6: { fontWeight: 600, fontSize: '1rem', lineHeight: lh.heading },
      subtitle1: { fontWeight: 600, fontSize: '0.9375rem', lineHeight: lh.heading },
      subtitle2: { fontWeight: 600, fontSize: '0.875rem', lineHeight: lh.body2 },
      body1: { fontSize: '0.875rem', lineHeight: lh.body1 },
      body2: { fontSize: '0.84375rem', lineHeight: lh.body2 },
      caption: { fontSize: '0.75rem', lineHeight: lh.caption },
      // No all-caps, no tracking: hierarchy comes from weight and size.
      overline: { fontSize: '0.75rem', fontWeight: 500, lineHeight: lh.caption, textTransform: 'none', letterSpacing: 0 },
      button: { fontSize: '0.875rem', fontWeight: 600, textTransform: 'none', letterSpacing: 0 },
      readout: { ...readoutSx, fontSize: '2rem' },
    },
    components: {
      MuiCssBaseline: {
        styleOverrides: {
          html: { colorScheme: dark ? 'dark' : 'light' },
          body: {
            backgroundColor: c.surface,
            color: c.text,
            fontVariantNumeric: 'tabular-nums lining-nums',
            scrollbarColor: `${c.frame} transparent`,
          },
          '::selection': { backgroundColor: c.primaryLine, color: c.text },
          // Keyboard focus everywhere (MUI components get the same ring via theme.focusVisible).
          '*:focus-visible': { outline: `2px solid ${c.primary}`, outlineOffset: 2 },
          // Text fields show focus with their own 2px border instead.
          '.MuiInputBase-input:focus-visible, .MuiSelect-select:focus-visible': { outline: 'none' },
          'select option': { backgroundColor: c.surface, color: c.text },
          '@media (prefers-reduced-motion: reduce)': {
            '*, *::before, *::after': {
              animationDuration: '0.01ms !important',
              animationIterationCount: '1 !important',
              transitionDuration: '0.01ms !important',
              scrollBehavior: 'auto !important',
            },
          },
        },
      },

      MuiButtonBase: { defaultProps: { disableRipple: true } },

      /* ---------------- Buttons ---------------- */
      MuiButton: {
        defaultProps: { disableElevation: true },
        styleOverrides: {
          root: {
            borderRadius: 5,
            minHeight: 36,
            paddingBlock: 0,
            paddingInline: 16,
            whiteSpace: 'nowrap',
            boxShadow: 'none',
            backgroundImage: 'none',
            transition: 'background-color 120ms, border-color 120ms, color 120ms',
            '&:hover, &:active, &.Mui-focusVisible': { boxShadow: 'none' },
            '& .MuiButton-startIcon > *:nth-of-type(1), & .MuiButton-endIcon > *:nth-of-type(1)': { fontSize: 18 },
            variants: [
              // Solid primary: a lit key on the panel.
              {
                props: { variant: 'contained', color: 'primary' },
                style: {
                  backgroundColor: c.primarySolid,
                  color: c.onPrimarySolid,
                  fontWeight: 700,
                  '&:hover': { backgroundColor: c.primarySolidHover },
                },
              },
              // Outlined neutral (primary/inherit/secondary): ink text on a quiet border.
              ...(['primary', 'secondary', 'inherit'] as const).map((color) => ({
                props: { variant: 'outlined' as const, color },
                style: {
                  backgroundColor: c.controlBg,
                  borderColor: c.controlBorder,
                  color: c.text,
                  '& .MuiButton-startIcon, & .MuiButton-endIcon': { color: c.text2 },
                  '&:hover': { backgroundColor: c.controlBg, borderColor: c.controlBorderHover },
                },
              })),
              // Outlined status (e.g. warning for "discharge"): status text + status line.
              ...(['success', 'warning', 'error', 'info'] as const).map((color) => ({
                props: { variant: 'outlined' as const, color },
                style: {
                  backgroundColor: c.controlBg,
                  borderColor: tone[color].line,
                  color: tone[color].text,
                  '&:hover': { backgroundColor: tone[color].tint, borderColor: tone[color].text },
                },
              })),
              ...(['success', 'warning', 'error', 'info', 'secondary'] as const).map((color) => ({
                props: { variant: 'contained' as const, color },
                style: {
                  backgroundColor: tone[color].solid,
                  color: tone[color].onSolid,
                  '&:hover': { backgroundColor: tone[color].solidHover },
                },
              })),
              ...toneColors.map((color) => ({
                props: { variant: 'text' as const, color },
                style: {
                  color: tone[color].text,
                  '&:hover': { backgroundColor: color === 'secondary' ? c.line2 : tone[color].tint },
                },
              })),
            ],
          },
          text: { paddingInline: 8 },
          sizeSmall: { minHeight: 30, paddingInline: 10, fontSize: 13 },
          sizeLarge: { minHeight: 42, paddingInline: 18, fontSize: 15 },
          outlined: {
            '&.Mui-disabled': { borderColor: c.line, backgroundColor: 'transparent' },
          },
          startIcon: { marginInlineEnd: 6 },
          endIcon: { marginInlineStart: 6 },
        },
      },
      MuiIconButton: {
        styleOverrides: {
          root: {
            borderRadius: 6,
            padding: 8,
            color: c.text2,
            transition: 'background-color 120ms, color 120ms',
            '&:hover': { backgroundColor: c.line2, color: c.text },
            variants: toneColors.map((color) => ({
              props: { color },
              style: { color: tone[color].text, '&:hover': { backgroundColor: tone[color].tint, color: tone[color].text } },
            })),
          },
          sizeSmall: { padding: 5 },
          sizeLarge: { padding: 10 },
        },
      },
      MuiToggleButtonGroup: {
        styleOverrides: {
          // A segmented control: sunk track, the pressed half is the current state.
          root: {
            gap: 2,
            padding: 2,
            borderRadius: 6,
            border: `1px solid ${c.line}`,
            backgroundColor: c.sunk,
          },
          grouped: {
            border: 0,
            borderRadius: 4,
            margin: 0,
            '&.MuiToggleButtonGroup-firstButton, &.MuiToggleButtonGroup-middleButton, &.MuiToggleButtonGroup-lastButton': {
              border: 0,
              borderRadius: 4,
              margin: 0,
            },
          },
        },
      },
      MuiToggleButton: {
        styleOverrides: {
          root: {
            border: 0,
            borderRadius: 4,
            minHeight: 28,
            paddingBlock: 0,
            paddingInline: 10,
            gap: 7,
            fontSize: 13,
            fontWeight: 500,
            textTransform: 'none',
            color: c.text2,
            '&:hover': { backgroundColor: 'transparent', color: c.text },
            '&.Mui-selected': {
              backgroundColor: c.primaryTint,
              color: c.primary,
              fontWeight: 600,
              boxShadow: `inset 0 0 0 1px ${c.primaryLine}`,
              '&:hover': { backgroundColor: c.primaryTint },
            },
          },
          sizeSmall: { minHeight: 24, paddingInline: 8, fontSize: 12.5 },
          sizeLarge: { minHeight: 34, paddingInline: 12, fontSize: 14 },
        },
      },

      /* ---------------- Surfaces ---------------- */
      MuiPaper: {
        defaultProps: { elevation: 0 },
        styleOverrides: {
          root: { backgroundImage: 'none' },
          outlined: { borderColor: c.line },
        },
      },
      // A Card only where a unit needs a frame: flat, hairline, radius 6.
      MuiCard: {
        defaultProps: { variant: 'outlined' },
        styleOverrides: { root: { borderRadius: 6, borderColor: c.line, boxShadow: 'none', backgroundImage: 'none' } },
      },
      MuiCardContent: {
        styleOverrides: { root: { padding: 16, '&:last-child': { paddingBottom: 16 } } },
      },
      MuiCardHeader: {
        styleOverrides: { root: { padding: '14px 16px' }, title: { fontSize: 15, fontWeight: 600 } },
      },
      MuiAppBar: {
        defaultProps: { elevation: 0 },
        styleOverrides: { root: { backgroundImage: 'none', boxShadow: 'none' } },
      },
      MuiAccordion: {
        defaultProps: { elevation: 0 },
        styleOverrides: {
          root: {
            border: `1px solid ${c.line}`,
            '&::before': { display: 'none' },
            '&:first-of-type': { borderTopLeftRadius: 6, borderTopRightRadius: 6 },
            '&:last-of-type': { borderBottomLeftRadius: 6, borderBottomRightRadius: 6 },
          },
        },
      },
      MuiDivider: { styleOverrides: { root: { borderColor: c.line } } },

      /* ---------------- Overlays ---------------- */
      MuiPopover: {
        styleOverrides: { paper: { ...overlayPaper, borderRadius: 8 } },
      },
      MuiMenu: {
        styleOverrides: {
          paper: { ...overlayPaper, borderRadius: 8, minWidth: 200, marginTop: 4 },
          list: { padding: 6 },
        },
      },
      MuiMenuItem: {
        styleOverrides: {
          root: {
            borderRadius: 6,
            minHeight: 38,
            fontSize: 14,
            paddingInline: 12,
            gap: 10,
            '&:hover': { backgroundColor: c.line2 },
            '&.Mui-selected': {
              backgroundColor: c.primaryTint,
              color: c.primary,
              fontWeight: 600,
              '&::after': { content: '"✓"', marginInlineStart: 'auto', paddingInlineStart: 12, fontWeight: 700 },
              '&:hover, &.Mui-focusVisible': { backgroundColor: c.selectedHover },
            },
            '& .MuiListItemIcon-root': { minWidth: 28, color: c.text3 },
          },
        },
      },
      MuiAutocomplete: {
        styleOverrides: {
          paper: { ...overlayPaper, borderRadius: 8, marginTop: 4 },
          listbox: {
            padding: 6,
            '& .MuiAutocomplete-option': { borderRadius: 6, minHeight: 38, fontSize: 14, paddingInline: 12 },
            '& .MuiAutocomplete-option[aria-selected="true"]': { backgroundColor: c.primaryTint },
            '& .MuiAutocomplete-option[aria-selected="true"].Mui-focused': { backgroundColor: c.selectedHover },
          },
          inputRoot: {
            '&.MuiOutlinedInput-root:not(.MuiInputBase-sizeSmall)': {
              paddingTop: 6,
              paddingBottom: 6,
              '& .MuiAutocomplete-input': { paddingTop: 6, paddingBottom: 6 },
            },
          },
          tag: { borderRadius: 3 },
        },
      },
      MuiDialog: {
        styleOverrides: {
          paper: { ...overlayPaper, borderRadius: 12 },
        },
      },
      MuiBackdrop: {
        styleOverrides: {
          root: { '&:not(.MuiBackdrop-invisible)': { backgroundColor: c.backdrop } },
        },
      },
      MuiDialogTitle: {
        styleOverrides: { root: { fontSize: 18, fontWeight: 700, lineHeight: lh.heading, padding: '18px 24px 16px', borderBottom: `1px solid ${c.line}`, backgroundImage: 'none' } },
      },
      MuiDialogContent: { styleOverrides: { root: { paddingInline: 24, paddingTop: '20px !important', paddingBottom: 20 } } },
      MuiDialogActions: {
        styleOverrides: {
          root: {
            padding: '14px 24px',
            gap: 8,
            borderTop: `1px solid ${c.line}`,
            backgroundColor: c.sunk,
            '& > :not(style) ~ :not(style)': { marginLeft: 0 },
          },
        },
      },
      MuiDrawer: {
        styleOverrides: {
          // Docked drawers keep MUI's divider hairline; temporary ones get the overlay shadow (elevation 16).
          paper: { backgroundImage: 'none' },
        },
      },
      MuiTooltip: {
        styleOverrides: {
          tooltip: {
            backgroundColor: c.tooltip,
            color: c.onTooltip,
            borderRadius: 4,
            fontSize: 12.5,
            fontWeight: 500,
            lineHeight: 1.45,
            paddingInline: 10,
            paddingBlock: 6,
            ...(dark ? { border: `1px solid ${c.frame}` } : {}),
          },
          arrow: { color: c.tooltip },
        },
      },
      MuiSnackbarContent: {
        styleOverrides: {
          root: { backgroundColor: c.tooltip, color: c.onTooltip, borderRadius: 6, boxShadow: c.overlayShadow, fontSize: 14 },
        },
      },

      /* ---------------- Navigation ---------------- */
      MuiTabs: {
        styleOverrides: {
          root: { minHeight: 42, borderBottom: `1px solid ${c.line}` },
          indicator: ({ ownerState }) =>
            ownerState.orientation === 'vertical'
              ? { width: 3, borderRadius: '2px 0 0 2px' }
              : {
                  // 3px bar inset 8px from the tab edges (drawn inside the MUI indicator).
                  height: 2,
                  backgroundColor: 'transparent',
                  '&::after': {
                    content: '""',
                    position: 'absolute',
                    top: 0,
                    bottom: 0,
                    left: 0,
                    right: 0,
                    borderRadius: 0,
                    backgroundColor: c.primary,
                  },
                },
          scrollButtons: { width: 32, '&.Mui-disabled': { opacity: 0.3 } },
        },
      },
      MuiTab: {
        styleOverrides: {
          root: {
            minHeight: 42,
            minWidth: 0,
            paddingInline: 16,
            paddingBlock: 0,
            fontSize: 14,
            fontWeight: 500,
            textTransform: 'none',
            color: c.text2,
            gap: 6,
            '&:hover': { color: c.text },
            '&.Mui-selected': { color: c.primary, fontWeight: 700 },
          },
        },
      },
      MuiListItemButton: {
        styleOverrides: {
          root: {
            borderRadius: 6,
            '&:hover': { backgroundColor: c.line2 },
            // Selection: tint + a 3px inline-start bar drawn inside the
            // element (inset shadow follows the radius; the RTL cache
            // mirrors it to the right edge).
            '&.Mui-selected': {
              backgroundColor: c.primaryTint,
              color: c.primary,
              boxShadow: `inset 3px 0 0 ${c.primary}`,
              '& .MuiListItemText-primary': { fontWeight: 600 },
              '& .MuiListItemIcon-root': { color: c.primary },
              '&:hover, &.Mui-focusVisible': { backgroundColor: c.selectedHover },
            },
          },
        },
      },
      MuiListItemIcon: { styleOverrides: { root: { minWidth: 34, color: c.text3 } } },
      MuiLink: {
        defaultProps: { underline: 'hover' },
        styleOverrides: { root: { color: c.primary, fontWeight: 500, '&:hover': { color: c.primaryHover } } },
      },
      MuiPaginationItem: {
        styleOverrides: {
          root: {
            borderRadius: 6,
            fontSize: 13.5,
            fontVariantNumeric: 'tabular-nums lining-nums',
            color: c.text2,
            '&:hover': { backgroundColor: c.line2 },
            '&.Mui-selected': {
              backgroundColor: c.primaryTint,
              color: c.primary,
              fontWeight: 600,
              '&:hover': { backgroundColor: c.selectedHover },
            },
          },
          outlined: { borderColor: c.line, '&.Mui-selected': { borderColor: c.primaryLine } },
        },
      },
      MuiStepIcon: {
        styleOverrides: {
          root: {
            color: c.frame,
            '&.Mui-active, &.Mui-completed': { color: c.primarySolid },
          },
          text: { fill: c.onPrimarySolid, fontWeight: 600 },
        },
      },
      MuiStepLabel: {
        styleOverrides: {
          label: { fontWeight: 500, '&.Mui-active, &.Mui-completed': { fontWeight: 600 } },
        },
      },

      /* ---------------- Tables ---------------- */
      MuiTableCell: {
        styleOverrides: {
          root: {
            height: 52,
            paddingBlock: 8,
            paddingInline: tableCellPadX,
            fontSize: 13.5,
            lineHeight: 1.4,
            borderBottom: `1px solid ${c.line2}`,
          },
          // Sunk header with top + bottom rules: 12.5px secondary text, regular weight.
          head: {
            height: 40,
            paddingBlock: 4,
            fontSize: 12,
            fontWeight: 700,
            lineHeight: 1.3,
            color: dark ? c.text2 : '#344054',
            backgroundColor: c.surface,
            borderTop: 0,
            borderBottom: `1px solid ${c.line}`,
            whiteSpace: 'nowrap',
          },
          sizeSmall: { height: 36, paddingBlock: 4, paddingInline: 12 },
          stickyHeader: { backgroundColor: c.surface },
          footer: { color: c.text2, fontSize: 13 },
        },
      },
      MuiTableRow: {
        styleOverrides: {
          root: {
            '.MuiTableBody-root &:nth-of-type(even)': { backgroundColor: dark ? 'transparent' : '#FCFCFD' },
            '.MuiTableBody-root &:hover': { backgroundColor: dark ? c.rowHover : '#F5F7FA' },
            '.MuiTableBody-root &:last-of-type > .MuiTableCell-root': { borderBottomColor: c.line },
            // Selected: tint + a 3px bar inside the first cell's inline-start edge.
            '&.Mui-selected': {
              backgroundColor: c.primaryTint,
              '& > .MuiTableCell-root:first-of-type': { boxShadow: `inset 3px 0 0 ${c.primary}` },
              '&:hover': { backgroundColor: c.selectedHover },
            },
          },
        },
      },
      MuiTablePagination: {
        styleOverrides: {
          root: { color: c.text2, fontSize: 13 },
          toolbar: { minHeight: 44, '@media (min-width: 600px)': { minHeight: 44 } },
          selectLabel: { margin: 0, fontSize: 13 },
          displayedRows: { margin: 0, fontSize: 13, fontVariantNumeric: 'tabular-nums lining-nums' },
        },
      },
      MuiTableSortLabel: {
        styleOverrides: {
          root: { '&:hover': { color: c.text }, '&.Mui-active': { color: c.text, fontWeight: 600 } },
          icon: { fontSize: 16 },
        },
      },

      /* ---------------- Inputs ---------------- */
      MuiOutlinedInput: {
        styleOverrides: {
          root: {
            borderRadius: 6,
            backgroundColor: c.controlBg,
            '&:hover .MuiOutlinedInput-notchedOutline': { borderColor: c.inputBorderHover },
            '&.Mui-focused .MuiOutlinedInput-notchedOutline': { borderColor: c.primary, borderWidth: 1 },
            '&.Mui-focused': { boxShadow: `0 0 0 3px ${dark ? c.primaryTint : 'rgba(11, 31, 75, 0.10)'}` },
            '&.Mui-error .MuiOutlinedInput-notchedOutline': { borderColor: c.alarm },
            '&.Mui-disabled': { backgroundColor: c.sunk },
            boxShadow: dark ? 'none' : '0 1px 2px rgba(16, 24, 40, 0.05)',
            '&.Mui-disabled .MuiOutlinedInput-notchedOutline': { borderColor: c.line },
            variants: [
              {
                props: ({ ownerState, size }) => Boolean(ownerState.multiline) && size !== 'small',
                style: { paddingTop: 12, paddingBottom: 12 },
              },
            ],
          },
          // 44px medium field (MUI's 56px is too loose for this console).
          // Only the block padding changes, so MUI's adornment/multiline
          // rules (inline padding 0) still apply.
          input: {
            paddingTop: 11,
            paddingBottom: 11,
            // No '&::placeholder' rule here: stylis' prefixer + stylis-plugin-rtl crash on
            // ::placeholder ("Cannot read properties of undefined (reading 'push')").
            // MUI's default placeholder (currentColor, 0.42 opacity) is used instead.
            variants: [
              { props: { size: 'small' }, style: { paddingTop: 8.5, paddingBottom: 8.5 } },
              { props: ({ ownerState }) => Boolean(ownerState.multiline), style: { paddingTop: 0, paddingBottom: 0 } },
            ],
          },
          notchedOutline: {
            borderColor: c.inputBorder,
            // The label lives above the field: no notch in the border.
            top: 0,
            '& legend': { display: 'none' },
          },
        },
      },
      // Labels sit ABOVE the field (static, never floating over the
      // border): the professional form look. shrink=true keeps
      // placeholders visible and the outline un-notched.
      MuiInputLabel: {
        defaultProps: { shrink: true },
        styleOverrides: {
          root: {
            position: 'static',
            transform: 'none',
            maxWidth: '100%',
            whiteSpace: 'normal',
            overflow: 'visible',
            marginBottom: 6,
            fontSize: 13,
            fontWeight: 600,
            lineHeight: 1.4,
            color: dark ? c.text2 : '#344054',
            '&.Mui-focused': { color: dark ? c.text2 : '#344054' },
            '&.Mui-error': { color: c.alarm },
            '& .MuiFormLabel-asterisk': { color: c.alarm },
          },
          outlined: {
            '&, &.MuiInputLabel-shrink, &.MuiInputLabel-sizeSmall': { transform: 'none' },
          },
        },
      },
      MuiFormLabel: { styleOverrides: { root: { color: c.text2, '&.Mui-focused': { color: c.primary } } } },
      MuiFormHelperText: {
        styleOverrides: { root: { marginInline: 2, marginTop: 4, fontSize: 12, lineHeight: 1.45, color: c.text2, '&.Mui-error': { color: c.alarm } } },
      },
      MuiInputAdornment: { styleOverrides: { root: { color: c.text3 } } },
      MuiSelect: { styleOverrides: { icon: { color: c.text3 } } },
      MuiFormControlLabel: { styleOverrides: { label: { fontSize: 14 } } },
      MuiCheckbox: {
        styleOverrides: {
          root: {
            color: c.text3,
            '&:hover': { backgroundColor: c.line2 },
            '&.Mui-checked, &.MuiCheckbox-indeterminate': { color: c.primary },
          },
        },
      },
      MuiRadio: {
        styleOverrides: {
          root: { color: c.text3, '&:hover': { backgroundColor: c.line2 }, '&.Mui-checked': { color: c.primary } },
        },
      },
      MuiSwitch: {
        styleOverrides: {
          switchBase: {
            '&:hover': { backgroundColor: c.line2 },
            '&.Mui-checked': {
              color: dark ? c.text : '#FFFFFF',
              '&:hover': { backgroundColor: c.primaryTint },
              '& + .MuiSwitch-track': { backgroundColor: c.primarySolid, opacity: 1 },
            },
            '&.Mui-disabled + .MuiSwitch-track': { opacity: 0.4 },
          },
          thumb: {
            boxShadow: `0 0 0 1px ${dark ? 'rgba(5, 9, 16, 0.35)' : 'rgba(24, 34, 47, 0.18)'}`,
            color: dark ? c.text : '#FFFFFF',
          },
          track: { backgroundColor: c.frame, opacity: 1, borderRadius: 7 },
        },
      },

      /* ---------------- Status & feedback ---------------- */
      MuiChip: {
        styleOverrides: {
          root: {
            height: 26,
            borderRadius: 3,
            fontSize: 12.5,
            fontWeight: 600,
            border: '1px solid transparent',
            fontVariantNumeric: 'tabular-nums lining-nums',
            // Clickable chips are filters: 30px, radius 6.
            '&.MuiChip-clickable': { height: 30, borderRadius: 6, fontSize: 13 },
            variants: [
              {
                props: { variant: 'filled', color: 'default' },
                style: {
                  backgroundColor: tone.default.tint,
                  borderColor: c.line,
                  color: tone.default.text,
                  '&.MuiChip-clickable:hover, &.Mui-focusVisible': { backgroundColor: c.line2 },
                },
              },
              {
                props: { variant: 'outlined', color: 'default' },
                style: {
                  borderColor: c.line,
                  color: tone.default.text,
                  '&.MuiChip-clickable:hover, &.Mui-focusVisible': { backgroundColor: c.line2 },
                },
              },
              ...toneColors.flatMap((color) => [
                {
                  props: { variant: 'filled' as const, color },
                  style: {
                    backgroundColor: tone[color].tint,
                    borderColor: tone[color].line,
                    color: tone[color].text,
                    '&.MuiChip-clickable:hover, &.Mui-focusVisible': { backgroundColor: tone[color].tint, borderColor: tone[color].text },
                  },
                },
                {
                  props: { variant: 'outlined' as const, color },
                  style: {
                    backgroundColor: 'transparent',
                    borderColor: tone[color].line,
                    color: tone[color].text,
                    '&.MuiChip-clickable:hover, &.Mui-focusVisible': { backgroundColor: tone[color].tint },
                  },
                },
              ]),
            ],
          },
          sizeSmall: {
            height: 22,
            fontSize: 12,
            '& .MuiChip-label': { paddingInline: 7 },
            '& .MuiChip-icon': { fontSize: 13 },
          },
          label: { paddingInline: 8 },
          icon: { color: 'inherit', fontSize: 15 },
          deleteIcon: { color: 'inherit', opacity: 0.7, fontSize: 16, '&:hover': { color: 'inherit', opacity: 1 } },
        },
      },
      MuiBadge: {
        styleOverrides: {
          badge: {
            height: 16,
            minWidth: 16,
            padding: '0 4px',
            borderRadius: 8,
            fontSize: 10.5,
            fontWeight: 600,
            fontFamily: fontStack,
            fontVariantNumeric: 'tabular-nums lining-nums',
          },
          dot: { height: 8, minWidth: 8, padding: 0, borderRadius: 4 },
          // Notification counts are alarms: solid red, ringed off the chrome.
          colorError: { backgroundColor: c.alarmSolid, color: c.onAlarmSolid, boxShadow: `0 0 0 2px ${c.chrome}` },
          colorPrimary: { backgroundColor: c.primarySolid, color: c.onPrimarySolid, boxShadow: `0 0 0 2px ${c.chrome}` },
        },
      },
      MuiAlert: {
        styleOverrides: {
          // Tinted with the line colour, no heavy fill.
          root: ({ ownerState }) => {
            const key = (ownerState.color ?? ownerState.severity ?? 'success') as ToneColor;
            const t = tone[key] ?? tone.info;
            const variant = ownerState.variant ?? 'standard';
            const base = { borderRadius: 6, fontSize: 13.5, lineHeight: 1.5, padding: '6px 12px', alignItems: 'flex-start' as const };
            if (variant === 'filled') {
              return { ...base, backgroundColor: t.solid, color: t.onSolid, border: `1px solid ${t.solid}`, '& .MuiAlert-icon': { color: t.onSolid } };
            }
            if (variant === 'outlined') {
              return { ...base, backgroundColor: 'transparent', color: c.text, border: `1px solid ${t.line}`, '& .MuiAlert-icon': { color: t.text } };
            }
            return { ...base, backgroundColor: t.tint, color: c.text, border: `1px solid ${t.line}`, '& .MuiAlert-icon': { color: t.text } };
          },
          icon: { opacity: 1, marginInlineEnd: 10, paddingBlock: 8, fontSize: 20 },
          message: { paddingBlock: 8 },
          action: { paddingTop: 2 },
        },
      },
      MuiAlertTitle: { styleOverrides: { root: { fontSize: 14, fontWeight: 600, marginTop: 0, marginBottom: 2 } } },
      MuiLinearProgress: {
        styleOverrides: {
          root: { height: 6, borderRadius: 2, backgroundColor: c.line2 },
          bar: { borderRadius: 2 },
        },
      },
      MuiCircularProgress: { defaultProps: { thickness: 4 } },
      MuiSkeleton: {
        styleOverrides: {
          root: { backgroundColor: c.line2 },
          text: { borderRadius: 3 },
          rounded: { borderRadius: 6 },
        },
      },
      MuiAvatar: {
        styleOverrides: {
          root: { fontSize: 13, fontWeight: 600 },
          colorDefault: { backgroundColor: c.primaryTint, color: dark ? '#D3E2F5' : c.primary },
        },
      },
    },
  });
}
