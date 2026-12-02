import { Box, CircularProgress, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';

interface LoadingStateProps {
  label?: string;
  minHeight?: number | string;
}

export function LoadingState({ label, minHeight = 240 }: LoadingStateProps) {
  const { t } = useTranslation();
  return (
    <Box role="status" aria-live="polite" sx={{ minHeight, display: 'grid', placeItems: 'center', gap: 1.5, alignContent: 'center' }}>
      <CircularProgress size={28} />
      <Typography variant="body2" color="text.secondary">
        {label ?? t('common.loading')}
      </Typography>
    </Box>
  );
}
