import type { ReactNode } from 'react';
import { Box, Stack, Typography } from '@mui/material';
import { numericSx, tokens } from '@/shared/theme/theme';

/**
 * Presentation pieces shared by the consultation pages (patient data, case
 * info, intake, clinical summary, availability, earnings). Pure layout:
 * they render what they are given and never decide what data exists.
 *
 * "Precision instrument" vocabulary: sections are a heading and a hairline
 * rule on the white work surface, not cards; tags are 3px-radius tints;
 * no tinted icon tiles, gradients or shadows. Colours are theme palette
 * paths only ('status.*', 'surface.*'), so the pieces follow the white and
 * blue themes and still render under the bare MUI theme used in tests.
 */

export type Tone = 'primary' | 'secondary' | 'error' | 'warning' | 'info' | 'success';

/** Text / tint / line palette paths per tone (tags, quote bars, icons). */
const TONE_PATHS: Record<Tone, { text: string; tint: string; line: string }> = {
  primary: { text: 'primary.main', tint: 'status.infoTint', line: 'surface.primaryLine' },
  info: { text: 'primary.main', tint: 'status.infoTint', line: 'surface.primaryLine' },
  secondary: { text: 'text.secondary', tint: 'status.neutralTint', line: 'divider' },
  success: { text: 'status.ok', tint: 'status.okTint', line: 'status.okTintLine' },
  warning: { text: 'status.warn', tint: 'status.warnTint', line: 'status.warnLine' },
  error: { text: 'status.alarm', tint: 'status.alarmTint', line: 'status.alarmLine' },
};

export const tonePaths = (tone: Tone) => TONE_PATHS[tone];

/**
 * The value keeps its own direction (phone numbers, IDs, Latin names stay
 * LTR inside Arabic) while the line still aligns with the page, so every
 * value lines up on the same edge.
 */
function Isolated({ ltr, children }: { ltr: boolean; children: ReactNode }) {
  return (
    <Box component="bdi" dir={ltr ? 'ltr' : 'auto'} sx={ltr ? numericSx : undefined}>
      {children}
    </Box>
  );
}

/**
 * A bare outlined icon in the tone's text colour (no tile). Kept under its
 * old name so existing call sites compile; decorative (aria-hidden).
 */
export function IconBadge({ icon, tone = 'secondary', size = 40 }: { icon: ReactNode; tone?: Tone; size?: number }) {
  return (
    <Box
      aria-hidden
      sx={{
        display: 'inline-flex',
        flexShrink: 0,
        color: tone === 'primary' ? 'text.secondary' : TONE_PATHS[tone].text,
        '& svg': { fontSize: size >= 48 ? 28 : size >= 34 ? 20 : 18 },
      }}
    >
      {icon}
    </Box>
  );
}

/**
 * A work-surface section: an h2 heading (with optional subtitle and an
 * action at the inline end) over a hairline rule, then the content. No
 * card, no frame. `icon` and `tone` are accepted for compatibility and
 * not drawn: the heading carries the meaning.
 */
export function SectionCard({
  title,
  subtitle,
  action,
  children,
  testId,
}: {
  icon?: ReactNode;
  title: string;
  subtitle?: ReactNode;
  tone?: Tone;
  action?: ReactNode;
  children: ReactNode;
  testId?: string;
}) {
  return (
    <Box component="section" data-testid={testId} sx={{ minWidth: 0 }}>
      <SectionHeading title={title} subtitle={subtitle} action={action} />
      <Stack sx={{ gap: 2, pt: 2 }}>{children}</Stack>
    </Box>
  );
}

/** The heading row of a section: title (h2) + subtitle, action at the end, hairline below. */
export function SectionHeading({
  title,
  subtitle,
  action,
  adornment,
  level = 2,
}: {
  title: ReactNode;
  subtitle?: ReactNode;
  action?: ReactNode;
  /** A count / status tag right after the title. */
  adornment?: ReactNode;
  level?: 2 | 3;
}) {
  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: { xs: 'flex-start', sm: 'flex-end' },
        flexWrap: 'wrap',
        columnGap: 2,
        rowGap: 1,
        pb: 1,
        borderBottom: '1px solid',
        borderColor: 'divider',
      }}
    >
      <Box sx={{ flex: 1, minWidth: 0 }}>
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
          <Typography
            component={level === 2 ? 'h2' : 'h3'}
            sx={{ fontSize: level === 2 ? 16 : 14.5, fontWeight: 600, lineHeight: 1.4, color: 'text.primary' }}
          >
            {title}
          </Typography>
          {adornment}
        </Box>
        {subtitle && (
          <Typography variant="body2" component="div" sx={{ mt: 0.25, color: 'text.secondary' }}>
            {subtitle}
          </Typography>
        )}
      </Box>
      {action && <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>{action}</Box>}
    </Box>
  );
}

/** A small sentence-case group caption inside a section. */
export function GroupLabel({ children }: { children: ReactNode }) {
  return (
    <Typography component="div" sx={{ display: 'block', fontSize: 12.5, fontWeight: 600, lineHeight: 1.5, mb: 0.75, color: 'text.secondary' }}>
      {children}
    </Typography>
  );
}

