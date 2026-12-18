import { Fragment, useId, useState } from 'react';
import { Avatar, Box, ButtonBase, Chip, List, ListItemButton, ListItemIcon, ListItemText, Typography } from '@mui/material';
import { useTheme } from '@mui/material/styles';
import ExpandLess from '@mui/icons-material/ExpandLess';
import ExpandMore from '@mui/icons-material/ExpandMore';
import EastIcon from '@mui/icons-material/East';
import WestIcon from '@mui/icons-material/West';
import { NavLink } from 'react-router-dom';
import { BrandLogo } from '@/shared/brand/BrandLogo';
import { useTranslation } from 'react-i18next';
import { pathFor, routeRegistry } from '@/app/router/routeRegistry';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { getConsoleTitleKey } from '@/features/access-control/policy';
import { tokens } from '@/shared/theme/theme';

interface SidebarProps {
  onNavigate?: () => void;
}

/**
 * Menu groups, in display order. Presentation only: which entries a user
 * sees still comes from the registry + access check. Entries not listed
 * here fall in the first group; HospitalBookings entries keep their
 * registry order in their own group.
 */
const NAV_GROUPS: ReadonlyArray<{ key: string; ids: readonly string[]; section?: string }> = [
  { key: 'menu', ids: ['dashboard', 'admin-dashboard', 'my-account'] },
  { key: 'groups.clinic', ids: ['consultations', 'messages', 'availability', 'history', 'herbs'] },
  { key: 'groups.accounts', ids: ['tenants', 'users', 'superadmins'] },
  { key: 'groups.consultants', ids: ['add-consultant', 'admin-history'] },
  { key: 'groups.platform', ids: [], section: 'platform' },
  { key: 'groups.organization', ids: ['tenant-staff', 'tenant-settings'], section: 'organization' },
  { key: 'groups.finance', ids: ['earnings', 'consultant-payments', 'admin-payments', 'tenant-payments'] },
  { key: 'hospitalBookings', ids: [], section: 'hospital-bookings' },
  { key: 'groups.frontDesk', ids: [], section: 'front-desk' },
  { key: 'groups.inpatient', ids: [], section: 'inpatient' },
  { key: 'groups.billing', ids: [], section: 'billing' },
  { key: 'groups.insights', ids: [], section: 'insights' },
];

/** Entries of a section keep their registry order inside their group. */
function navPosition(item: { id: string; section?: string }): [number, number] {
  if (item.section) {
    const bySection = NAV_GROUPS.findIndex((g) => g.section === item.section);
    if (bySection >= 0) {
      const explicit = NAV_GROUPS[bySection]!.ids.indexOf(item.id);
      return [bySection, explicit >= 0 ? explicit : 100 + routeRegistry.findIndex((r) => r.id === item.id)];
    }
  }
  const group = NAV_GROUPS.findIndex((g) => g.ids.includes(item.id));
  return group < 0 ? [0, 0] : [group, NAV_GROUPS[group]!.ids.indexOf(item.id)];
}

/** Hidden from sight, still read by screen readers (labels the nav landmark). */
const visuallyHidden = {
  position: 'absolute',
  width: 1,
  height: 1,
  overflow: 'hidden',
  clip: 'rect(0 0 0 0)',
  whiteSpace: 'nowrap',
} as const;

/**
 * Navigation generated from the registry, FILTERED by access — a user must
 * never see a nav entry they cannot open (the check covers module,
 * permission AND role; the availability entry is pharmacist-only).
 * Entries without a component yet are still clickable and lead to the Soon
 * placeholder page (with a "Soon" chip), unlike the old project where they
 * were disabled buttons.
 *
 * Look ("precision instrument"): chrome surface with a hairline at the
 * inline end (drawn by the shell), a brand block (mark + app name +
 * organization), sentence-case group captions, 14px items with outlined
 * icons, and the selected item as a tint pill with a 3px bar drawn inside
 * it (inset shadow, so it follows the radius; the RTL cache mirrors it to
 * the right edge in Arabic). The user block sits at the bottom.
 */
