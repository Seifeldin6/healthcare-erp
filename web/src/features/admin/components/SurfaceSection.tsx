import { useId, type ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import { tokens } from '@/shared/theme/theme';

interface SurfaceSectionProps {
  title: ReactNode;
  description?: ReactNode;
  /** Controls at the end of the heading row (a switch, a select, a count badge). */
  actions?: ReactNode;
  children: ReactNode;
  testId?: string;
}

/**
 * One section of the white work surface (tenant administration and "My
 * account" pages): a 16px heading with an optional one-line description,
 * separated from the previous section by a 1px rule instead of a boxed card.
 * The first section of a run has no rule, so a page reads as one surface
 * divided by headings and hairlines.
 */
export function SurfaceSection({ title, description, actions, children, testId }: SurfaceSectionProps) {
  const headingId = `section-${useId()}`;
  return (
    <Box
      component="section"
      aria-labelledby={headingId}
      data-testid={testId}
      sx={{
        minWidth: 0,
        mt: tokens.sectionGap,
        pt: tokens.sectionGap,
        borderTop: '1px solid',
        borderColor: 'divider',
        '&:first-of-type': { mt: 0, pt: 0, borderTop: 0 },
      }}
    >
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ gap: 1, mb: '12px', alignItems: { xs: 'flex-start', sm: 'flex-end' }, justifyContent: 'space-between' }}
      >
        <Box sx={{ minWidth: 0 }}>
          <Typography id={headingId} component="h2" sx={{ fontSize: 16, fontWeight: 600, lineHeight: 1.4, color: 'text.primary' }}>
            {title}
          </Typography>
          {description && (
            <Typography component="div" sx={{ fontSize: 13, lineHeight: 1.5, color: 'text.secondary', mt: '2px', maxWidth: 720 }}>
              {description}
            </Typography>
          )}
        </Box>
        {actions && <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'center', flexShrink: 0 }}>{actions}</Stack>}
      </Stack>
      {children}
    </Box>
  );
}
