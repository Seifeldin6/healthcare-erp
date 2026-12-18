import type { ReactNode } from 'react';
import { Box, Typography } from '@mui/material';
import { numericSx, tokens } from '@/shared/theme/theme';

/** A titled group of fields in a stepped form: step number, heading on a hairline rule, then the fields. */
export function FormSection({ step, title, children }: { step: number; title: string; children: ReactNode }) {
  return (
    <Box component="section">
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, mb: 2, pb: 1.25, borderBottom: 1, borderColor: 'divider' }}>
        <Box
          aria-hidden
          sx={{
            width: 24,
            height: 24,
            flexShrink: 0,
            display: 'grid',
            placeItems: 'center',
            borderRadius: tokens.radius,
            ...numericSx,
            fontSize: 13,
            fontWeight: 600,
            color: 'primary.main',
            bgcolor: 'action.selected',
          }}
        >
          {step}
        </Box>
        <Typography variant="subtitle1" component="h2" sx={{ fontSize: 15, fontWeight: 600 }}>
          {title}
        </Typography>
      </Box>
      {children}
    </Box>
  );
}
