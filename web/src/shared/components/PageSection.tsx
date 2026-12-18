import { useId, type ReactNode } from 'react';
import { Box, Typography } from '@mui/material';

/**
 * PageSection — one titled card on a work page: a header (title, short
 * note, actions) over a padded body. A lone table inside fills the card
 * edge to edge; a filter row inside drops its own frame.
 */
export function PageSection({
  title,
  note,
  actions,
  children,
  id,
  testId,
  headingLevel = 'h2',
}: {
  title: ReactNode;
  note?: ReactNode;
  actions?: ReactNode;
  children: ReactNode;
  id?: string;
  testId?: string;
  headingLevel?: 'h2' | 'h3';
}) {
  const autoId = useId();
  const headingId = id ? `${id}-heading` : autoId;
  return (
    <Box
      component="section"
      id={id}
      aria-labelledby={headingId}
      data-testid={testId}
      sx={{
        minWidth: 0,
        bgcolor: 'background.paper',
        border: 1,
        borderColor: 'divider',
        borderRadius: '8px',
        boxShadow: '0 1px 2px rgba(16,24,40,0.04)',
        overflow: 'hidden',
        '& + section': { mt: '20px' },
      }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center', flexWrap: 'wrap', columnGap: 1.5, rowGap: 0.75, minHeight: 56, px: 2.5, py: 1.25, borderBottom: 1, borderColor: 'divider' }}>
        <Box sx={{ minWidth: 0 }}>
          <Typography id={headingId} component={headingLevel} sx={{ fontSize: 16, fontWeight: 700, lineHeight: 1.4, color: 'text.primary' }}>
            {title}
          </Typography>
          {note && (
            <Typography component="div" sx={{ fontSize: 13, color: 'text.secondary', lineHeight: 1.5 }}>
              {note}
            </Typography>
          )}
        </Box>
        {actions && (
          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap', marginInlineStart: 'auto' }}>{actions}</Box>
        )}
      </Box>
      <Box
        sx={{
          p: 2.5,
          // A table at the end of the card runs edge to edge under a rule
          // (no card inside a card); a lone table fills the card.
          '& > .dt-card:last-child': { mx: -2.5, mb: -2.5, mt: 2, border: 0, borderTop: 1, borderColor: 'divider', borderRadius: 0, boxShadow: 'none' },
          // A button beside labelled fields sits on the field line, field height.
          '& .MuiStack-root:has(> .MuiTextField-root, > .MuiFormControl-root) > .MuiButton-root': { mt: { sm: '24px' }, height: 40, minHeight: 40 },
          '&:has(> .dt-card:only-child)': { p: 0, '& > .dt-card': { m: 0, borderTop: 0 } },
        }}
      >{children}</Box>
    </Box>
  );
}
