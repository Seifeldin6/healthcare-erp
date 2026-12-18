import { Children, createContext, isValidElement, useContext, type ReactNode } from 'react';
import { Box } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { fontStackArabic, readoutSx, readoutUnitSx, tokens } from '@/shared/theme/theme';

/**
 * Readout — one instrument figure: a label, a large semi-condensed tabular
 * value (Archivo, stretch 88%, weight 500, 22–36px) and an optional 11.5px
 * unit. Use it for the figure a page is about (occupancy, a vital sign),
 * not for decoration.
 *
 *   <Readout label={t('…occupancy')} value="75.9" unit="%" caption={t('…bedsOf', { n, m })} size="xl" />
 *
 * ReadoutStrip — a row of readouts.
 *   variant="framed" (default): the monitor strip, one framed unit (radius 6,
 *     surface.frame border) with hairline separators and an optional sunk
 *     caption row; the unit moves to the label row and values align right.
 *   variant="inline": borderless readouts separated by faceplate rules, for
 *     use inside the PageHeader `instrument` slot.
 *
 *   <ReadoutStrip caption={<>Latest reading <b>10:42</b></>}>
 *     <Readout label="RR" unit="/min" value={18} />
 *     <Readout label="NEWS2" value={7} alarm />
 *   </ReadoutStrip>
 *
 * `alarm` = alarm tint + a 3px alarm-red bottom rule. Red is for real alarms only.
 */
export type ReadoutSize = 'sm' | 'md' | 'lg' | 'xl';

type StripVariant = 'framed' | 'inline';
const StripContext = createContext<StripVariant | null>(null);

interface ReadoutProps {
  label: ReactNode;
  /** The figure. null/undefined/'' renders a dash with an accessible "no reading" label. */
  value: ReactNode;
  unit?: ReactNode;
  /** A small line under the value (e.g. "22 of 29 beds occupied"). */
  caption?: ReactNode;
  /** A link or small action under the value. */
  action?: ReactNode;
  size?: ReadoutSize;
  /** A real alarm: tint + 3px red bottom rule, red label and value. */
  alarm?: boolean;
  /** The value is a word (e.g. a consciousness level), not a figure. */
  text?: boolean;
  /** Extra content beside the value (e.g. a band indicator). */
  adornment?: ReactNode;
  testId?: string;
}

const isEmpty = (v: ReactNode) => v === null || v === undefined || v === '';

