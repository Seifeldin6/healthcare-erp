import { Box, Button, Typography } from '@mui/material';
import { useTheme } from '@mui/material/styles';
import ChevronLeft from '@mui/icons-material/ChevronLeft';
import ChevronRight from '@mui/icons-material/ChevronRight';
import { useTranslation } from 'react-i18next';
import { numericSx } from '@/shared/theme/theme';

interface PagerProps {
  pageNumber: number;
  totalPages: number;
  totalCount?: number;
  disabled?: boolean;
  onChange: (page: number) => void;
}

/**
 * Server-side prev/next pagination footer, shared by every list page:
 * outlined small buttons with direction-aware chevrons and the page
 * position in tabular figures between them.
 */
export function Pager({ pageNumber, totalPages, totalCount, disabled, onChange }: PagerProps) {
  const { t } = useTranslation();
  const theme = useTheme();
  const rtl = theme.direction === 'rtl';
  const PrevIcon = rtl ? ChevronRight : ChevronLeft;
  const NextIcon = rtl ? ChevronLeft : ChevronRight;
  const pages = Math.max(totalPages, 1);
  return (
    <Box role="group" aria-label={t('uiCommon.pagination')} sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button variant="outlined" size="small" startIcon={<PrevIcon />} disabled={disabled || pageNumber <= 1} onClick={() => onChange(pageNumber - 1)}>
        {t('consultation.list.previous')}
      </Button>
      <Typography
        variant="body2"
        aria-live="polite"
        sx={{ ...numericSx, flex: 1, minWidth: 0, textAlign: 'center', color: 'text.secondary', fontSize: 13, display: 'flex', flexWrap: 'wrap', justifyContent: 'center', columnGap: 2 }}
      >
        <span>{t('consultation.list.pageOf', { page: pageNumber, pages })}</span>
        {totalCount !== undefined && <span>{t('consultation.list.total', { count: totalCount })}</span>}
      </Typography>
      <Button variant="outlined" size="small" endIcon={<NextIcon />} disabled={disabled || pageNumber >= pages} onClick={() => onChange(pageNumber + 1)}>
        {t('consultation.list.next')}
      </Button>
    </Box>
  );
}
