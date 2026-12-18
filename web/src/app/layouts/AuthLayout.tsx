import type { ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import { alpha, useTheme } from '@mui/material/styles';
import { useTranslation } from 'react-i18next';
import { LanguageSwitch, ThemeSwitch } from '@/app/layouts/Navbar';
import { BrandLogo } from '@/shared/brand/BrandLogo';

/** Brand logo + name — shared by the brand panel and the phone header. */
export function BrandMark({ size = 32 }: { size?: number }) {
  const { t } = useTranslation();
  return <BrandLogo size={size >= 32 ? 38 : 28} subtitle={size >= 32 ? t('auth.brand.eyebrow') : undefined} />;
}

/**
 * Line drawing of a hospital bed, an IV stand, a medical cross and a
 * patient monitor (the approved login art). Colours come from the theme,
 * so it follows the white and blue modes. Drawn left-to-right in both
 * directions: it is a picture, not text.
 */
function BedsideArt() {
  const { t } = useTranslation();
  const theme = useTheme();
  const p = theme.palette;
  const a1 = p.primary.main;
  const a2 = alpha(p.primary.main, 0.55);
  const sheet = p.background.paper;
  const screen = p.surface.sunk;
  const ecg = p.success.main;
  const grid = p.surface.faceplateLine;
  return (
    <Box
      component="svg"
      viewBox="0 0 520 300"
      role="img"
      aria-label={t('uiAuth.artLabel')}
      sx={{ display: 'block', width: '100%', maxWidth: 520, height: 'auto', my: 3.5 }}
    >
      <defs>
        <pattern id="auth-art-grid" width="20" height="20" patternUnits="userSpaceOnUse">
          <path d="M20 0H0V20" fill="none" stroke={grid} strokeWidth="1" />
        </pattern>
      </defs>
      <line x1="10" y1="268" x2="510" y2="268" stroke={grid} strokeWidth="2" />
      <rect x="372" y="150" width="8" height="118" rx="2" fill={a2} />
      <rect x="350" y="262" width="52" height="6" rx="3" fill={a2} />
      <rect x="300" y="28" width="200" height="132" rx="10" fill={screen} stroke={a1} strokeWidth="3" />
      <rect x="312" y="40" width="176" height="96" rx="4" fill="url(#auth-art-grid)" />
      <polyline
        points="312,96 338,96 346,96 352,84 358,96 368,96 374,58 382,120 390,96 412,96 418,88 424,96 446,96 452,58 460,120 468,96 488,96"
        fill="none"
        stroke={ecg}
        strokeWidth="3"
        strokeLinejoin="round"
        strokeLinecap="round"
      />
      <text direction="ltr" x="480" y="152" textAnchor="end" fontSize="15" fontWeight="600" fill={a1}>72</text>
      <text direction="ltr" x="318" y="152" fontSize="12" fill={a2}>SpO2 98%</text>
      <rect x="40" y="176" width="236" height="16" rx="6" fill={a1} />
      <rect x="52" y="160" width="214" height="18" rx="8" fill={sheet} stroke={a2} strokeWidth="2" />
      <rect x="56" y="146" width="62" height="20" rx="10" fill={sheet} stroke={a2} strokeWidth="2" />
      <rect x="34" y="120" width="10" height="148" rx="3" fill={a1} />
      <rect x="272" y="150" width="10" height="118" rx="3" fill={a1} />
      <line x1="44" y1="214" x2="272" y2="214" stroke={a2} strokeWidth="4" strokeLinecap="round" />
      <circle cx="60" cy="262" r="6" fill={a2} />
      <circle cx="256" cy="262" r="6" fill={a2} />
      <line x1="230" y1="40" x2="230" y2="150" stroke={a2} strokeWidth="3" />
      <line x1="214" y1="40" x2="246" y2="40" stroke={a2} strokeWidth="3" strokeLinecap="round" />
      <rect x="219" y="46" width="22" height="34" rx="6" fill={sheet} stroke={a1} strokeWidth="2" />
      <rect x="222" y="62" width="16" height="15" rx="3" fill={ecg} opacity=".35" />
      <rect x="120" y="80" width="44" height="44" rx="8" fill={a1} />
      <path d="M136 90h12v10h10v12h-10v10h-12v-10h-10v-12h10z" fill={sheet} />
    </Box>
  );
}

const facts = ['roles', 'branch', 'language'] as const;

/** The three short facts under the art, in a ruled row. */
function FactsRow() {
  const { t } = useTranslation();
  return (
    <Box
      component="ul"
      sx={{
        m: 0,
        p: 0,
        listStyle: 'none',
        display: 'grid',
        gridTemplateColumns: { md: '1fr', lg: 'repeat(3, 1fr)' },
        borderTop: 1,
        borderColor: 'surface.faceplateLine',
      }}
    >
      {facts.map((key) => (
        <Box component="li" key={key} sx={{ pt: 1.75, pr: 2 }}>
          <Typography sx={{ fontSize: 14, fontWeight: 600, mb: 0.5 }}>{t(`uiAuth.facts.${key}.title`)}</Typography>
          <Typography sx={{ fontSize: 13, lineHeight: 1.6, color: 'text.secondary' }}>{t(`uiAuth.facts.${key}.body`)}</Typography>
        </Box>
      ))}
    </Box>
  );
}

interface AuthLayoutProps {
  children: ReactNode;
  /** Wider form column for multi-step forms. */
  wide?: boolean;
}

/**
 * Frame for the public auth pages, in the approved login design: a
 * faceplate-blue brand panel (brand, headline, bedside art, three facts)
 * beside a frameless form column on a white page; the theme (White/Blue)
 * and language (العربية/English) segmented switches sit at the top of the
 * form column. On phones the brand shows as a band above the form.
 */
export function AuthLayout({ children, wide = false }: AuthLayoutProps) {
  const { t } = useTranslation();
  const year = new Date().getFullYear();

  return (
    <Box
      sx={{
        minHeight: '100vh',
        display: 'grid',
        gridTemplateColumns: { xs: '1fr', md: wide ? '1fr 680px' : '1fr minmax(420px, 560px)' },
        bgcolor: 'background.paper',
        color: 'text.primary',
      }}
    >
      {/* ── Brand panel (desktop) ── */}
      <Box
        component="section"
        aria-labelledby="auth-hero-title"
        sx={{
          display: { xs: 'none', md: 'flex' },
          position: 'sticky',
          top: 0,
          height: '100vh',
          overflowY: 'auto',
          flexDirection: 'column',
          px: { md: 5, lg: 7 },
          py: 5,
          bgcolor: 'surface.faceplate',
          // Written in LTR terms: the RTL cache mirrors it to the panel's inline end.
          borderRight: 1,
          borderColor: 'surface.faceplateLine',
        }}
      >
        <BrandMark />
        <Box sx={{ my: 'auto', maxWidth: 560, py: 4 }}>
          <Typography id="auth-hero-title" component="h2" sx={{ fontSize: { md: 26, lg: 30 }, fontWeight: 600, lineHeight: 1.5, textWrap: 'balance' }}>
            {t('uiAuth.hero.title')}
          </Typography>
          <Typography sx={{ mt: 1.25, fontSize: 15.5, lineHeight: 1.8, color: 'text.secondary' }}>{t('uiAuth.hero.body')}</Typography>
          <BedsideArt />
          <FactsRow />
        </Box>
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
          {t('auth.brand.copyright', { year })}
        </Typography>
      </Box>

      {/* ── Form column ── */}
      <Box component="main" sx={{ display: 'flex', flexDirection: 'column', minWidth: 0, px: { xs: 2, sm: 4, md: 7 }, py: { xs: 1.5, md: 3.5 } }}>
        <Stack direction="row" sx={{ alignItems: 'center', gap: 1.25, minHeight: 40 }}>
          <Box sx={{ display: { xs: 'block', md: 'none' } }}>
            <BrandMark size={28} />
          </Box>
          <Box sx={{ flex: 1 }} />
          <ThemeSwitch />
          <LanguageSwitch />
        </Stack>

        <Box sx={{ my: 'auto', py: { xs: 4, md: 5 }, width: '100%', maxWidth: wide ? 680 : 448, mx: { xs: 'auto', md: 0 } }}>
          {children}
        </Box>

        <Typography variant="caption" sx={{ display: { xs: 'block', md: 'none' }, textAlign: 'center', pb: 2, color: 'text.secondary' }}>
          {t('auth.brand.copyright', { year })}
        </Typography>
      </Box>
    </Box>
  );
}
