import type { ReactNode } from 'react';
import { Box, ButtonBase, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { readoutSx, tokens } from '@/shared/theme/theme';

export type StatTone = 'primary' | 'secondary' | 'error' | 'warning' | 'info' | 'success';

interface StatCardProps {
  icon: ReactNode;
  label: string;
  value: number | string;
  hint?: string;
  tone?: StatTone;
  /** When given, the whole tile links there. */
  to?: string;
  testId?: string;
}

/**
 * A dashboard figure in the instrument look (same props as before): no
 * card, no gradient — a readout cell with a hairline on its inline-start
 * edge, so a row of them reads as one strip. Small tone-coloured icon +
 * label on top, the semi-condensed tabular value on the baseline, an
 * optional hint. Only `error` colours the value (red is for alarms).
 * For new screens prefer <Readout>/<ReadoutStrip>.
 */
export function StatCard({ icon, label, value, hint, tone = 'primary', to, testId }: StatCardProps) {
  const numeric = typeof value === 'number';
  const content = (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 1, height: '100%', width: '100%', minHeight: 104, py: 1.75, px: 2, textAlign: 'start' }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minWidth: 0 }}>
        <Box aria-hidden sx={{ display: 'grid', flexShrink: 0, color: tone === 'secondary' ? 'text.secondary' : `${tone}.main`, '& svg': { fontSize: 18 } }}>
          {icon}
        </Box>
        <Typography component="span" sx={{ fontSize: 11.5, fontWeight: 600, letterSpacing: '0.02em', textTransform: 'uppercase', lineHeight: 1.4, color: 'text.secondary', minWidth: 0 }}>
          {label}
        </Typography>
      </Box>
      <Box sx={{ mt: 'auto' }}>
        <Typography
          component="p"
          sx={{
            ...readoutSx,
            fontWeight: 800,
            fontStretch: '100%',
            fontSize: numeric ? 28 : tokens.readoutSize.sm,
            color: tone === 'error' ? 'error.main' : 'text.primary',
            overflowWrap: 'anywhere',
          }}
        >
          {value}
        </Typography>
        {hint && (
          <Typography variant="caption" component="p" sx={{ color: 'text.disabled', fontSize: 11.5, mt: '4px' }}>
            {hint}
          </Typography>
        )}
      </Box>
    </Box>
  );

  return (
    <Box
      data-testid={testId}
      sx={{ height: '100%', display: 'flex', border: '1px solid', borderColor: 'divider', borderRadius: '4px', bgcolor: 'background.paper', boxShadow: '0 1px 2px rgba(16, 24, 40, 0.04)', minWidth: 0 }}
    >
      {to ? (
        <ButtonBase
          component={RouterLink}
          to={to}
          sx={(theme) => ({
            flex: 1,
            alignItems: 'stretch',
            borderRadius: tokens.radius,
            transition: 'background-color .12s',
            '&:hover': { bgcolor: 'action.hover' },
            '&.Mui-focusVisible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: 2 },
            '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
          })}
        >
          {content}
        </ButtonBase>
      ) : (
        content
      )}
    </Box>
  );
}