export function Readout({ label, value, unit, caption, action, size, alarm, text, adornment, testId }: ReadoutProps) {
  const { t } = useTranslation();
  const strip = useContext(StripContext);
  const framed = strip === 'framed';
  const px = tokens.readoutSize[size ?? 'lg'];
  const empty = isEmpty(value);

  const valueNode = empty ? (
    <Box component="span" aria-label={t('uiCommon.noValue')} sx={{ color: 'text.disabled' }}>
      —
    </Box>
  ) : (
    value
  );

  return (
    <Box
      data-testid={testId}
      sx={(theme) => ({
        minWidth: 0,
        display: 'flex',
        flexDirection: 'column',
        justifyContent: 'flex-end',
        ...(framed && { p: '12px 16px 12px' }),
        ...(alarm && {
          bgcolor: 'status.alarmTint',
          boxShadow: `inset 0 -3px 0 ${theme.palette.status?.alarm ?? theme.palette.error.main}`,
          ...(!framed && { px: '10px', pb: '6px' }),
        }),
      })}
    >
      <Box
        sx={{
          display: 'flex',
          alignItems: 'baseline',
          justifyContent: framed ? 'space-between' : 'flex-start',
          gap: '6px',
          fontSize: 11.5,
          lineHeight: 1.4,
          letterSpacing: '0.02em',
          textTransform: 'uppercase',
          color: alarm ? 'status.alarm' : 'text.secondary',
          fontWeight: alarm ? 700 : 500,
          minWidth: 0,
        }}
      >
        <Box component="span" sx={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
          {label}
        </Box>
        {framed && unit && (
          <Box component="span" sx={{ ...readoutUnitSx, flexShrink: 0 }}>
            {unit}
          </Box>
        )}
      </Box>

      <Box sx={{ display: 'flex', alignItems: 'center', gap: '10px', mt: '2px', minWidth: 0, justifyContent: 'flex-start' }}>
        {adornment}
        <Box
          sx={
            text
              ? { fontFamily: fontStackArabic, fontSize: 20, fontWeight: 600, lineHeight: 1.6, color: alarm ? 'status.alarm' : 'text.primary', minWidth: 0 }
              : {
                  ...readoutSx,
                  fontSize: px,
                  fontWeight: 800,
                  fontStretch: '100%',
                  color: alarm ? 'status.alarm' : 'text.primary',
                  // Figures, ranges and "120/80" keep their order inside RTL text.
                  direction: 'ltr',
                  unicodeBidi: 'isolate',
                  whiteSpace: 'nowrap',
                }
          }
        >
          {valueNode}
          {!framed && unit && !empty && (
            <Box component="span" sx={{ ...readoutUnitSx, fontSize: Math.max(11.5, Math.round(px * 0.5)), color: 'text.secondary', fontWeight: 500, marginInlineStart: '2px' }}>
              {unit}
            </Box>
          )}
        </Box>
      </Box>

      {caption && <Box sx={{ fontSize: 11.5, color: 'text.disabled', mt: '4px', lineHeight: 1.4 }}>{caption}</Box>}
      {action && <Box sx={{ mt: '2px', fontSize: 12.5 }}>{action}</Box>}
    </Box>
  );
}

type Cols = number | { xs?: number; sm?: number; md?: number; lg?: number };

interface ReadoutStripProps {
  children: ReactNode;
  variant?: StripVariant;
  /** Framed only: the sunk caption row on top (e.g. "Latest reading 10:42"). */
  caption?: ReactNode;
  /** Framed only: column count; defaults to 2 on phones, 4 on tablets, all in one row from lg. */
  columns?: Cols;
  'aria-label'?: string;
  testId?: string;
}

export function ReadoutStrip({ children, variant = 'framed', caption, columns, testId, ...rest }: ReadoutStripProps) {
  const n = Children.toArray(children).filter(isValidElement).length || 1;
  const ariaLabel = rest['aria-label'];

  if (variant === 'inline') {
    return (
      <StripContext.Provider value="inline">
        <Box role="group" aria-label={ariaLabel} data-testid={testId} sx={{ overflow: 'hidden', minWidth: 0 }}>
          {/* Each readout carries a leading rule + gap; the negative start
              margin hides them on the first item of every wrapped row. */}
          <Box
            sx={{
              display: 'flex',
              flexWrap: 'wrap',
              alignItems: 'stretch',
              rowGap: '12px',
              marginInlineStart: '-23px',
              '& > *': {
                paddingInlineStart: '22px',
                paddingInlineEnd: 0,
                borderInlineStart: '1px solid',
                borderColor: 'surface.faceplateLine',
                minWidth: 120,
              },
            }}
          >
            {children}
          </Box>
        </Box>
      </StripContext.Provider>
    );
  }

  const cols = typeof columns === 'number' ? { xs: Math.min(2, columns), sm: Math.min(4, columns), lg: columns } : { xs: 2, sm: Math.min(4, n), lg: n, ...columns };
  const grid = Object.fromEntries(Object.entries(cols).filter(([, c]) => typeof c === 'number').map(([bp, c]) => [bp, `repeat(${c}, minmax(0,1fr))`]));

  return (
    <StripContext.Provider value="framed">
      <Box
        role="group"
        aria-label={ariaLabel}
        data-testid={testId}
        sx={{ border: '1px solid', borderColor: 'divider', borderRadius: '4px', overflow: 'hidden', bgcolor: 'background.paper', minWidth: 0 }}
      >
        {caption && (
          <Box
            sx={{
              display: 'flex',
              alignItems: 'center',
              flexWrap: 'wrap',
              columnGap: '14px',
              minHeight: 32,
              px: '14px',
              py: '4px',
              borderBottom: '1px solid',
              borderColor: 'divider',
              bgcolor: 'surface.sunk',
              fontSize: 12.5,
              color: 'text.secondary',
              '& b, & strong': { fontWeight: 600, color: 'text.primary' },
            }}
          >
            {caption}
          </Box>
        )}
        {/* Hairlines between cells in any wrap: every cell draws a top and a
            start rule; the -1px margins push the outer ones under the frame. */}
        <Box
          sx={{
            display: 'grid',
            gridTemplateColumns: grid,
            mt: '-1px',
            marginInlineStart: '-1px',
            '& > *': { borderTop: '1px solid', borderInlineStart: '1px solid', borderColor: 'divider' },
          }}
        >
          {children}
        </Box>
      </Box>
    </StripContext.Provider>
  );
}