export function Sidebar({ onNavigate }: SidebarProps) {
  const { t } = useTranslation();
  const { check, entitlements, role, profile } = useAccess();
  const titleId = useId();
  const theme = useTheme();
  const Arrow = theme.direction === 'rtl' ? WestIcon : EastIcon;
  // Groups the user folded away (reference look: caption with a chevron).
  const [closed, setClosed] = useState<ReadonlySet<number>>(new Set());
  const toggle = (g: number) =>
    setClosed((prev) => {
      const next = new Set(prev);
      if (next.has(g)) next.delete(g);
      else next.add(g);
      return next;
    });

  // Role-dependent console title (decision 2026-12-08, TenantAdmin
  // title added 2026-12-09): SuperAdmin sees "Admin Unit", TenantAdmin
  // sees "Tenant Unit", consultants see the combined-form console name.
  const consoleTitle = t(getConsoleTitleKey(role));
  // The brand subtitle names the organization; accounts without one
  // (SuperAdmin, independent consultants) see the console title there.
  const organization = entitlements?.tenant?.name || profile?.tenantName || null;
  const roleLabel = role ? t(`nav.roles.${role}`, { defaultValue: role }) : '';
  const items = routeRegistry
    .filter((r) => !r.hideInNav && check(r.access).allowed)
    .sort((a, b) => navPosition(a)[0] - navPosition(b)[0] || navPosition(a)[1] - navPosition(b)[1]);
  const displayName = profile?.fullName || entitlements?.tenant?.name || roleLabel;
  const initials = (profile?.fullName || role || '?')
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((w) => w[0])
    .join('')
    .toUpperCase();

  return (
    <Box sx={{ height: '100%', display: 'flex', flexDirection: 'column', bgcolor: 'surface.sidebar', color: 'text.primary' }}>
      {/* Brand block: same height as the top bar so the two hairlines meet. */}
      <Box
        sx={{
          height: tokens.topBarHeight,
          flexShrink: 0,
          display: 'flex',
          alignItems: 'center',
          gap: '10px',
          px: '18px',
        }}
      >
        <BrandLogo
          size={30}
          subtitle={organization || consoleTitle}
          subtitleId={organization ? undefined : titleId}
        />
      </Box>

      {/* The nav landmark is always named by the console title. */}
      {organization && (
        <Box component="span" id={titleId} sx={visuallyHidden}>
          {consoleTitle}
        </Box>
      )}
      <List component="nav" aria-labelledby={titleId} sx={{ px: '10px', pt: '6px', pb: '10px', flex: 1, overflowY: 'auto' }}>
        {items.map((item, index) => {
          // A caption before the first visible entry of each group — a
          // group a role cannot see never renders one.
          const group = navPosition(item)[0];
          const showCaption = index === 0 || navPosition(items[index - 1]!)[0] !== group;
          const available = Boolean(item.component);
          const label = t(`nav.${item.labelKey}`);
          return (
            <Fragment key={item.id}>
              {showCaption && index > 0 && (
                <ButtonBase
                  onClick={() => toggle(group)}
                  aria-expanded={!closed.has(group)}
                  sx={{
                    width: '100%',
                    display: 'flex',
                    justifyContent: 'space-between',
                    px: '8px',
                    pt: '16px',
                    pb: '6px',
                    fontSize: 13,
                    fontWeight: 700,
                    lineHeight: 1.4,
                    color: 'text.primary',
                    opacity: 0.72,
                    textAlign: 'start',
                  }}
                >
                  <span>{t(`nav.${NAV_GROUPS[group]!.key}`)}</span>
                  {closed.has(group) ? <ExpandMore sx={{ fontSize: 16, color: 'text.disabled' }} /> : <ExpandLess sx={{ fontSize: 16, color: 'text.disabled' }} />}
                </ButtonBase>
              )}
              {!closed.has(group) && <ListItemButton
                component={NavLink}
                to={pathFor(item)}
                // The dashboard is the index route ("/app") — a prefix of
                // every console route. Without `end`, NavLink marks it
                // active on ALL pages (cases, messages, ...), so it looked
                // pressed alongside the truly current item. Exact match
                // only for the index entry; the other entries keep prefix
                // matching so e.g. "الحالات" stays active on a case
                // detail page (/app/consultations/:id).
                end={item.path === ''}
                onClick={onNavigate}
                aria-label={available ? label : `${label} — ${t('common.soon')}`}
                sx={{
                  minHeight: 34,
                  py: '5px',
                  px: '8px',
                  gap: '10px',
                  mb: '1px',
                  borderRadius: tokens.radius,
                  color: 'text.primary',
                  alignItems: 'center',
                  transition: 'background-color 120ms, color 120ms',
                  '& .current-arrow': { display: 'none' },
                  '&:hover': { bgcolor: 'surface.line2' },
                  // NavLink marks the current entry with `.active`: navy,
                  // bold, with an arrow at the end — no pill.
                  '&.active': {
                    bgcolor: 'transparent',
                    color: 'primary.main',
                    boxShadow: 'none',
                    '& .MuiListItemText-primary': { fontWeight: 700 },
                    '& .MuiListItemIcon-root': { color: 'primary.main' },
                    '& .current-arrow': { display: 'block' },
                    '&:hover': { bgcolor: 'surface.line2' },
                  },
                }}
              >
                <ListItemIcon sx={{ minWidth: 0, color: 'text.secondary', '& svg': { fontSize: 18 } }}>{item.icon}</ListItemIcon>
                {/* Labels wrap (never clip) so long Arabic names stay readable. */}
                <ListItemText
                  primary={label}
                  slotProps={{
                    primary: { sx: { fontSize: 13.5, fontWeight: 500, lineHeight: 1.45, whiteSpace: 'normal', overflowWrap: 'anywhere' } },
                  }}
                  sx={{ my: 0, flex: '0 1 auto' }}
                />
                {!available && <Chip size="small" label={t('common.soon')} sx={{ flexShrink: 0 }} />}
                <Arrow className="current-arrow" aria-hidden sx={{ fontSize: 16, marginInlineStart: 'auto', flexShrink: 0 }} />
              </ListItemButton>}
            </Fragment>
          );
        })}
      </List>

      {/* User block. */}
      <Box sx={{ flexShrink: 0, borderTop: 1, borderColor: 'divider', px: 2, py: 1.5, display: 'flex', alignItems: 'center', gap: '10px' }}>
        <Avatar aria-hidden sx={{ width: 32, height: 32, fontSize: 13 }}>
          {initials}
        </Avatar>
        <Box sx={{ minWidth: 0 }}>
          <Typography sx={{ fontSize: 13.5, fontWeight: 600, lineHeight: 1.3 }} noWrap title={displayName}>
            {displayName}
          </Typography>
          <Typography sx={{ fontSize: 12, lineHeight: 1.3, color: 'text.disabled' }} noWrap>
            {organization || role === 'SuperAdmin' ? roleLabel : t('nav.independent')}
          </Typography>
          {profile?.branchName && (
            <Typography sx={{ fontSize: 12, lineHeight: 1.3, color: 'text.disabled' }} noWrap title={profile.branchName}>
              {t('uiShell.user.branch', { name: profile.branchName })}
            </Typography>
          )}
        </Box>
      </Box>
    </Box>
  );
}
