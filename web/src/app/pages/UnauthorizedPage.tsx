import type { ReactNode } from 'react';
import LockOutlined from '@mui/icons-material/LockOutlined';
import { Box, Button, Stack, Typography } from '@mui/material';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { BackArrowIcon } from '@/shared/components/BackArrowIcon';

/**
 * Standalone "unauthorized" page (route /unauthorized). Same content as
 * the in-shell AccessDenied for the permission case — kept as its own
 * route so it can be linked to directly. Back returns to the previous
 * page; Home goes to the public home page.
 */
export default function UnauthorizedPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  return (
    <StandaloneNotice
      icon={<LockOutlined aria-hidden sx={{ fontSize: 40, color: 'text.secondary' }} />}
      title={t('access.unauthorizedTitle')}
      body={t('access.unauthorizedBody')}
      actions={(
        <>
          <Button variant="outlined" startIcon={<BackArrowIcon />} onClick={() => void navigate(-1)}>
            {t('uiCommon.back')}
          </Button>
          <Button component={RouterLink} to="/" variant="contained">
            {t('nav.home')}
          </Button>
        </>
      )}
    />
  );
}

/** Centred notice on the plain page surface: an outline icon, a 22/600 heading, one line of guidance, the next steps. */
function StandaloneNotice({ icon, title, body, actions }: { icon: ReactNode; title: string; body: string; actions: ReactNode }) {
  return (
    <Box component="main" sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', px: 2, py: 4 }}>
      <Stack spacing={1.5} sx={{ alignItems: 'center', textAlign: 'center', maxWidth: 480 }}>
        {icon}
        <Typography component="h1" sx={{ fontSize: 22, fontWeight: 600, lineHeight: 1.3, textWrap: 'balance' }}>{title}</Typography>
        <Typography sx={{ fontSize: 14, color: 'text.secondary', lineHeight: 1.6 }}>{body}</Typography>
        <Stack direction="row" spacing={1} useFlexGap sx={{ pt: 1, flexWrap: 'wrap', justifyContent: 'center' }}>
          {actions}
        </Stack>
      </Stack>
    </Box>
  );
}
