import type { ReactNode } from 'react';
import { Box } from '@mui/material';
import { PageHeader } from './PageHeader';

interface HeroBannerProps {
  title: string;
  /** A short context line (e.g. today's date). Shown quietly under the title, not as an eyebrow. */
  eyebrow?: string;
  /** Emphasised line under the title (e.g. the signed-in name). */
  highlight?: string | null;
  subtitle?: string;
  actions?: ReactNode;
  /** Optional instrument under the title row (readouts, a strip). */
  instrument?: ReactNode;
}

/**
 * A heartbeat trace, kept for the sign-in brand panel. It draws in the
 * current text colour (set `color` on the parent), never a fixed hex.
 */
export function PulseLine({ opacity = 0.16 }: { opacity?: number }) {
  return (
    <Box
      component="svg"
      aria-hidden
      viewBox="0 0 600 80"
      preserveAspectRatio="none"
      sx={{ position: 'absolute', insetInline: 0, bottom: 0, width: '100%', height: 56, opacity, pointerEvents: 'none', color: 'common.white' }}
    >
      <path
        d="M0 52H150l14-8 12 8h26l10-38 16 60 12-30 10 8h70l14-10 14 10h90l10-26 14 44 10-18h128"
        fill="none"
        stroke="currentColor"
        strokeWidth="2"
        strokeLinejoin="round"
        strokeLinecap="round"
        vectorEffect="non-scaling-stroke"
      />
    </Box>
  );
}

/**
 * HeroBanner — the dashboard's page header. Same quiet faceplate band as
 * PageHeader (no gradient, no glow, no icon tile); it only adds the
 * highlighted name and the date line under the title.
 *
 *   <HeroBanner title={t('dash.title')} highlight={name} eyebrow={today} subtitle={…} actions={…} />
 */
export function HeroBanner({ title, eyebrow, highlight, subtitle, actions, instrument }: HeroBannerProps) {
  const hasLines = Boolean(highlight || subtitle || eyebrow);
  return (
    <PageHeader
      title={title}
      actions={actions}
      instrument={instrument}
      subtitle={
        hasLines ? (
          <>
            {highlight && (
              <Box component="p" sx={{ m: 0, fontSize: 15, fontWeight: 600, color: 'text.primary', lineHeight: 1.5 }}>
                {highlight}
              </Box>
            )}
            {subtitle && (
              <Box component="p" sx={{ m: 0 }}>
                {subtitle}
              </Box>
            )}
            {eyebrow && (
              <Box component="p" sx={{ m: 0, mt: '2px', fontSize: 12.5, color: 'text.secondary' }}>
                {eyebrow}
              </Box>
            )}
          </>
        ) : undefined
      }
    />
  );
}
