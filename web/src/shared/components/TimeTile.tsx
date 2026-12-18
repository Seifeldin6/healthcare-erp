import { Box } from '@mui/material';
import { numericSx, tokens } from '@/shared/theme/theme';

/**
 * A small time block: the hour in tabular figures on top, the day under
 * it, framed by a hairline (radius 6). The text is drawn with CSS (the
 * full date/time stays in the row's own text), so it adds no duplicate
 * text for screen readers or tests. `tone` tints the hour only.
 */
export function TimeTile({ iso, language, timeZone, tone = 'primary' }: { iso: string; language: string; timeZone?: string; tone?: 'primary' | 'success' | 'warning' | 'info' }) {
  const locale = language === 'ar' ? 'ar-EG' : 'en-GB';
  const date = new Date(iso);
  const time = new Intl.DateTimeFormat(locale, { hour: 'numeric', minute: '2-digit', timeZone }).format(date);
  const day = new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'short', timeZone }).format(date);
  const hourColor = tone === 'warning' ? 'status.warn' : tone === 'success' ? 'status.ok' : 'primary.main';
  return (
    <Box
      aria-hidden
      sx={{
        width: 72,
        flexShrink: 0,
        overflow: 'hidden',
        borderRadius: tokens.radius,
        textAlign: 'center',
        border: '1px solid',
        borderColor: 'surface.frame',
        bgcolor: 'background.paper',
        '&::before': {
          content: JSON.stringify(time),
          display: 'block',
          py: '5px',
          ...numericSx,
          fontSize: 13.5,
          fontWeight: 600,
          color: hourColor,
          borderBottom: '1px solid',
          borderColor: 'surface.line2',
        },
        '&::after': {
          content: JSON.stringify(day),
          display: 'block',
          py: '3px',
          fontSize: 12,
          fontWeight: 500,
          color: 'text.secondary',
          bgcolor: 'surface.sunk',
        },
      }}
    />
  );
}
