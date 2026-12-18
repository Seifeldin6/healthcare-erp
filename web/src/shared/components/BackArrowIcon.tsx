import { useTheme } from '@mui/material/styles';
import ArrowBack from '@mui/icons-material/ArrowBack';
import ArrowForward from '@mui/icons-material/ArrowForward';
import type { SvgIconProps } from '@mui/material/SvgIcon';

/**
 * "Back" arrow that follows the reading direction: it points left in LTR and
 * right in RTL. The RTL stylis plugin flips CSS, not SVG paths, so a plain
 * <ArrowBack /> would point the wrong way in Arabic.
 */
export function BackArrowIcon(props: SvgIconProps) {
  const theme = useTheme();
  return theme.direction === 'rtl' ? <ArrowForward {...props} /> : <ArrowBack {...props} />;
}
