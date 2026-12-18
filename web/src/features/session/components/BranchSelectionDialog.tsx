import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  List,
  ListItemButton,
  ListItemIcon,
  ListItemText,
} from '@mui/material';
import ApartmentOutlined from '@mui/icons-material/ApartmentOutlined';
import { useTranslation } from 'react-i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useLogout } from '@/features/auth/hooks/useLogout';
import { LoadingState } from '@/shared/components/LoadingState';
import { tokens } from '@/shared/theme/theme';
import { useBranches, useSelectBranch } from '../hooks/useBranches';

/**
 * Shown when GET /core/me reports `branchSelectionRequired` (tenant staff of
 * a tenant with active branches who signed in without one). Branch-scoped
 * work (front desk, queue, cash drawer) needs a branch session, so the user
 * picks one before continuing; sign-out is always available.
 */
export function BranchSelectionDialog() {
  const { t } = useTranslation();
  const { profile } = useAccess();
  const required = Boolean(profile?.branchSelectionRequired);
  const branches = useBranches(required);
  const select = useSelectBranch();
  const logout = useLogout();

  if (!required) return null;
  const list = branches.data ?? [];

  return (
    <Dialog open maxWidth="xs" fullWidth aria-labelledby="branch-select-title">
      <FormDialogHeader title={t('session.branch.selectTitle')} id="branch-select-title" />
      <DialogContent>
        <DialogContentText sx={{ mb: 1.5 }}>{t('session.branch.selectBody')}</DialogContentText>
        {branches.isLoading && <LoadingState minHeight={120} />}
        {branches.isError && <Alert severity="error">{t('errors.generic')}</Alert>}
        {branches.isSuccess && list.length === 0 && <Alert severity="info">{t('session.branch.empty')}</Alert>}
        <List dense disablePadding>
          {list.map((b) => (
            <ListItemButton
              key={b.id}
              disabled={select.isPending}
              onClick={() => select.mutate(b.id)}
              sx={{ borderRadius: tokens.radius, mb: 0.5, border: '1px solid', borderColor: 'divider' }}
            >
              <ListItemIcon sx={{ minWidth: 40 }}>
                <ApartmentOutlined color="primary" />
              </ListItemIcon>
              <ListItemText primary={<span dir="auto">{b.name}</span>} secondary={b.address ? <span dir="auto">{b.address}</span> : undefined} />
            </ListItemButton>
          ))}
        </List>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button variant="outlined" onClick={() => void logout()}>
          {t('nav.logout')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
