import ErrorOutlined from '@mui/icons-material/ErrorOutlined';
import { Box, Button, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { ReactNode } from 'react';

interface ErrorStateProps {
  title?: string;
  description?: string;
  onRetry?: () => void;
  minHeight?: number | string;
  action?: ReactNode;
}

export function ErrorState({ title, description, onRetry, minHeight = 240, action }: ErrorStateProps) {
  const { t } = useTranslation();
  return (
    <Box sx={{ minHeight, display: 'grid', placeItems: 'center', alignContent: 'center', gap: 1.5, textAlign: 'center', px: 2 }}>
      <Box sx={{ width: 64, height: 64, borderRadius: '50%', bgcolor: 'error.light', display: 'grid', placeItems: 'center' }}>
        <ErrorOutlined color="error" fontSize="large" />
      </Box>
      <Typography variant="h6">{title ?? t('errors.generic')}</Typography>
      {description && (
        <Typography variant="body2" color="text.secondary">{description}</Typography>
      )}
      {action}
      {onRetry && (
        <Button variant="outlined" onClick={onRetry}>{t('common.retry')}</Button>
      )}
    </Box>
  );
}
