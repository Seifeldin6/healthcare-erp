import { Box, Chip, Stack, Typography } from '@mui/material';
import type { StatusTone } from '@/shared/types/common';

/** Old-project badge: outlined chip with a coloured dot + label. */
const toneColor: Record<StatusTone, string> = {
  success: '#1E8E5A',
  warning: '#B7791F',
  error: '#C0392B',
  info: '#2467B3',
  neutral: '#5B6B82',
};

export function StatusBadge({ tone, label, testId }: { tone: StatusTone; label: string; testId?: string }) {
  return (
    <Chip
      data-testid={testId}
      variant="outlined"
      size="small"
      label={
        <Stack direction="row" spacing={0.75} sx={{ alignItems: 'center' }}>
          <Box component="span" sx={{ width: 8, height: 8, borderRadius: '50%', bgcolor: toneColor[tone] }} />
          <Typography component="span" sx={{ fontSize: 12.5, fontWeight: 600, color: toneColor[tone] }}>
            {label}
          </Typography>
        </Stack>
      }
    />
  );
}
