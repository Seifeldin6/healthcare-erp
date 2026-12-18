import { Box } from '@mui/material';
import type { StatusTone } from '@/shared/types/common';
import { tokens } from '@/shared/theme/theme';

/**
 * StatusBadge — a 22px tag: tinted fill + 1px line in the tone, radius 3,
 * 12.5/600 label. Status is double-coded: colour AND shape.
 *
 *   <StatusBadge tone="success" label={t('…available')} />
 *   <StatusBadge tone="warning" indicator="diamond" label={t('…cleaning')} />
 *
 * `indicator` (optional) swaps the small default dot for a 10px
 * shape-coded mark: dot (occupied / available), diamond (cleaning /
 * caution), ring (reserved), square (out of service). Use 'none' for a
 * text-only tag. All colours come from the theme (white and blue modes).
 */
export type IndicatorShape = 'dot' | 'diamond' | 'ring' | 'square';

/** Palette paths per tone (strings, so they resolve in the active theme mode). */
const toneTokens: Record<StatusTone, { text: string; tint: string; line: string; mark: string }> = {
  success: { text: 'status.ok', tint: 'status.okTint', line: 'status.okTintLine', mark: 'status.ok' },
  warning: { text: 'status.warn', tint: 'status.warnTint', line: 'status.warnLine', mark: 'status.warnDot' },
  error: { text: 'status.alarm', tint: 'status.alarmTint', line: 'status.alarmLine', mark: 'status.alarm' },
  info: { text: 'primary.main', tint: 'status.infoTint', line: 'surface.primaryLine', mark: 'status.occupied' },
  neutral: { text: 'text.secondary', tint: 'status.neutralTint', line: 'divider', mark: 'status.off' },
};

interface StatusIndicatorProps {
  tone: StatusTone;
  shape?: IndicatorShape;
  /** 10 (default) for the shape-coded mark, 7 for the small badge dot. */
  size?: number;
}

/**
 * The 10px shape-coded status mark on its own (legends, filter chips, bed
 * cells). Decorative: the status word next to it carries the meaning.
 */
export function StatusIndicator({ tone, shape = 'dot', size = 10 }: StatusIndicatorProps) {
  const mark = toneTokens[tone].mark;
  const base = { display: 'inline-block', flexShrink: 0, width: size, height: size, boxSizing: 'border-box' } as const;
  const byShape = {
    dot: { borderRadius: '50%', bgcolor: mark },
    // A rotated square reads as a diamond; scaled so its bounding box stays ~10px.
    diamond: { borderRadius: '1px', bgcolor: mark, transform: 'rotate(45deg) scale(.86)' },
    ring: { borderRadius: '50%', border: '2px solid', borderColor: mark, bgcolor: 'background.paper' },
    square: { borderRadius: tokens.radiusXs, bgcolor: mark },
  }[shape];
  return <Box component="span" aria-hidden sx={{ ...base, ...byShape }} />;
}

interface StatusBadgeProps {
  tone: StatusTone;
  label: string;
  testId?: string;
  /** Optional 10px shape-coded indicator; omitted = small dot, 'none' = text only. */
  indicator?: IndicatorShape | 'none';
}

export function StatusBadge({ tone, label, testId, indicator }: StatusBadgeProps) {
  const t = toneTokens[tone];
  return (
    <Box
      component="span"
      data-testid={testId}
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        gap: '6px',
        height: 22,
        px: '8px',
        maxWidth: '100%',
        borderRadius: tokens.radiusSm,
        border: '1px solid',
        borderColor: t.line,
        bgcolor: t.tint,
        color: t.text,
        fontSize: 12.5,
        fontWeight: 600,
        lineHeight: 1,
        whiteSpace: 'nowrap',
        verticalAlign: 'middle',
      }}
    >
      {indicator !== 'none' && <StatusIndicator tone={tone} shape={indicator ?? 'dot'} size={indicator ? 10 : 7} />}
      <Box component="span" sx={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
        {label}
      </Box>
    </Box>
  );
}
