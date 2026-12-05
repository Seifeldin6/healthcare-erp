import { Box, Chip, List, ListItemButton, ListItemIcon, ListItemText, Typography } from '@mui/material';
import MedicalServicesOutlined from '@mui/icons-material/MedicalServicesOutlined';
import { NavLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { pathFor, routeRegistry } from '@/app/router/routeRegistry';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { tokens } from '@/shared/theme/theme';

interface SidebarProps {
  onNavigate?: () => void;
}

/**
 * Navigation generated from the registry, FILTERED by access — a user must
 * never see a nav entry they cannot open (the check covers module,
 * permission AND role; the availability entry is pharmacist-only).
 * Entries without a component yet are still clickable and lead to the Soon
 * placeholder page (with a "Soon" chip), unlike the old project where they
 * were disabled buttons.
 */
export function Sidebar({ onNavigate }: SidebarProps) {
  const { t } = useTranslation();
  const { check, entitlements, role } = useAccess();

  const items = routeRegistry.filter((r) => !r.hideInNav && check(r.access).allowed);

  return (
    <Box
      sx={{
        height: '100%',
        display: 'flex',
        flexDirection: 'column',
        // Flat navy (old project) — darker in dark mode.
        bgcolor: (th) => (th.palette.mode === 'dark' ? tokens.sidebarDark : tokens.navy),
        color: '#fff',
      }}
    >
      <Box sx={{ px: 2.5, py: 2.5, display: 'flex', alignItems: 'center', gap: 1.5 }}>
        <Box
          aria-hidden
          sx={{
            width: 40,
            height: 40,
            borderRadius: 2,
            bgcolor: tokens.teal,
            display: 'grid',
            placeItems: 'center',
            flexShrink: 0,
          }}
        >
          <MedicalServicesOutlined sx={{ color: '#fff' }} />
        </Box>
        <Box sx={{ minWidth: 0 }}>
          <Typography sx={{ fontWeight: 700, lineHeight: 1.3 }}>{t('common.appName')}</Typography>
          <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.7)' }}>
            {t('nav.console')}
          </Typography>
        </Box>
      </Box>

      {/* Section caption so the nav reads as a menu, not a bare list. */}
      <Typography
        variant="caption"
        sx={{ px: 3, pt: 1, pb: 0.5, color: 'rgba(255,255,255,0.5)', fontWeight: 600, letterSpacing: '0.08em' }}
      >
        {t('nav.menu')}
      </Typography>
      <List component="nav" aria-label={t('nav.console')} sx={{ px: 1.5, flex: 1, overflowY: 'auto' }}>
        {items.map((item) => {
          const available = Boolean(item.component);
          const label = t(`nav.${item.labelKey}`);
          const content = (
            <>
              <ListItemIcon sx={{ minWidth: 38, color: 'inherit', alignSelf: 'flex-start', mt: 0.25 }}>
                {item.icon}
              </ListItemIcon>
              {/* Labels wrap (never clip) so long Arabic names stay readable. */}
              <ListItemText
                primary={label}
                slotProps={{
                  primary: {
                    sx: { fontSize: 14.5, fontWeight: 500, lineHeight: 1.45, whiteSpace: 'normal', overflowWrap: 'anywhere' },
                  },
                }}
                sx={{ my: 0 }}
              />
              {!available && (
                <Chip
                  size="small"
                  label={t('common.soon')}
                  sx={{ height: 20, fontSize: 11, ms: 1, flexShrink: 0, color: 'rgba(255,255,255,0.85)', bgcolor: 'rgba(255,255,255,0.12)' }}
                />
              )}
            </>
          );
          const sx = {
            borderRadius: 2,
            mb: 0.5,
            py: 1,
            color: 'rgba(255,255,255,0.86)',
            alignItems: 'center',
            borderInlineStart: '3px solid transparent',
            '&:hover': { bgcolor: 'rgba(255,255,255,0.08)' },
            '&.active': {
              bgcolor: 'rgba(61,184,196,0.22)',
              color: '#fff',
              borderInlineStartColor: tokens.tealLight,
              '& .MuiListItemText-primary': { fontWeight: 700 },
            },
          } as const;
          return (
            <ListItemButton
              key={item.id}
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
              sx={sx}
              aria-label={available ? label : `${label} — ${t('common.soon')}`}
            >
              {content}
            </ListItemButton>
          );
        })}
      </List>

      <Box sx={{ p: 2, borderTop: '1px solid rgba(255,255,255,0.12)' }}>
        {entitlements?.tenant && (
          <Box sx={{ mb: 1.5 }}>
            <Typography variant="body2" sx={{ fontWeight: 600 }}>
              {entitlements.tenant.name}
            </Typography>
            {entitlements.planName && (
              <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.7)' }}>
                {entitlements.planName}
                {entitlements.subscriptionStatus ? ` · ${entitlements.subscriptionStatus}` : ''}
              </Typography>
            )}
          </Box>
        )}
        {role && (
          <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.6)', display: 'block', lineHeight: 1.5 }}>
            {role}
          </Typography>
        )}
      </Box>
    </Box>
  );
}
