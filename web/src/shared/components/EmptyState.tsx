import type { ReactNode } from 'react';
import { Box, Typography } from '@mui/material';

interface EmptyStateProps {
  title: string;
  description?: string;
  /** The next step (a button or link): an empty screen is an invitation to act. */
  action?: ReactNode;
  icon?: ReactNode;
  minHeight?: number | string;
}

/**
 * Quiet empty state on the work surface: a small outline icon, a 15/600
 * title, one line saying what to do next, and the action. No tinted
 * circle, no glow.
 */
export function EmptyState({ title, description, action, icon, minHeight }: EmptyStateProps) {
  return (
    <Box
      sx={{
        minHeight: minHeight ?? 200,
        display: 'flex',
        flexDirection: 'column',
        alignItems: 'center',
        justifyContent: 'center',
        textAlign: 'center',
        gap: 0.75,
        px: 3,
        py: 4,
      }}
    >
      <Box aria-hidden sx={{ display: 'grid', placeItems: 'center', mb: 1, color: 'text.disabled', '& svg': { fontSize: 32 } }}>
        {icon ?? <EmptyIllustration />}
      </Box>
      <Typography variant="h6" component="p" sx={{ fontSize: 16, fontWeight: 700, lineHeight: 1.4, color: 'text.primary', textWrap: 'balance' }}>
        {title}
      </Typography>
      {description && (
        <Typography variant="body2" sx={{ color: 'text.secondary', maxWidth: 440, textWrap: 'pretty' }}>
          {description}
        </Typography>
      )}
      {action && <Box sx={{ mt: 1.5, display: 'flex', gap: 1, flexWrap: 'wrap', justifyContent: 'center' }}>{action}</Box>}
    </Box>
  );
}

/** Quiet line-art clipboard on a soft disc — drawn with theme colours, no image file. */
function EmptyIllustration() {
  return (
    <Box component="svg" viewBox="0 0 160 120" sx={{ width: '140px !important', height: '105px !important', fontSize: 'inherit !important' }}>
      <Box component="ellipse" cx="80" cy="104" rx="56" ry="8" sx={{ fill: (t) => t.palette.surface.line2 }} />
      <Box component="circle" cx="80" cy="56" r="46" sx={{ fill: (t) => t.palette.surface.sunk }} />
      <Box component="rect" x="52" y="22" width="56" height="74" rx="6" sx={{ fill: (t) => t.palette.background.paper, stroke: (t) => t.palette.surface.frame, strokeWidth: 2 }} />
      <Box component="rect" x="66" y="16" width="28" height="12" rx="3" sx={{ fill: (t) => t.palette.primary.main }} />
      <Box component="path" d="M63 44h34M63 56h34M63 68h22" sx={{ stroke: (t) => t.palette.surface.frame, strokeWidth: 3, strokeLinecap: 'round', fill: 'none' }} />
      <Box component="circle" cx="108" cy="82" r="13" sx={{ fill: (t) => t.palette.background.paper, stroke: (t) => t.palette.primary.main, strokeWidth: 2.5 }} />
      <Box component="path" d="M117 91l8 8" sx={{ stroke: (t) => t.palette.primary.main, strokeWidth: 3, strokeLinecap: 'round' }} />
    </Box>
  );
}
