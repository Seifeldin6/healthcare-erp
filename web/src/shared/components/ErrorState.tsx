import ErrorOutlineOutlined from '@mui/icons-material/ErrorOutlineOutlined';
import RefreshRounded from '@mui/icons-material/RefreshRounded';
import { Box, Button, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { ReactNode } from 'react';

interface ErrorStateProps {
  /** What happened. Defaults to the generic message (which also says what to do). */
  title?: string;
  /** What to do about it, when the title does not say. */
  description?: string;
  onRetry?: () => void;
  minHeight?: number | string;
  action?: ReactNode;
}

/**
 * A failed load on the work surface: a small alarm-coloured mark, what
 * happened, what to do, and Retry. Quiet on purpose — no tinted disc.
 */
export function ErrorState({ title, description, onRetry, minHeight = 240, action }: ErrorStateProps) {
  const { t } = useTranslation();
  return (
    <Box sx={{ minHeight, display: 'grid', placeItems: 'center', alignContent: 'center', gap: 1, textAlign: 'center', px: 2, py: 3 }}>
      <Box aria-hidden sx={{ color: 'error.main', display: 'grid', '& svg': { fontSize: 30 } }}>
        <ErrorOutlineOutlined />
      </Box>
      <Typography variant="h6" component="p" sx={{ fontSize: 15, fontWeight: 600, lineHeight: 1.45, maxWidth: 480, textWrap: 'balance' }}>
        {title ?? t('errors.generic')}
      </Typography>
      {description && (
        <Typography variant="body2" sx={{ color: 'text.secondary', maxWidth: 480 }}>
          {description}
        </Typography>
      )}
      {(action || onRetry) && (
        <Box sx={{ mt: 0.5, display: 'flex', gap: 1, flexWrap: 'wrap', justifyContent: 'center' }}>
          {action}
          {onRetry && (
            <Button variant="outlined" size="small" startIcon={<RefreshRounded />} onClick={onRetry}>
              {t('common.retry')}
            </Button>
          )}
        </Box>
      )}
    </Box>
  );
}
