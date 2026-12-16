import { useState } from 'react';
import {
  Avatar,
  Box,
  Divider,
  IconButton,
  ListItemIcon,
  Menu,
  MenuItem,
  ToggleButton,
  ToggleButtonGroup,
  Tooltip,
  Typography,
  useMediaQuery,
} from '@mui/material';
import MenuIcon from '@mui/icons-material/Menu';
import Translate from '@mui/icons-material/Translate';
import Logout from '@mui/icons-material/Logout';
import DarkModeOutlined from '@mui/icons-material/DarkModeOutlined';
import LightModeOutlined from '@mui/icons-material/LightModeOutlined';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { getConsoleTitleKey } from '@/features/access-control/policy';
import { NotificationBell } from '@/features/notifications/components/NotificationBell';
import { useUiStore } from '@/app/store/uiStore';
import { useLogout } from '@/features/auth/hooks/useLogout';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { BranchSwitcher } from '@/features/session/components/BranchSwitcher';
import { fontStack, fontStackArabic, modeColors, tokens } from '@/shared/theme/theme';
import type { Language, ThemeMode } from '@/shared/types/common';

/** The sidebar docks above this width; at 1100px and below it becomes a drawer. */
const DESKTOP_UP = `@media (min-width:${tokens.dockBreakpoint + 1}px)`;
/**
 * Phones (640px and below): the switches collapse. A literal query on
 * purpose: the theme callback form needs a ThemeProvider, and the login
 * page renders in tests without one.
 */
const COMPACT_QUERY = '(max-width:640px)';

/**
 * Icon theme toggle: persists in localStorage. Used on the auth pages,
 * where the top bar's labelled switch would crowd the form side.
 */
export function ThemeToggle() {
  const { t } = useTranslation();
  const mode = useUiStore((s) => s.mode);
  const toggleMode = useUiStore((s) => s.toggleMode);
  const label = mode === 'dark' ? t('common.switchToLight') : t('common.switchToDark');
  return (
    <Tooltip title={label}>
      <IconButton color="inherit" onClick={toggleMode} aria-label={label}>
        {mode === 'dark' ? <LightModeOutlined /> : <DarkModeOutlined />}
      </IconButton>
    </Tooltip>
  );
}

/**
 * A small round sample of a theme's chrome colour. It must show the OTHER
 * theme's colour too, so it reads the raw per-mode tokens instead of the
 * active palette.
 */
function ThemeSwatch({ mode }: { mode: ThemeMode }) {
  const c = modeColors[mode];
  return (
    <Box
      component="span"
      aria-hidden
      sx={{
        width: 12,
        height: 12,
        borderRadius: '50%',
        flexShrink: 0,
        display: 'inline-block',
        bgcolor: c.chrome,
        boxShadow: `inset 0 0 0 1px ${mode === 'light' ? c.controlBorderHover : c.reservedLine}`,
      }}
    />
  );
}

/**
 * Theme switch for the top bar: a segmented control with two labelled
 * options (White / Blue); the pressed half is the current theme. On
 * phones only the swatches show (each keeps its name for screen readers).
 * Still driven by the store's toggleMode, so the choice persists as before.
 */
export function ThemeSwitch() {
  const { t } = useTranslation();
  const mode = useUiStore((s) => s.mode);
  const toggleMode = useUiStore((s) => s.toggleMode);
  const compact = useMediaQuery(COMPACT_QUERY);
  const options: ReadonlyArray<{ value: ThemeMode; label: string }> = [
    { value: 'light', label: t('uiShell.theme.white') },
    { value: 'dark', label: t('uiShell.theme.blue') },
  ];
  return (
    <ToggleButtonGroup
      exclusive
      size="small"
      value={mode}
      onChange={(_, next: ThemeMode | null) => {
        if (next && next !== mode) toggleMode();
      }}
      aria-label={t('uiShell.theme.label')}
    >
      {options.map((o) => (
        <ToggleButton key={o.value} value={o.value} aria-label={compact ? o.label : undefined} sx={compact ? { px: '8px' } : undefined}>
          <ThemeSwatch mode={o.value} />
          {!compact && o.label}
        </ToggleButton>
      ))}
    </ToggleButtonGroup>
  );
}

/**
 * Single-button language switcher (switches to the other language). Kept
 * for narrow spaces: the top bar uses it on phones.
 */
export function LanguageSwitcher() {
  const { t } = useTranslation();
  const { language, setLanguage } = useUiStore();
  const next = language === 'en' ? 'ar' : 'en';
  const nextName = next === 'ar' ? t('common.arabic') : t('common.english');
  const label = t('common.switchLanguage', { language: nextName });
  return (
    <Tooltip title={label}>
      <IconButton color="inherit" onClick={() => setLanguage(next)} aria-label={label}>
        <Translate />
      </IconButton>
    </Tooltip>
  );
}

/**
 * Language switch: a segmented control (العربية / English), each option
 * set in its own script's face. On phones it collapses to the
 * single-button switcher.
 */
export function LanguageSwitch() {
  const { t } = useTranslation();
  const { language, setLanguage } = useUiStore();
  const compact = useMediaQuery(COMPACT_QUERY);
  if (compact) return <LanguageSwitcher />;
  const options: ReadonlyArray<{ value: Language; label: string }> = [
    { value: 'ar', label: t('common.arabic') },
    { value: 'en', label: t('common.english') },
  ];
  return (
    <ToggleButtonGroup
      exclusive
      size="small"
      value={language}
      onChange={(_, next: Language | null) => {
        if (next && next !== language) setLanguage(next);
      }}
      aria-label={t('uiShell.language.label')}
    >
      {options.map((o) => (
        <ToggleButton
          key={o.value}
          value={o.value}
          lang={o.value}
          sx={{ fontFamily: o.value === 'ar' ? fontStackArabic : fontStack }}
        >
          {o.label}
        </ToggleButton>
      ))}
    </ToggleButtonGroup>
  );
}

