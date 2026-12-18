import { useId, type ReactNode } from 'react';
import { Box, Stack, Typography, type SxProps, type Theme } from '@mui/material';

/**
 * WorkSection — one section of the white work surface: an h2 heading on a
 * hairline rule, an optional trailing action (a "view all" link, a toggle)
 * and the content below. Replaces a stack of identical cards: sections are
 * told apart by their headings and rules, not by boxes and shadows.
 */
export function WorkSection({
  title,
  subtitle,
  action,
  children,
  testId,
  sx,
}: {
  title: ReactNode;
  subtitle?: ReactNode;
  action?: ReactNode;
  children: ReactNode;
  testId?: string;
  sx?: SxProps<Theme>;
}) {
  const headingId = useId();
  return (
    <Box component="section" aria-labelledby={headingId} data-testid={testId} sx={[{ minWidth: 0 }, ...(Array.isArray(sx) ? sx : [sx])]}>
      <Stack
        direction="row"
        sx={{
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 1.5,
          pb: 1,
          mb: 1,
          borderBottom: '1px solid',
          borderColor: 'divider',
        }}
      >
        <Box sx={{ minWidth: 0 }}>
          <Typography id={headingId} component="h2" variant="h6" sx={{ fontSize: 16, fontWeight: 600, lineHeight: 1.4 }}>
            {title}
          </Typography>
          {subtitle && (
            <Typography variant="body2" component="div" sx={{ color: 'text.secondary', fontSize: 12.5 }}>
              {subtitle}
            </Typography>
          )}
        </Box>
        {action && <Box sx={{ flexShrink: 0 }}>{action}</Box>}
      </Stack>
      {children}
    </Box>
  );
}
