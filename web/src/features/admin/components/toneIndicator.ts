import type { IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';

/**
 * Shape-coded status indicators for the platform console, so a state is
 * never told by colour alone: ok = dot, caution = diamond, alarm =
 * square, informational = ring, inactive/neutral = ring.
 *
 *   <StatusBadge tone={tone} label={…} indicator={toneIndicator[tone]} />
 */
export const toneIndicator: Record<StatusTone, IndicatorShape> = {
  success: 'dot',
  warning: 'diamond',
  error: 'square',
  info: 'ring',
  neutral: 'ring',
};
