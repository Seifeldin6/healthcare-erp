import { useId, type ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import { tokens } from '@/shared/theme/theme';
import { PageSection } from '@/shared/components/PageSection';

interface ConsoleSectionProps {
  title: ReactNode;
  /** One line under the heading: what the section is for / what to do. */
  hint?: ReactNode;
  /** Controls at the heading's inline end (buttons, a small filter). */
  actions?: ReactNode;
  children: ReactNode;
  /** Draw the hairline above the heading (default true; the first section on a page passes false). */
  ruled?: boolean;
  /** Heading level; sections under the page h1 are h2 (default). */
  level?: 'h2' | 'h3';
  testId?: string;
}

/**
 * One section of the platform console's white work surface: a heading,
 * an optional hint and actions, separated from the previous section by a
 * single hairline rule instead of a framed card ("precision instrument":
 * sections are divided by headings and rules, never boxed).
 */
export function ConsoleSection({ title, hint, actions, children, ruled = true, level = 'h2', testId }: ConsoleSectionProps) {
  const headingId = useId();
  // Top-level (h2) sections are cards; nested h3 ones stay flat.
  if (level === 'h2') return <PageSection title={title} note={hint} actions={actions} testId={testId}>{children}</PageSection>;
  return (
    <Box
      component="section"
      aria-labelledby={headingId}
      data-testid={testId}
      sx={{
        minWidth: 0,
        ...(ruled && { borderTop: '1px solid', borderColor: 'divider', pt: tokens.sectionGap }),
      }}
    >
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ alignItems: { sm: 'flex-start' }, justifyContent: 'space-between', gap: 1.5, mb: 1.5 }}
      >
        <Box sx={{ minWidth: 0 }}>
          <Typography
            id={headingId}
            component={level}
            sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4, color: 'text.primary', textWrap: 'balance' }}
          >
            {title}
          </Typography>
          {hint && (
            <Typography variant="body2" sx={{ color: 'text.secondary', mt: 0.25, maxWidth: '72ch' }}>
              {hint}
            </Typography>
          )}
        </Box>
        {actions && (
          <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'center', flexShrink: 0 }}>
            {actions}
          </Stack>
        )}
      </Stack>
      {children}
    </Box>
  );
}

/** Vertical stack of ConsoleSections with the work surface's section gap. */
export function ConsoleSurface({ children }: { children: ReactNode }) {
  return <Stack sx={{ gap: tokens.sectionGap, minWidth: 0 }}>{children}</Stack>;
}
