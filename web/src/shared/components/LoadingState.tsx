import { Box, CircularProgress, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';

interface LoadingStateProps {
  label?: string;
  minHeight?: number | string;
}

/** A load in progress: a small spinner and "Loading…", announced politely. */
export function LoadingState({ label, minHeight = 240 }: LoadingStateProps) {
  const { t } = useTranslation();
  return (
    <Box role="status" aria-live="polite" sx={{ minHeight, display: 'grid', placeItems: 'center', gap: 1.25, alignContent: 'center' }}>
      <CircularProgress size={22} thickness={4.5} aria-hidden />
      <Typography variant="body2" sx={{ color: 'text.secondary' }}>
        {label ?? t('common.loading')}
      </Typography>
    </Box>
  );
}
