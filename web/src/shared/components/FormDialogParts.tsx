import type { ReactNode } from 'react';
import { Box, DialogTitle, IconButton, Typography } from '@mui/material';
import CloseIcon from '@mui/icons-material/Close';
import { useTranslation } from 'react-i18next';

/**
 * The professional form-dialog look (approved 2026-12-16, walk-in form):
 *
 *   <Dialog fullWidth maxWidth="md">
 *     <FormDialogHeader icon={<X />} title="…" subtitle="…" onClose={close} />
 *     <DialogContent>
 *       <FormSectionRow first title="Patient" hint="…">  <TextField/> <TextField/>  </FormSectionRow>
 *       <FormSectionRow title="Payment" hint="…">  …  </FormSectionRow>
 *     </DialogContent>
 *     <FormDialogActions note={t('uiCommon.requiredNote')}> <Button/> <Button/> </FormDialogActions>
 *   </Dialog>
 */

interface FormDialogHeaderProps {
  title: ReactNode;
  subtitle?: ReactNode;
  icon?: ReactNode;
  onClose?: () => void;
  closeDisabled?: boolean;
  id?: string;
}

export function FormDialogHeader({ title, subtitle, icon, onClose, closeDisabled, id }: FormDialogHeaderProps) {
  const { t } = useTranslation();
  return (
    <DialogTitle component="div" id={id} sx={{ display: 'flex', alignItems: 'center', gap: 1.75 }}>
      {icon && (
        <Box
          aria-hidden
          sx={{ width: 44, height: 44, flexShrink: 0, display: 'grid', placeItems: 'center', borderRadius: '10px', bgcolor: 'primary.light', color: 'primary.main', '& svg': { fontSize: 24 } }}
        >
          {icon}
        </Box>
      )}
      <Box sx={{ minWidth: 0, flex: 1 }}>
        <Typography component="h2" sx={{ fontSize: 18, fontWeight: 700, lineHeight: 1.35 }}>
          {title}
        </Typography>
        {subtitle && <Typography component="div" sx={{ fontSize: 13, color: 'text.secondary', mt: '2px' }}>{subtitle}</Typography>}
      </Box>
      {onClose && (
        <IconButton aria-label={t('common.close')} onClick={onClose} disabled={closeDisabled} sx={{ alignSelf: 'flex-start' }}>
          <CloseIcon />
        </IconButton>
      )}
    </DialogTitle>
  );
}

interface FormSectionRowProps {
  title: string;
  hint?: ReactNode;
  first?: boolean;
  /** Fields per row on wider screens (default 2). Use 1 for long fields. */
  columns?: 1 | 2;
  children: ReactNode;
}

/**
 * One section of a form, settings-page style: title + hint on the start
 * side, the fields in an even grid beside it; sections divided by a
 * hairline. Any child that is not a form field (alerts, notes, headings)
 * spans the full row; give a field `sx={{ gridColumn: '1 / -1' }}` to do
 * the same.
 */
export function FormSectionRow({ title, hint, first = false, columns = 2, children }: FormSectionRowProps) {
  return (
    <Box
      component="section"
      sx={{
        display: 'grid',
        gridTemplateColumns: { xs: '1fr', md: '220px minmax(0, 1fr)' },
        gap: { xs: 1.5, md: 4 },
        pb: 2.5,
        pt: first ? 0.5 : 2.5,
        borderTop: first ? 0 : '1px solid',
        borderColor: 'divider',
      }}
    >
      <Box>
        <Typography component="h3" sx={{ fontSize: 14.5, fontWeight: 700, color: 'text.primary', lineHeight: 1.4 }}>
          {title}
        </Typography>
        {hint && <Typography component="div" sx={{ fontSize: 12.5, color: 'text.secondary', mt: 0.5, lineHeight: 1.55 }}>{hint}</Typography>}
      </Box>
      <Box
        sx={{
          display: { xs: 'flex', sm: 'grid' },
          flexDirection: 'column',
          gridTemplateColumns: `repeat(${columns}, minmax(0, 1fr))`,
          columnGap: 2,
          rowGap: 2,
          alignItems: 'start',
          minWidth: 0,
          '& > :not(.MuiTextField-root):not(.MuiAutocomplete-root):not(.MuiFormControl-root)': { gridColumn: '1 / -1' },
        }}
      >
        {children}
      </Box>
    </Box>
  );
}

/** Dialog footer: an optional note at the start, the actions at the end. */
export function FormDialogNote({ children }: { children: ReactNode }) {
  return <Typography component="div" sx={{ fontSize: 12.5, color: 'text.secondary', marginInlineEnd: 'auto' }}>{children}</Typography>;
}
