import type { ReactNode } from 'react';
import InboxOutlined from '@mui/icons-material/InboxOutlined';
import { Box, Stack, Typography } from '@mui/material';

interface EmptyStateProps {
  title: string;
  description?: string;
  action?: ReactNode;
  icon?: ReactNode;
  minHeight?: number | string;
}

/** Old-project empty state: centred icon + title + description (+ action). */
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
        gap: 1,
        px: 3,
        py: 4,
      }}
    >
      <Stack sx={{ color: 'text.secondary', alignItems: 'center' }}>
        {icon ?? <InboxOutlined sx={{ fontSize: 44, color: 'primary.main' }} />}
      </Stack>
      <Typography variant="h6">{title}</Typography>
      {description && (
        <Typography variant="body2" color="text.secondary" sx={{ maxWidth: 420 }}>
          {description}
        </Typography>
      )}
      {action}
    </Box>
  );
}
