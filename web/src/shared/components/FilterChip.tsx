import type { MouseEvent, ReactNode } from 'react';
import { Box, ButtonBase } from '@mui/material';
import type { StatusTone } from '@/shared/types/common';
import { numericSx, tokens } from '@/shared/theme/theme';
import { StatusIndicator, type IndicatorShape } from './StatusBadge';

/**
 * FilterChip — a toggle filter (30px, radius 6). Selected = primary text
 * and a 1px + 1px inset primary border; it is a real <button> with
 * aria-pressed, so keyboard and screen readers get the state.
 * Optional shape-coded indicator (so a legend can double as the filter)
 * and a tabular count.
 *
 *   <FilterChip label={t('…occupied')} indicator="dot" tone="info" count={22}
 *               selected={filters.status === 'occupied'} onClick={() => setFilter('status', 'occupied')} />
 */
interface FilterChipProps {
  label: ReactNode;
  selected?: boolean;
  onClick?: (event: MouseEvent<HTMLButtonElement>) => void;
  /** A 10px shape-coded status mark before the label. */
  indicator?: IndicatorShape;
  /** Tone of the indicator (default info = primary). */
  tone?: StatusTone;
  /** Any other leading icon (used when no indicator is given). */
  icon?: ReactNode;
  count?: number | string;
  disabled?: boolean;
  testId?: string;
  'aria-label'?: string;
}

export function FilterChip({ label, selected = false, onClick, indicator, tone = 'info', icon, count, disabled, testId, ...rest }: FilterChipProps) {
  return (
    <ButtonBase
      type="button"
      data-testid={testId}
      aria-pressed={selected}
      aria-label={rest['aria-label']}
      disabled={disabled}
      onClick={onClick}
      sx={(theme) => ({
        display: 'inline-flex',
        alignItems: 'center',
        gap: '7px',
        height: 30,
        px: '11px',
        flexShrink: 0,
        borderRadius: tokens.radius,
        border: '1px solid',
        borderColor: selected ? 'primary.main' : 'surface.faceplateLine',
        bgcolor: 'background.paper',
        color: selected ? 'primary.main' : 'text.primary',
        fontSize: 13,
        fontWeight: selected ? 600 : 400,
        lineHeight: 1,
        whiteSpace: 'nowrap',
        boxShadow: selected ? `inset 0 0 0 1px ${theme.palette.primary.main}` : 'none',
        transition: 'border-color .12s, background-color .12s',
        '&:hover': { borderColor: selected ? 'primary.main' : 'surface.controlBorderHover' },
        '&.Mui-focusVisible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: 2 },
        '&.Mui-disabled': { color: 'text.disabled', borderColor: 'divider' },
        '& svg': { fontSize: 16 },
        '@media (prefers-reduced-motion: reduce)': { transition: 'none' },
      })}
    >
      {indicator ? <StatusIndicator tone={tone} shape={indicator} /> : icon}
      <Box component="span">{label}</Box>
      {count !== undefined && (
        <Box component="span" sx={{ ...numericSx, fontWeight: 600, minWidth: 10 }}>
          {count}
        </Box>
      )}
    </ButtonBase>
  );
}