/**
 * Label over a value, as one cell of an info grid (no tile, no tint). The
 * label and the value share one parent, so "label's parent text" is the pair.
 */
export function InfoTile({
  icon,
  label,
  value,
  ltr = false,
  children,
}: {
  icon?: ReactNode;
  label: string;
  value?: string;
  ltr?: boolean;
  tone?: Tone;
  /** Rendered under the label instead of `value` (e.g. a chip). */
  children?: ReactNode;
}) {
  return (
    <Box sx={{ height: '100%', minWidth: 0, py: 0.5 }}>
      <Typography
        variant="caption"
        component="div"
        sx={{ display: 'flex', alignItems: 'center', gap: 0.75, fontSize: 12.5, color: 'text.secondary', '& svg': { fontSize: 16 } }}
      >
        {icon}
        {label}
      </Typography>
      {children ?? (
        <Typography variant="body1" sx={{ mt: 0.25, fontWeight: 500, overflowWrap: 'anywhere' }}>
          <Isolated ltr={ltr}>{value}</Isolated>
        </Typography>
      )}
    </Box>
  );
}

/** Plain icon + label/value, for contact-style rows. */
export function InfoRow({
  icon,
  label,
  value,
  ltr = false,
}: {
  icon: ReactNode;
  label: string;
  value: string;
  ltr?: boolean;
  tone?: Tone;
}) {
  return (
    <Box sx={{ display: 'flex', alignItems: 'flex-start', gap: 1.25, minWidth: 0 }}>
      <IconBadge icon={icon} size={30} />
      <Box sx={{ minWidth: 0 }}>
        <Typography variant="caption" component="div" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
          {label}
        </Typography>
        <Typography variant="body2" sx={{ fontWeight: 500, overflowWrap: 'anywhere' }}>
          <Isolated ltr={ltr}>{value}</Isolated>
        </Typography>
      </Box>
    </Box>
  );
}

/** A tag in a tone: 3px radius, tinted fill + line. Wraps long text. */
export function SoftChip({ label, tone = 'primary', ltr = false }: { label: string; tone?: Tone; ltr?: boolean }) {
  const p = TONE_PATHS[tone];
  return (
    <Box
      component="span"
      dir={ltr ? 'ltr' : undefined}
      sx={{
        display: 'inline-flex',
        alignItems: 'center',
        minHeight: 22,
        px: '8px',
        py: '2px',
        borderRadius: tokens.radiusSm,
        border: '1px solid',
        borderColor: p.line,
        bgcolor: p.tint,
        color: p.text,
        fontSize: 12.5,
        fontWeight: 600,
        lineHeight: 1.4,
        overflowWrap: 'anywhere',
        maxWidth: '100%',
      }}
    >
      {label}
    </Box>
  );
}

/** Items as tags; an empty list renders `emptyText` instead. */
export function ChipList({ items, tone = 'primary', emptyText }: { items: string[]; tone?: Tone; emptyText: string }) {
  if (items.length === 0) {
    return (
      <Typography variant="body2" sx={{ color: 'text.secondary' }}>
        {emptyText}
      </Typography>
    );
  }
  return (
    <Stack direction="row" sx={{ gap: 0.75, flexWrap: 'wrap' }}>
      {items.map((item, i) => (
        <SoftChip key={`${item}-${i}`} label={item} tone={tone} />
      ))}
    </Stack>
  );
}

/** Free text the patient wrote, set off as a quote (keeps line breaks). */
export function QuoteBlock({ label, text }: { label: string; text: string; tone?: Tone }) {
  return (
    <Box>
      <Typography variant="caption" component="div" sx={{ mb: 0.5, fontSize: 12.5, color: 'text.secondary' }}>
        {label}
      </Typography>
      <Typography
        component="pre"
        dir="auto"
        sx={{
          m: 0,
          px: 1.75,
          py: 1.25,
          borderRadius: tokens.radiusSm,
          bgcolor: 'surface.sunk',
          borderInlineStart: '3px solid',
          borderColor: 'surface.frame',
          whiteSpace: 'pre-wrap',
          overflowWrap: 'anywhere',
          fontFamily: 'inherit',
          lineHeight: 1.7,
        }}
      >
        {text}
      </Typography>
    </Box>
  );
}

/** A sub-section with its own small heading over a hairline (summary groups). */
export function SubPanel({
  title,
  children,
}: {
  icon?: ReactNode;
  title: string;
  tone?: Tone;
  children: ReactNode;
}) {
  return (
    <Box component="section" sx={{ height: '100%', minWidth: 0, pt: 1.25, borderTop: '1px solid', borderColor: 'surface.line2' }}>
      <Typography component="h3" sx={{ fontSize: 14, fontWeight: 600, mb: 1, color: 'text.primary' }}>
        {title}
      </Typography>
      {children}
    </Box>
  );
}
