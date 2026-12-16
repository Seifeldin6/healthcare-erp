import type { ReactNode } from 'react';
import InboxOutlined from '@mui/icons-material/InboxOutlined';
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
      <Box aria-hidden sx={{ display: 'grid', placeItems: 'center', mb: 0.5, color: 'text.disabled', '& svg': { fontSize: 32 } }}>
        {icon ?? <InboxOutlined />}
      </Box>
      <Typography variant="h6" component="p" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.4, color: 'text.primary', textWrap: 'balance' }}>
        {title}
      </Typography>
      {description && (
        <Typography variant="body2" sx={{ color: 'text.secondary', maxWidth: 440, textWrap: 'pretty' }}>
          {description}
        </Typography>
      )}
      {action && <Box sx={{ mt: 1, display: 'flex', gap: 1, flexWrap: 'wrap', justifyContent: 'center' }}>{action}</Box>}
    </Box>
  );
}
