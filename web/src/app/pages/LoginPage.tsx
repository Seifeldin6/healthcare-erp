import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from 'react';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Collapse,
  IconButton,
  InputAdornment,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import PersonOutline from '@mui/icons-material/PersonOutlined';
import LockOutlined from '@mui/icons-material/LockOutlined';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import ArrowBack from '@mui/icons-material/ArrowBack';
import ArrowForward from '@mui/icons-material/ArrowForward';
import Visibility from '@mui/icons-material/Visibility';
import VisibilityOff from '@mui/icons-material/VisibilityOff';
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm } from 'react-hook-form';
import { useTranslation } from 'react-i18next';
import { z } from 'zod';
import { peekSessionNotice } from '@/shared/api/sessionNotice';
import { loginErrorKey, useLogin } from '@/features/auth/hooks/useLogin';
import { AuthLayout } from '@/app/layouts/AuthLayout';
import { useUiStore } from '@/app/store/uiStore';

/** The schema carries i18n KEYS as messages; the form translates them when it renders. */
const loginSchema = z.object({
  emailOrPhone: z.string().trim().min(1, 'auth.login.required.emailOrPhone'),
  password: z.string().min(1, 'auth.login.required.password'),
});

type LoginForm = z.infer<typeof loginSchema>;

/** Leading icon for a text field. */
const leadIcon = (icon: ReactNode) => (
  <InputAdornment position="start" sx={{ color: 'text.secondary', '& svg': { fontSize: 20 } }}>
    {icon}
  </InputAdornment>
);

/**
 * Login form for every console (consultant, doctor, reception, nurse,
 * tenant admin, super admin): email-or-phone + password, validated with
 * Zod, wired to POST /core/auth/login (see authService). On success
 * useLogin stores the session and navigates home (or back to the page
 * that required login). On failure the form shows an inline error — the
 * message comes from loginErrorKey, which maps the backend's error
 * `code` when present and falls back to the HTTP status.
 *
 * UX rules applied (ui-ux-pro-max):
 * - Empty fields are reported on submit, with a visible message and
 *   focus moved to the first invalid field.
 * - A server error is an alert that takes focus, so keyboard and
 *   screen-reader users land on it; the typed values stay in place.
 * - Password managers and paste work (autocomplete attributes, no
 *   paste blocking); the password can be shown; Caps Lock is flagged.
 * - There is no "forgot password" endpoint on the backend yet, so the
 *   link only explains who can reset it — it is not a dead link.
 *
 * Pharmacist self-registration is GONE from the backend (P0-9), so
 * there is no sign-up link here.
 */
export function LoginPage() {
  const { t } = useTranslation();
  const login = useLogin();
  const direction = useUiStore((s) => s.direction);
  const [showPassword, setShowPassword] = useState(false);
  const [capsLock, setCapsLock] = useState(false);
  const [forgotOpen, setForgotOpen] = useState(false);
  const errorRef = useRef<HTMLDivElement>(null);
  // Why the previous session ended (revoked / expired / deactivated), shown once.
  const [notice] = useState(() => peekSessionNotice());
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<LoginForm>({ resolver: zodResolver(loginSchema) });

  const ForwardIcon = direction === 'rtl' ? ArrowBack : ArrowForward;
  const passwordField = register('password');

  // A failed login moves focus to the alert so it is announced and found.
  useEffect(() => {
    if (login.error) errorRef.current?.focus();
  }, [login.error]);

  const trackCapsLock = (e: KeyboardEvent) => setCapsLock(e.getModifierState('CapsLock'));

  // NOTE: a logged-in user who lands on /login is bounced home by the
  // route loader in routes.tsx, not here — a redirect inside this page
  // races the post-login navigation to `from` (see routes.tsx).

  return (
    <AuthLayout>
      <Typography variant="h4" component="h1" sx={{ fontSize: 22, fontWeight: 600, mb: 0.75 }}>
        {t('auth.login.title')}
      </Typography>
      <Typography sx={{ color: 'text.secondary', mb: 3.5 }}>{t('uiAuth.signIn')}</Typography>

      <Stack component="form" noValidate onSubmit={(e) => void handleSubmit((v) => login.mutate(v))(e)} sx={{ gap: 2.25 }}>
        <TextField
          label={t('auth.login.emailOrPhone')}
          autoComplete="username"
          autoFocus
          error={Boolean(errors.emailOrPhone)}
          helperText={errors.emailOrPhone?.message ? t(errors.emailOrPhone.message) : undefined}
          slotProps={{
            input: { startAdornment: leadIcon(<PersonOutline />) },
            htmlInput: { autoCapitalize: 'none', spellCheck: false },
          }}
          {...register('emailOrPhone')}
        />
        <TextField
          label={t('auth.login.password')}
          type={showPassword ? 'text' : 'password'}
          autoComplete="current-password"
          error={Boolean(errors.password)}
          helperText={errors.password?.message ? t(errors.password.message) : capsLock ? t('auth.login.capsLock') : undefined}
          onKeyDown={trackCapsLock}
          onKeyUp={trackCapsLock}
          slotProps={{
            input: {
              startAdornment: leadIcon(<LockOutlined />),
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
          {...passwordField}
          onBlur={(e) => {
            setCapsLock(false);
            void passwordField.onBlur(e);
          }}
        />

        <Box sx={{ mt: -1, display: 'flex', justifyContent: 'flex-end' }}>
          <Button
            size="small"
            variant="text"
            aria-expanded={forgotOpen}
            aria-controls="forgot-help"
            onClick={() => setForgotOpen((o) => !o)}
            sx={{ minHeight: 32, px: 1 }}
          >
            {t('auth.login.forgot')}
          </Button>
        </Box>
        <Collapse in={forgotOpen} unmountOnExit sx={{ mt: -1 }}>
          <Typography id="forgot-help" variant="body2" color="text.secondary">
            {t('auth.login.forgotHelp')}
          </Typography>
        </Collapse>

        {notice && !login.error && (
          <Alert severity="warning" variant="outlined" role="status">
            {t(`contractFixes.session.${notice}`)}
          </Alert>
        )}
        {login.error && (
          <Alert ref={errorRef} tabIndex={-1} severity="error" variant="outlined" >
            {t(loginErrorKey(login.error))}
          </Alert>
        )}
        <Button
          type="submit"
          variant="contained"
          size="large"
          fullWidth
          disabled={login.isPending}
          aria-busy={login.isPending}
          startIcon={login.isPending ? <CircularProgress size={18} color="inherit" /> : undefined}
          endIcon={login.isPending ? undefined : <ForwardIcon />}
          sx={{ mt: 0.5, minHeight: 44, fontSize: 15, fontWeight: 600 }}
        >
          {login.isPending ? t('auth.login.signingIn') : t('auth.login.submit')}
        </Button>
      </Stack>

      <Stack
        direction="row"
        sx={{ mt: 3, pt: 2, gap: 1, alignItems: 'flex-start', borderTop: 1, borderColor: 'divider', color: 'text.secondary' }}
      >
        <InfoOutlined sx={{ fontSize: 18, mt: '2px' }} />
        <Typography variant="body2">{t('auth.login.patientsNote')}</Typography>
      </Stack>
    </AuthLayout>
  );
}
