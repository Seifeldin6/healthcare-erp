import { useId, useState, type ReactNode } from 'react';
import { Box, ButtonBase, Menu, MenuItem } from '@mui/material';
import KeyboardArrowDown from '@mui/icons-material/KeyboardArrowDown';
import type { StatusTone } from '@/shared/types/common';
import { StatusIndicator, type IndicatorShape } from './StatusBadge';

export interface FilterSelectOption<V extends string> {
  value: V;
  label: string;
  /** Optional coloured mark beside the option (status filters). */
  tone?: StatusTone;
  shape?: IndicatorShape;
}

interface FilterSelectProps<V extends string> {
  /** The filter's name, shown when nothing specific is picked ("Status"). */
  label: string;
  value: V;
  /** The value that means "no filter" — the box then shows just the label. */
  allValue: V;
  options: readonly FilterSelectOption<V>[];
  onChange: (value: V) => void;
  icon?: ReactNode;
  /** Each option gets `${testId}-${value}`; the box itself `${testId}`. */
  testId?: string;
  disabled?: boolean;
}

/**
 * FilterSelect — the reference-style filter: a bordered box with an
 * icon and the filter's name; once a value is picked the box turns solid
 * and shows it. Opens a menu of options (the theme's menu look).
 */
export function FilterSelect<V extends string>({ label, value, allValue, options, onChange, icon, testId, disabled }: FilterSelectProps<V>) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const menuId = useId();
  const active = value !== allValue;
  const current = options.find((o) => o.value === value);

  return (
    <>
      <ButtonBase
        type="button"
        data-testid={testId}
        aria-haspopup="listbox"
        aria-expanded={Boolean(anchor)}
        aria-controls={anchor ? menuId : undefined}
        aria-label={active && current ? `${label}: ${current.label}` : label}
        disabled={disabled}
        onClick={(e) => setAnchor(e.currentTarget)}
        sx={{
          display: 'inline-flex',
          alignItems: 'center',
          gap: '8px',
          height: 40,
          px: '12px',
          flexShrink: 0,
          // Sits on the field line when the row's fields carry labels above.
          alignSelf: 'flex-end',
          borderRadius: '4px',
          border: '1px',
          borderStyle: 'solid',
          borderColor: active ? 'primary.main' : 'surface.controlBorder',
          bgcolor: active ? 'primary.light' : 'background.paper',
          color: active ? 'primary.main' : 'text.secondary',
          fontSize: 13,
          fontWeight: active ? 700 : 400,
          whiteSpace: 'nowrap',
          transition: 'border-color .12s',
          '&:hover': { borderColor: active ? 'primary.main' : 'surface.controlBorderHover' },
          '&.Mui-focusVisible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: 2 },
          '& svg': { fontSize: 17 },
        }}
      >
        {icon}
        <span>{active && current ? current.label : label}</span>
        <KeyboardArrowDown aria-hidden sx={{ color: 'text.disabled' }} />
      </ButtonBase>
      <Menu id={menuId} anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)} slotProps={{ list: { role: 'listbox', 'aria-label': label } }}>
        {options.map((o) => (
          <MenuItem
            key={o.value}
            role="option"
            data-testid={testId ? `${testId}-${o.value}` : undefined}
            selected={o.value === value}
            aria-selected={o.value === value}
            onClick={() => {
              onChange(o.value);
              setAnchor(null);
            }}
          >
            {o.tone && <StatusIndicator tone={o.tone} shape={o.shape ?? 'dot'} />}
            <Box component="span">{o.label}</Box>
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
