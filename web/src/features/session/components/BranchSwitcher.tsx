import { useState } from 'react';
import { Button, CircularProgress, ListItemIcon, ListItemText, Menu, MenuItem, Tooltip } from '@mui/material';
import ApartmentOutlined from '@mui/icons-material/ApartmentOutlined';
import CheckOutlined from '@mui/icons-material/CheckOutlined';
import ExpandMoreOutlined from '@mui/icons-material/ExpandMoreOutlined';
import { useTranslation } from 'react-i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { tokens } from '@/shared/theme/theme';
import { BRANCH_STAFF_ROLES, useBranches, useSelectBranch } from '../hooks/useBranches';

/**
 * Navbar branch switcher for tenant staff. Shows the current branch of the
 * session (from GET /core/me) and lets the user switch with
 * POST /core/auth/select-branch. Hidden for roles that never work in a
 * branch (SuperAdmin, consultants) and when the tenant has a single branch
 * already selected.
 *
 * Top-bar look: a quiet outlined control (hairline frame, 32px, 6px radius)
 * on the chrome surface, so it reads as a setting, not a primary action.
 */
export function BranchSwitcher() {
  const { t } = useTranslation();
  const { profile, role } = useAccess();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const isBranchStaff = BRANCH_STAFF_ROLES.includes(role ?? '');
  const branches = useBranches(isBranchStaff);
  const select = useSelectBranch();

  if (!isBranchStaff || !profile?.tenantId) return null;
  const list = branches.data ?? [];
  if (branches.isSuccess && list.length <= 1 && profile.branchId) return null;

  const label = profile.branchName ?? t('session.branch.none');
  return (
    <>
      <Tooltip title={t('session.branch.switchTitle')}>
        <Button
          size="small"
          onClick={(e) => setAnchor(e.currentTarget)}
          startIcon={select.isPending ? <CircularProgress size={16} /> : <ApartmentOutlined />}
          endIcon={<ExpandMoreOutlined />}
          aria-haspopup="menu"
          aria-label={`${t('session.branch.label')}: ${label}`}
          sx={{
            height: 32,
            px: 1.25,
            fontWeight: 500,
            fontSize: 13.5,
            color: 'text.primary',
            border: '1px solid',
            borderColor: 'divider',
            borderRadius: tokens.radius,
            bgcolor: 'surface.controlBg',
            maxWidth: { xs: 140, sm: 240 },
            '&:hover': { bgcolor: 'surface.rowHover', borderColor: 'surface.frame' },
            '& .MuiButton-startIcon': { me: 0.75, color: 'text.secondary' },
            '& .MuiButton-endIcon': { color: 'text.secondary' },
          }}
        >
          <span style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{label}</span>
        </Button>
      </Tooltip>
      <Menu anchorEl={anchor} open={Boolean(anchor)} onClose={() => setAnchor(null)} slotProps={{ paper: { sx: { minWidth: 240 } } }}>
        {list.length === 0 && (
          <MenuItem disabled>{branches.isLoading ? t('common.loading') : t('session.branch.empty')}</MenuItem>
        )}
        {list.map((b) => {
          const current = b.id === profile.branchId;
          return (
            <MenuItem
              key={b.id}
              selected={current}
              disabled={select.isPending}
              onClick={() => {
                setAnchor(null);
                if (!current) select.mutate(b.id);
              }}
            >
              <ListItemIcon>{current ? <CheckOutlined fontSize="small" sx={{ color: 'primary.main' }} /> : null}</ListItemIcon>
              <ListItemText primary={b.name} secondary={b.address ?? undefined} />
            </MenuItem>
          );
        })}
      </Menu>
    </>
  );
}
