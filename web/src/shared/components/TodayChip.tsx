import type { ReactNode } from 'react';
import { Box } from '@mui/material';
import CalendarMonthOutlined from '@mui/icons-material/CalendarMonthOutlined';

/** The "as of now" line under a dashboard header: a quiet icon + text line, no pill. */
export function TodayChip({ children }: { children: ReactNode }) {
  return (
    <Box
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: 0.75,
        mb: 2,
        fontSize: 13,
        color: 'text.secondary',
        fontVariantNumeric: 'tabular-nums lining-nums',
        '& svg': { fontSize: 17, color: 'text.disabled' },
      }}
    >
      <CalendarMonthOutlined aria-hidden />
      {children}
    </Box>
  );
}
