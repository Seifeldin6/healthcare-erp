import type { ReactNode } from 'react';
import { Box } from '@mui/material';

/**
 * A name with an initial avatar, for lists: a 32px circle in the selected
 * tint with the initial in primary. The initial is drawn with CSS, so the
 * cell's text stays exactly the name.
 */
export function PersonCell({ name, children }: { name: string | null | undefined; children: ReactNode }) {
  const initial = (name ?? '').trim().charAt(0) || '؟';
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.25, minWidth: 0 }}>
      <Box
        aria-hidden
        sx={{
          width: 32,
          height: 32,
          flexShrink: 0,
          display: 'grid',
          placeItems: 'center',
          borderRadius: '50%',
          fontSize: 13,
          fontWeight: 600,
          color: 'primary.main',
          bgcolor: 'action.selected',
          '&::before': { content: JSON.stringify(initial) },
        }}
      />
      <Box sx={{ minWidth: 0 }}>{children}</Box>
    </Box>
  );
}
