import { Box, Button, Stack, type StackProps } from '@mui/material';
import FilterAltOffOutlined from '@mui/icons-material/FilterAltOffOutlined';
import { useTranslation } from 'react-i18next';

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
      className="filter-bar"
      sx={{
        display: 'flex',
        alignItems: 'flex-start',
        flexWrap: { xs: 'wrap', sm: 'nowrap' },
        gap: 1.5,
        mb: '16px',
        minWidth: 0,
        // One framed toolbar above the list: every filter sits on the same
        // baseline inside it (a card around it drops the frame).
        // A soft gray tray: white fields on it read as "the filters", apart
        // from the white table card below.
        bgcolor: 'surface.sunk',
        border: 1,
        borderColor: 'divider',
        borderRadius: '8px',
        px: 2,
        pt: 1.5,
        pb: 2,
        '.MuiPaper-root &, section &': { border: 0, borderRadius: 0, px: 0, pt: 0, bgcolor: 'transparent' },
        // Reference look: filter fields are plain bordered boxes, 40px tall.
        '& .MuiOutlinedInput-root': { bgcolor: 'background.paper', borderRadius: '6px' },
        // Every field: label on top (24px), then a 40px box — rows line up
        // from the top, and helper text simply hangs below.
        // Every single-line field is exactly 40px, so a row lines up.
        '& .MuiOutlinedInput-root:not(.MuiInputBase-multiline)': { height: 40, minHeight: 40, paddingBlock: '0 !important' },
        '& .MuiOutlinedInput-root:not(.MuiInputBase-multiline) .MuiInputBase-input': { paddingBlock: 0, height: 40, boxSizing: 'border-box' },
        '& .MuiFormHelperText-root': { whiteSpace: 'normal' },
        // Every field in the row has the same width, so rows line up evenly.
        '& .filter-row > .MuiTextField-root, & .filter-row > .MuiFormControl-root, & .filter-row > .MuiAutocomplete-root': {
          flex: { sm: '0 0 210px' },
          width: { xs: '100%', sm: '210px !important' },
          minWidth: '0 !important',
          maxWidth: '100%',
        },
        '& .filter-row > .MuiTextField-root:has(input[type="search"]), & .filter-row > .MuiTextField-root:has(.MuiInputAdornment-positionStart)': { flex: { sm: '0 0 300px' }, width: { sm: '300px !important' } },
        '& .MuiSelect-select': { display: 'flex', alignItems: 'center' },
        '& .MuiInputLabel-root': { fontSize: 13, fontWeight: 600, color: 'text.primary' },
        // Buttons in the row (Apply / Reset) sit on the field line.
        '& .filter-row > .MuiButton-root, & .filter-actions': { mt: { sm: '24px' } },
        '& .filter-row > .MuiButton-root, & .filter-actions .MuiButton-root': { height: 40, minHeight: 40, px: 2.25 },
        // MUI Chips used as filters: the FilterChip look.
        '& .MuiChip-root.MuiChip-clickable': {
          height: 32,
          borderRadius: '4px',
          fontSize: 12.5,
          fontWeight: 400,
          bgcolor: 'background.paper',
          border: '1px solid',
          borderColor: 'surface.controlBorder',
          color: 'text.primary',
          boxShadow: 'none',
          backgroundImage: 'none',
          '& .MuiChip-label': { paddingInline: '11px' },
          '&:hover': { bgcolor: 'background.paper', borderColor: 'surface.controlBorderHover' },
        },
        '& .MuiChip-root.MuiChip-clickable.MuiChip-filled.MuiChip-colorPrimary, & .MuiChip-root.MuiChip-clickable.MuiChip-filledPrimary': {
          color: 'primary.main',
          fontWeight: 700,
          borderStyle: 'solid',
          borderColor: 'primary.main',
          bgcolor: 'primary.light',
          boxShadow: 'none',
          '&:hover, &.Mui-focusVisible': { bgcolor: 'primary.light', borderColor: 'primary.main' },
        },
        // A lone toggle chip sits on the field line at field height.
        '& .filter-row > .MuiButtonBase-root[aria-pressed], & .filter-row > .MuiButtonBase-root[aria-haspopup]': { height: 40, mt: '24px', alignSelf: 'flex-start', px: '14px', borderRadius: '6px' },
        // A chip group is one segmented control: its name sits above it
        // like a field label, the options share one gray track and the
        // picked one is a raised white segment — same 40px line as fields.
        '& [role="group"][aria-label]': {
          position: 'relative',
          mt: '24px',
          alignSelf: 'flex-start',
          display: 'inline-flex',
          flexWrap: 'wrap',
          alignItems: 'center',
          gap: '2px',
          p: '4px',
          minHeight: 40,
          borderRadius: '8px',
          bgcolor: 'surface.line2',
          border: 1,
          borderColor: 'divider',
          width: 'fit-content',
          maxWidth: '100%',
        },
        '& [role="group"][aria-label]::before': {
          content: 'attr(aria-label)',
          position: 'absolute',
          top: '-24px',
          insetInlineStart: 0,
          whiteSpace: 'nowrap',
          fontSize: 13,
          fontWeight: 600,
          lineHeight: '18px',
          color: 'text.primary',
        },
        '& [role="group"][aria-label] > .MuiButtonBase-root': {
          height: 32,
          px: '12px',
          border: 0,
          borderRadius: '6px',
          bgcolor: 'transparent',
          color: 'text.secondary',
          fontSize: 13,
          fontWeight: 500,
          boxShadow: 'none',
          '&:hover': { bgcolor: 'background.paper', color: 'text.primary' },
        },
        '& [role="group"][aria-label] > .MuiButtonBase-root[aria-pressed="true"], & [role="group"][aria-label] > .MuiChip-filledPrimary, & [role="group"][aria-label] > .MuiChip-colorPrimary.MuiChip-filled': {
          bgcolor: 'background.paper',
          color: 'primary.main',
          fontWeight: 700,
          boxShadow: '0 1px 3px rgba(16,24,40,0.14)',
        },
      }}
    >
      <Stack {...props} className="filter-row" sx={{ ...(sx as object), mb: 0, flex: 1, minWidth: 0, alignItems: 'flex-start' }}>
        {children}
      </Stack>
      {onClear && canClear && (
        <Button
          variant="text"
          size="small"
          onClick={onClear}
          startIcon={<FilterAltOffOutlined />}
          sx={{ flexShrink: 0, alignSelf: 'flex-start', mt: { sm: '24px' }, minHeight: 40, whiteSpace: 'nowrap' }}
        >
          {clearLabel ?? t('uiCommon.clearFilters')}
        </Button>
      )}
    </Box>
  );
}
