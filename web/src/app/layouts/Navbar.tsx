import { useState } from 'react';
import {
  Avatar,
  Box,
  Button,
  Divider,
  IconButton,
  ListItemIcon,
  Menu,
  MenuItem,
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
import { useUiStore } from '@/app/store/uiStore';
import { useLogout } from '@/features/auth/hooks/useLogout';

/** Theme toggle (restored from the old project): persists in localStorage. */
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

export function LanguageSwitcher() {
  const { t } = useTranslation();
  const { language, setLanguage } = useUiStore();
  const next = language === 'en' ? 'ar' : 'en';
  const nextName = next === 'ar' ? t('common.arabic') : t('common.english');
  // Literal query (MUI `down('sm')` = max-width 599.95px): the theme
  // callback form needs a ThemeProvider, and the login page renders in
  // tests without one — the app uses the default MUI breakpoints, so the
  // literal is equivalent.
  const compact = useMediaQuery('(max-width:599.95px)');
  const label = t('common.switchLanguage', { language: nextName });
  return compact ? (
    <Tooltip title={label}>
      <IconButton color="inherit" onClick={() => setLanguage(next)} aria-label={label}>
        <Translate />
      </IconButton>
    </Tooltip>
  ) : (
    <Button color="inherit" startIcon={<Translate />} onClick={() => setLanguage(next)} aria-label={label} sx={{ fontWeight: 500 }}>
      {nextName}
    </Button>
  );
}

function UserMenu() {
  const { t } = useTranslation();
  const user = useAuthStore((s) => s.user);
  const direction = useUiStore((s) => s.direction);
  const logout = useLogout();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  if (!user) return null;

  // v2 sessions carry only id + role (no name/email — the backend has no
  // GET /me endpoint, contract §7), so the avatar shows role initials.
  const initials = user.role.slice(0, 2).toUpperCase();
  // The avatar sits at the inline-end edge; the menu opens inward from that same edge in both directions.
  const edge = direction === 'rtl' ? 'left' : 'right';

  return (
    <>
      <IconButton onClick={(e) => setAnchor(e.currentTarget)} aria-label={user.role} aria-haspopup="menu" sx={{ ms: 0.5 }}>
        <Avatar sx={{ width: 34, height: 34, fontSize: 14, bgcolor: 'secondary.main', color: '#fff' }}>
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
          <Typography sx={{ fontWeight: 600 }}>{user.role}</Typography>
          <Typography variant="caption" color="text.secondary" component="div" sx={{ overflowWrap: 'anywhere' }}>
            {user.id}
          </Typography>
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

export function Navbar({ onMenuClick }: NavbarProps) {
  const { t } = useTranslation();
  return (
    <Box
      component="header"
      sx={{
        position: 'sticky',
        top: 0,
        zIndex: (th) => th.zIndex.appBar,
        height: 64,
        px: { xs: 2, sm: 3, md: 4 },
        display: 'flex',
        alignItems: 'center',
        gap: 0.5,
        bgcolor: 'background.paper',
        color: 'text.primary',
        borderBottom: 1,
        borderColor: 'divider',
        boxShadow: '0 1px 3px rgba(16,24,40,0.05)',
      }}
    >
      <IconButton onClick={onMenuClick} aria-label={t('common.menu')} sx={{ display: { md: 'none' } }}>
        <MenuIcon />
      </IconButton>
      <Typography sx={{ fontWeight: 700, color: 'primary.dark', ms: { xs: 0.5, md: 0 } }} noWrap>
        {t('nav.console')}
      </Typography>
      <Box sx={{ flex: 1 }} />
      <LanguageSwitcher />
      <ThemeToggle />
      <UserMenu />
    </Box>
  );
}
