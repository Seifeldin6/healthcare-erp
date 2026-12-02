import { useState } from 'react';
import { Alert, Box, Button, IconButton, InputAdornment, Stack, TextField, Typography } from '@mui/material';
import MedicalServicesOutlined from '@mui/icons-material/MedicalServicesOutlined';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';
import { loginErrorKey, useLogin } from '@/features/auth/hooks/useLogin';
import { LanguageSwitcher, ThemeToggle } from '@/app/layouts/Navbar';
import { tokens } from '@/shared/theme/theme';

const loginSchema = z.object({
  emailOrPhone: z.string().trim().min(1),
  password: z.string().min(1),
});

type LoginForm = z.infer<typeof loginSchema>;

/**
 * Real login form: email-or-phone + password, validated with Zod, wired to
 * POST /core/auth/login (see authService). On success useLogin stores the
 * session and navigates home (or back to the page that required login).
 * On failure the form shows an inline error — the message comes from
 * loginErrorKey, which maps the backend's error `code` when present
 * (integration guide §7) and falls back to the HTTP status (contract §4.5:
 * 401 = wrong credentials, 403 = inactive account, both with no body).
 *
 * Design (old project, 2026-11-30 redesign): a two-column grid — a flat
 * navy brand panel (teal logo mark + app name + tagline) beside the form
 * on desktop, collapsing to a compact teal brand bar on mobile. The form
 * side has the language switcher + dark-mode toggle at the top, and the
 * form itself is plain (no card) with a show/hide password toggle. The
 * form logic (fields, validation, submit, errors) is unchanged.
 */
export function LoginPage() {
  const { t } = useTranslation();
  const login = useLogin();
  const [showPassword, setShowPassword] = useState(false);
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<LoginForm>({ resolver: zodResolver(loginSchema) });

  // NOTE: a logged-in user who lands on /login is bounced home by the
  // route loader in routes.tsx, not here — a redirect inside this page
  // races the post-login navigation to `from` (see routes.tsx).

  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', gridTemplateColumns: { xs: '1fr', md: '5fr 6fr' }, bgcolor: 'background.default' }}>
      <Box
        sx={{
          display: { xs: 'none', md: 'flex' },
          flexDirection: 'column',
          justifyContent: 'space-between',
          p: 6,
          bgcolor: tokens.navy,
          color: '#fff',
        }}
      >
        <Stack direction="row" sx={{ gap: 1.5, alignItems: 'center' }}>
          <Box aria-hidden sx={{ width: 40, height: 40, borderRadius: 2, bgcolor: tokens.teal, display: 'grid', placeItems: 'center' }}>
            <MedicalServicesOutlined />
          </Box>
          <Typography sx={{ fontWeight: 700, fontSize: 18 }}>{t('common.appName')}</Typography>
        </Stack>
        <Box sx={{ maxWidth: 460 }}>
          <Typography variant="h3" component="p" sx={{ fontWeight: 600, lineHeight: 1.25 }}>
            {t('auth.login.brandTagline')}
          </Typography>
        </Box>
        <Box />
      </Box>

      <Box sx={{ display: 'flex', flexDirection: 'column', p: { xs: 2, md: 4 } }}>
        <Stack direction="row" sx={{ justifyContent: 'flex-end', color: 'text.primary' }}>
          <LanguageSwitcher />
          <ThemeToggle />
        </Stack>
        <Box sx={{ flex: 1, display: 'grid', placeItems: 'center' }}>
          <Box sx={{ width: '100%', maxWidth: 420 }}>
            {/* Compact brand bar on small screens (the side panel is hidden). */}
            <Box sx={{ display: { xs: 'flex', md: 'none' }, alignItems: 'center', justifyContent: 'center', gap: 1.5, mb: 3 }}>
              <Box
                aria-hidden
                sx={{
                  width: 44,
                  height: 44,
                  borderRadius: 2,
                  bgcolor: tokens.teal,
                  display: 'grid',
                  placeItems: 'center',
                  flexShrink: 0,
                }}
              >
                <MedicalServicesOutlined sx={{ color: '#fff', fontSize: 26 }} />
              </Box>
              <Typography variant="h5" sx={{ fontWeight: 700, color: 'primary.main' }}>
                {t('common.appName')}
              </Typography>
            </Box>

            <Typography variant="h4" component="h1" sx={{ mb: 0.5 }}>{t('auth.login.title')}</Typography>
            <Typography color="text.secondary" sx={{ mb: 3 }}>{t('auth.login.subtitle')}</Typography>

            <Stack component="form" onSubmit={(e) => void handleSubmit((v) => login.mutate(v))(e)} sx={{ gap: 2.25 }}>
              <TextField
                label={t('auth.login.emailOrPhone')}
                autoComplete="username"
                error={Boolean(errors.emailOrPhone)}
                helperText={errors.emailOrPhone?.message}
                {...register('emailOrPhone')}
              />
              <TextField
                label={t('auth.login.password')}
                type={showPassword ? 'text' : 'password'}
                autoComplete="current-password"
                error={Boolean(errors.password)}
                helperText={errors.password?.message}
                slotProps={{
                  input: {
                    endAdornment: (
                      <InputAdornment position="end">
                        <IconButton
                          edge="end"
                          onClick={() => setShowPassword((s) => !s)}
                          aria-label={showPassword ? t('auth.login.hidePassword') : t('auth.login.showPassword')}
                        >
                          {showPassword ? <VisibilityOff /> : <Visibility />}
                        </IconButton>
                      </InputAdornment>
                    ),
                  },
                }}
                {...register('password')}
              />
              <Button type="submit" variant="contained" size="large" fullWidth disabled={login.isPending}>
                {login.isPending ? t('common.loading') : t('auth.login.submit')}
              </Button>
              {login.error && (
                <Alert severity="error" variant="outlined">
                  {t(loginErrorKey(login.error))}
                </Alert>
              )}
            </Stack>
          </Box>
        </Box>
      </Box>
    </Box>
  );
}