function UserMenu() {
  const { t } = useTranslation();
  const user = useAuthStore((s) => s.user);
  const { profile } = useAccess();
  const direction = useUiStore((s) => s.direction);
  const logout = useLogout();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  if (!user) return null;

  // Name, email, organization and branch come from GET /core/me.
  const name = profile?.fullName || t(`nav.roles.${user.role}`, { defaultValue: user.role });
  const roleLabel = t(`nav.roles.${user.role}`, { defaultValue: user.role });
  const initials = name
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((w) => w[0])
    .join('')
    .toUpperCase();
  // The avatar sits at the inline-end edge; the menu opens inward from that same edge in both directions.
  const edge = direction === 'rtl' ? 'left' : 'right';

  return (
    <>
      <IconButton
        onClick={(e) => setAnchor(e.currentTarget)}
        aria-label={name}
        aria-haspopup="menu"
        aria-expanded={anchor ? 'true' : undefined}
        sx={{ p: '2px', marginInlineStart: '6px', borderRadius: '50%' }}
      >
        <Avatar src={profile?.photoUrl ?? undefined} alt="" sx={{ width: 32, height: 32 }}>
          {initials}
        </Avatar>
      </IconButton>
      <Menu
        anchorEl={anchor}
        open={Boolean(anchor)}
        onClose={() => setAnchor(null)}
        anchorOrigin={{ vertical: 'bottom', horizontal: edge }}
        transformOrigin={{ vertical: 'top', horizontal: edge }}
        slotProps={{ paper: { sx: { minWidth: 260, mt: 1 } } }}
      >
        <Box sx={{ px: 2, py: 1.25 }}>
          <Typography sx={{ fontWeight: 600 }}>{name}</Typography>
          <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
            {roleLabel}
          </Typography>
          {profile?.email && (
            <Typography variant="caption" component="div" sx={{ color: 'text.secondary', overflowWrap: 'anywhere' }}>
              {profile.email}
            </Typography>
          )}
          {profile?.tenantName && (
            <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
              {t('session.profile.tenant')}: {profile.tenantName}
            </Typography>
          )}
          {profile?.branchName && (
            <Typography variant="caption" component="div" sx={{ color: 'text.secondary' }}>
              {t('session.profile.branch')}: {profile.branchName}
            </Typography>
          )}
        </Box>
        <Divider />
        <MenuItem
          onClick={() => {
            setAnchor(null);
            void logout();
          }}
        >
          <ListItemIcon>
            <Logout fontSize="small" />
          </ListItemIcon>
          {t('nav.logout')}
        </MenuItem>
      </Menu>
    </>
  );
}

interface NavbarProps {
  onMenuClick: () => void;
}

/**
 * The top bar: plain chrome surface, 56px, one hairline underneath, no
 * blur. The unit (console) title sits at the start; branch, alarms, the
 * theme and language switches and the user avatar sit at the end.
 */
export function Navbar({ onMenuClick }: NavbarProps) {
  const { t } = useTranslation();
  const user = useAuthStore((s) => s.user);
  // Role-dependent console title (decision 2026-12-08, TenantAdmin
  // title added 2026-12-09): SuperAdmin sees "Admin Unit", TenantAdmin
  // sees "Tenant Unit", consultants see the combined-form console name.
  const consoleTitle = user ? t(getConsoleTitleKey(user.role)) : t('nav.console');
  return (
    <Box
      component="header"
      sx={{
        position: 'sticky',
        top: 0,
        zIndex: (th) => th.zIndex.appBar,
        height: tokens.topBarHeight,
        flexShrink: 0,
        paddingInlineStart: { xs: '8px', sm: tokens.pagePadX.xs, md: tokens.pagePadX.md },
        paddingInlineEnd: { xs: '8px', md: '16px' },
        display: 'flex',
        alignItems: 'center',
        gap: '6px',
        bgcolor: 'surface.chrome',
        color: 'text.primary',
        borderBottom: 1,
        borderColor: 'divider',
      }}
    >
      <IconButton onClick={onMenuClick} aria-label={t('common.menu')} sx={{ display: 'inline-flex', [DESKTOP_UP]: { display: 'none' } }}>
        <MenuIcon />
      </IconButton>
      <Box sx={{ flex: '1 1 auto', minWidth: 0 }}>
        <Typography sx={{ fontSize: 15, fontWeight: 600, color: 'text.primary' }} noWrap>
          {consoleTitle}
        </Typography>
      </Box>
      {/* The branch switcher is drawn as an outlined control here (its own
          component stays a plain button so other hosts can style it). */}
      <Box
        sx={{
          display: 'contents',
          '& .MuiButton-root': {
            height: 34,
            minHeight: 34,
            paddingInline: '10px 8px',
            border: 1,
            borderColor: 'surface.controlBorder',
            borderRadius: tokens.radius,
            bgcolor: 'surface.controlBg',
            color: 'text.primary',
            fontSize: 13.5,
            fontWeight: 500,
            marginInlineEnd: '2px',
            '&:hover': { borderColor: 'surface.controlBorderHover', bgcolor: 'surface.controlBg' },
          },
          '& .MuiButton-root .MuiButton-startIcon svg, & .MuiButton-root .MuiButton-endIcon svg': { fontSize: 18, color: 'text.disabled' },
        }}
      >
        <BranchSwitcher />
      </Box>
      <NotificationBell />
      <ThemeSwitch />
      <LanguageSwitch />
      <UserMenu />
    </Box>
  );
}
