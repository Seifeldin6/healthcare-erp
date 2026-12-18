import { Box, Stack, Typography } from '@mui/material';
import { useTheme } from '@mui/material/styles';

/*
 * Brand identity: the ONE place to change the product name and logo.
 *
 * Name: Wedjat Health (وِدجات هيلث). The wedjat is the Eye of Horus, the
 * ancient Egyptian symbol of health and protection.
 * Logo (approved): a shield holding an Eye of Horus whose pupil carries a
 * medical "+" and whose tail is a heartbeat trace. Drawn in SVG with theme
 * colours, so it follows the white and blue themes on its own.
 *
 * To rename: change BRAND here, `common.appName` in locales/en.ts + ar.ts,
 * and <title> in index.html. To swap the logo: replace the paths in
 * WedjatMark (viewBox 0 0 100 112) and public/favicon.svg.
 */
export const BRAND = {
  nameEn: 'Wedjat Health',
  nameAr: 'وِدجات هيلث',
} as const;

/** The logo mark alone. `size` is its height in px. Decorative unless `title` is given. */
export function WedjatMark({ size = 32, title }: { size?: number; title?: string }) {
  const theme = useTheme();
  const tile = theme.palette.surface.primarySolid;
  const on = theme.palette.surface.onPrimarySolid;
  const ecg = theme.palette.mode === 'dark' ? '#0E4A33' : '#8FE3B7';
  return (
    <Box
      component="svg"
      viewBox="0 0 100 112"
      role={title ? 'img' : undefined}
      aria-hidden={title ? undefined : true}
      aria-label={title}
      sx={{ height: size, width: (size * 100) / 112, flexShrink: 0, display: 'block', direction: 'ltr' }}
    >
      <path d="M50 4 L92 17 V52 C92 80 72 98 50 108 C28 98 8 80 8 52 V17 Z" fill={tile} />
      <g fill="none" stroke={on} strokeWidth={5} strokeLinecap="round" strokeLinejoin="round">
        <path d="M20 36 Q50 25 80 36" />
        <path d="M18 52 Q50 33 82 52 Q50 67 18 52 Z" />
        <path d="M44 64 L40 84" />
      </g>
      <path d="M54 66 H61 L65 57 L71 79 L75 66 H84" fill="none" stroke={ecg} strokeWidth={5} strokeLinecap="round" strokeLinejoin="round" />
      <circle cx={50} cy={50} r={9} fill={on} />
      <path d="M50 45 V55 M45 50 H55" stroke={tile} strokeWidth={3} strokeLinecap="round" />
    </Box>
  );
}

/**
 * Mark + "Wedjat Health" wordmark. The name is a Latin brand name, so it is
 * always set LTR; an optional second line (organization, console title)
 * follows the page direction.
 */
export function BrandLogo({ size = 28, subtitle, subtitleId }: { size?: number; subtitle?: string; subtitleId?: string }) {
  const [first, ...rest] = BRAND.nameEn.split(' ');
  return (
    <Stack direction="row" sx={{ gap: 1.25, alignItems: 'center', minWidth: 0 }}>
      <WedjatMark size={size} />
      <Box sx={{ minWidth: 0 }}>
        <Typography
          translate="no"
          noWrap
          dir="ltr"
          sx={{ fontWeight: 650, fontSize: size >= 34 ? 19 : 15.5, lineHeight: 1.2, color: 'text.primary', textAlign: 'start' }}
        >
          {first}{' '}
          <Box component="span" sx={{ fontWeight: 400, color: 'primary.main' }}>
            {rest.join(' ')}
          </Box>
        </Typography>
        {subtitle && (
          <Typography id={subtitleId} noWrap title={subtitle} sx={{ fontSize: 12, lineHeight: 1.35, color: 'text.secondary' }}>
            {subtitle}
          </Typography>
        )}
      </Box>
    </Stack>
  );
}
