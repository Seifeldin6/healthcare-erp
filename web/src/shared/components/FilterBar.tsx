import { Box, Button, Stack, type StackProps } from '@mui/material';
import FilterAltOffOutlined from '@mui/icons-material/FilterAltOffOutlined';
import { useTranslation } from 'react-i18next';
import { tokens } from '@/shared/theme/theme';

/**
 * FilterBar — the one filter row of every list page. No panel, no tint:
 * a quiet row of fields and chips on the work surface, followed by a
 * "Clear filters" action when anything is set. Fields keep the theme's
 * 6px inputs; MUI Chips used as filters take the FilterChip look (30px,
 * radius 6, selected = primary border) so old and new filters match.
 * A chip group with an aria-label shows it as a small caption (drawn with
 * CSS, so the page's text is unchanged).
 *
 *   const f = useUrlFilters({ status: 'all', q: '' }, { resetOnChange: ['page'] });
 *   <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap' }} onClear={f.clear} canClear={f.activeCount > 0}>
 *     <TextField … /> <FilterChip … />
 *   </FilterBar>
 *
 * The props of the existing API (StackProps for the inner row) are unchanged.
 */
interface FilterBarProps extends StackProps {
  /** Shows a "Clear filters" action at the end of the row. */
  onClear?: () => void;
  /** Whether anything is set; the clear action hides when false (default true when onClear is given). */
  canClear?: boolean;
  clearLabel?: string;
}

export function FilterBar({ sx, children, onClear, canClear = true, clearLabel, ...props }: FilterBarProps) {
  const { t } = useTranslation();
  return (
    <Box
      sx={(theme) => ({
        display: 'flex',
        alignItems: 'flex-start',
        flexWrap: { xs: 'wrap', sm: 'nowrap' },
        gap: 1.5,
        mb: '16px',
        minWidth: 0,
        '& .MuiOutlinedInput-root': { bgcolor: 'background.paper' },
        // MUI Chips used as filters: the FilterChip look.
        '& .MuiChip-root.MuiChip-clickable': {
          height: 30,
          borderRadius: tokens.radius,
          fontSize: 13,
          fontWeight: 400,
          bgcolor: 'background.paper',
          border: '1px solid',
          borderColor: 'surface.faceplateLine',
          color: 'text.primary',
          boxShadow: 'none',
          backgroundImage: 'none',
          '& .MuiChip-label': { paddingInline: '11px' },
          '&:hover': { bgcolor: 'background.paper', borderColor: 'surface.controlBorderHover' },
        },
        '& .MuiChip-root.MuiChip-clickable.MuiChip-filled.MuiChip-colorPrimary, & .MuiChip-root.MuiChip-clickable.MuiChip-filledPrimary': {
          color: 'primary.main',
          fontWeight: 600,
          borderColor: 'primary.main',
          boxShadow: `inset 0 0 0 1px ${theme.palette.primary.main}`,
          '&:hover, &.Mui-focusVisible': { bgcolor: 'background.paper', borderColor: 'primary.main' },
        },
        '& [role="group"][aria-label]': { alignItems: 'center' },
        '& [role="group"][aria-label]::before': {
          content: 'attr(aria-label)',
          flexBasis: { xs: '100%', sm: 'auto' },
          minWidth: { sm: 80 },
          fontSize: 12.5,
          fontWeight: 400,
          color: 'text.secondary',
        },
      })}
    >
      <Stack {...props} sx={{ ...(sx as object), mb: 0, flex: 1, minWidth: 0 }}>
        {children}
      </Stack>
      {onClear && canClear && (
        <Button
          variant="text"
          size="small"
          onClick={onClear}
          startIcon={<FilterAltOffOutlined />}
          sx={{ flexShrink: 0, alignSelf: { xs: 'flex-start', sm: 'center' }, whiteSpace: 'nowrap' }}
        >
          {clearLabel ?? t('uiCommon.clearFilters')}
        </Button>
      )}
    </Box>
  );
}
