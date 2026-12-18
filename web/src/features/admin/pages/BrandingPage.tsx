import { useRef, useState, type ChangeEvent, type ReactNode } from 'react';
import {
  Alert, Box, Button, Grid, LinearProgress, Stack, TextField, Typography,
} from '@mui/material';
import CloudUploadOutlined from '@mui/icons-material/CloudUploadOutlined';
import EmailOutlined from '@mui/icons-material/EmailOutlined';
import ImageOutlined from '@mui/icons-material/ImageOutlined';
import PhoneOutlined from '@mui/icons-material/PhoneOutlined';
import PlaceOutlined from '@mui/icons-material/PlaceOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import UndoOutlined from '@mui/icons-material/UndoOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useToast } from '@/shared/components/toastContext';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { putToUploadTicket, validateMediaFile, type MediaFileInfo } from '@/shared/api/media';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import { numericSx, tokens } from '@/shared/theme/theme';
import { SurfaceSection } from '../components/SurfaceSection';
import { tenantAdminApi, tenantAdminKeys, type BrandingFields, type TenantLetterhead } from '../api/tenantAdminApi';

/*
 * The tenant's letterhead (TenantBrandingEndpoints.cs):
 *  - GET  /tenant/branding  — any tenant staff; displayName falls back to the tenant name, logoUrl is a
 *    signed link that expires after ~5 minutes (null while the logo is processing or storage is down).
 *  - PUT  /tenant/branding  — TenantAdmin; FULL replace: blank fields become null (UpdateTenantBrandingRequestValidator).
 *  - POST /tenant/branding/logo/uploads → PUT bytes to the ticket → POST /tenant/branding/logo/{fileId}/confirm — TenantAdmin.
 */

type FieldKey = keyof BrandingFields;
type Draft = Record<FieldKey, string>;

/** Max lengths from UpdateTenantBrandingRequestValidator (OptionalText) and CommonRules.MaxEmailLength. */
const MAX: Record<FieldKey, number> = {
  displayName: 200, legalName: 200, address: 500, phone: 64, email: 320,
  taxRegistrationNumber: 64, commercialRegistrationNumber: 64, footerText: 500,
};
const LABEL: Record<FieldKey, string> = {
  displayName: 'tenantAdmin.branding.displayName', legalName: 'tenantAdmin.branding.legalName', address: 'tenantAdmin.branding.address',
  phone: 'tenantAdmin.branding.phone', email: 'tenantAdmin.branding.email', taxRegistrationNumber: 'tenantAdmin.branding.tax',
  commercialRegistrationNumber: 'tenantAdmin.branding.commercial', footerText: 'tenantAdmin.branding.footer',
};
/** Codes, phones and emails read left-to-right even in Arabic. */
const LTR_FIELDS: ReadonlySet<FieldKey> = new Set(['phone', 'email', 'taxRegistrationNumber', 'commercialRegistrationNumber']);
const LOGO_TYPES = ['image/jpeg', 'image/png', 'image/webp'] as const;
/** Signed logo links live ~5 minutes: refresh well before that. */
const LINK_REFRESH_MS = 4 * 60_000;
/** After a new logo is confirmed, poll briefly until the media worker marks it Ready. */
const PROCESSING_POLL_MS = 4_000;
const PROCESSING_POLL_WINDOW_MS = 90_000;

const ROLE_TENANT_ADMIN = 'TenantAdmin';

function draftOf(l: TenantLetterhead, tenantName: string | null | undefined): Draft {
  return {
    // The server echoes the tenant name when no display name is stored (no branding row yet, or a row created by a
    // logo upload). Keep the field blank then, so saving doesn't pin the current tenant name; printing is identical.
    displayName: !l.isConfigured || (tenantName != null && l.displayName === tenantName) ? '' : l.displayName,
    legalName: l.legalName ?? '', address: l.address ?? '', phone: l.phone ?? '', email: l.email ?? '',
    taxRegistrationNumber: l.taxRegistrationNumber ?? '', commercialRegistrationNumber: l.commercialRegistrationNumber ?? '', footerText: l.footerText ?? '',
  };
}

/** FluentValidation EmailAddress() (ASP.NET Core compatible mode): exactly one '@', neither first nor last. */
function isEmail(v: string): boolean {
  const at = v.indexOf('@');
  return at > 0 && at !== v.length - 1 && at === v.lastIndexOf('@');
}

function validate(d: Draft): Partial<Record<FieldKey, { key: string; max?: number }>> {
  const errors: Partial<Record<FieldKey, { key: string; max?: number }>> = {};
  for (const k of Object.keys(MAX) as FieldKey[]) {
    if (d[k].trim().length > MAX[k]) errors[k] = { key: 'tenantAdmin.branding.tooLong', max: MAX[k] };
  }
  const email = d.email.trim();
  if (email && !errors.email && !isEmail(email)) errors.email = { key: 'tenantAdmin.branding.invalidEmail' };
  return errors;
}

/** PUT is a full replace: every field is sent, blank as null. */
function toBody(d: Draft): BrandingFields {
  const v = (s: string) => (s.trim() ? s.trim() : null);
  return {
    displayName: v(d.displayName), legalName: v(d.legalName), address: v(d.address), phone: v(d.phone), email: v(d.email),
    taxRegistrationNumber: v(d.taxRegistrationNumber), commercialRegistrationNumber: v(d.commercialRegistrationNumber), footerText: v(d.footerText),
  };
}

/** Letterhead branding (TenantAdmin edits; other staff roles only see the preview). */
export function BrandingPage() {
  const { t } = useTranslation();
  const { role, profile } = useAccess();
  const canEdit = role === ROLE_TENANT_ADMIN;
  const tenantName = profile?.tenantName ?? null;
  // Set after a logo is confirmed: poll until its signed link shows up (bounded window).
  const [awaitingLogo, setAwaitingLogo] = useState<{ fileId: string; since: number } | null>(null);

  const q = useQuery({
    queryKey: tenantAdminKeys.branding,
    queryFn: tenantAdminApi.getBranding,
    staleTime: 60_000,
    refetchInterval: (query) => {
      const data = query.state.data;
      const processing = awaitingLogo && data?.logoFileId === awaitingLogo.fileId && !data.logoUrl
        && Date.now() - awaitingLogo.since < PROCESSING_POLL_WINDOW_MS;
      if (processing) return PROCESSING_POLL_MS;
      return data?.logoUrl ? LINK_REFRESH_MS : false;
    },
  });

  return (
    <Box>
      <PageHeader title={t('tenantAdmin.branding.title')} subtitle={t('tenantAdmin.branding.subtitle')} />
      {/* Keep the editor (and any unsaved draft) when a background refresh fails: only a first load without data errors out. */}
      {!q.data ? (q.isError ? <ErrorState onRetry={() => void q.refetch()} /> : <LoadingState />) : (
        <BrandingEditor
          key={fieldsKey(q.data, tenantName)}
          letterhead={q.data}
          tenantName={tenantName}
          canEdit={canEdit}
          onLogoConfirmed={(f) => setAwaitingLogo({ fileId: f.id, since: Date.now() })}
          onLogoBroken={() => {
            // A broken image usually means the ~5-minute signed link expired; refetch only then, so a bad link can't loop.
            const exp = q.data?.logoUrlExpiresAtUtc;
            if (exp && Date.parse(exp) - Date.now() < 30_000) void q.refetch();
          }}
        />
      )}
    </Box>
  );
}

/** Remount the form only when the saved text changes (not on every 4-minute logo-link refresh). */
function fieldsKey(l: TenantLetterhead, tenantName: string | null): string {
  return JSON.stringify([tenantName, l.isConfigured, l.displayName, l.legalName, l.address, l.phone, l.email, l.taxRegistrationNumber, l.commercialRegistrationNumber, l.footerText]);
}

function BrandingEditor({ letterhead, tenantName, canEdit, onLogoConfirmed, onLogoBroken }: {
  letterhead: TenantLetterhead; tenantName: string | null; canEdit: boolean; onLogoConfirmed: (f: MediaFileInfo) => void; onLogoBroken: () => void;
}) {
  const { t } = useTranslation();
  const initial = draftOf(letterhead, tenantName);
  // A signed link that failed to load is hidden (no broken-image icon) until a fresh link arrives.
  const [brokenUrl, setBrokenUrl] = useState<string | null>(null);
  const logoUrl = letterhead.logoUrl && letterhead.logoUrl !== brokenUrl ? letterhead.logoUrl : null;
  const logoBroken = () => {
    setBrokenUrl(letterhead.logoUrl);
    onLogoBroken();
  };
  const [draft, setDraft] = useState<Draft>(initial);
  const errors = validate(draft);
  const invalid = Object.keys(errors).length > 0;
  const dirty = (Object.keys(initial) as FieldKey[]).some((k) => initial[k] !== draft[k]);

  const save = useApiMutation({
    mutationFn: (body: BrandingFields) => tenantAdminApi.updateBranding(body),
    invalidate: [tenantAdminKeys.branding], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.branding.saved',
  });

  const field = (k: FieldKey, opts: { multiline?: boolean; helper?: string; placeholder?: string } = {}) => {
    const err = errors[k];
    const len = draft[k].length;
    const counter = opts.multiline ? `${len}/${MAX[k]}` : undefined;
    return (
      <TextField
        fullWidth
        size="small"
        label={t(LABEL[k])}
        value={draft[k]}
        disabled={!canEdit || save.isPending}
        onChange={(e) => setDraft((d) => ({ ...d, [k]: e.target.value }))}
        error={Boolean(err)}
        helperText={err ? t(err.key, { max: err.max }) : (opts.helper ?? counter)}
        placeholder={opts.placeholder}
        multiline={opts.multiline}
        minRows={opts.multiline ? 2 : undefined}
        slotProps={{
          htmlInput: { maxLength: MAX[k], dir: LTR_FIELDS.has(k) ? 'ltr' : 'auto', inputMode: k === 'email' ? 'email' : k === 'phone' ? 'tel' : undefined },
        }}
      />
    );
  };

  // Blank display name prints the organization name (server fallback).
  const fallbackName = letterhead.isConfigured ? (tenantName ?? letterhead.displayName) : letterhead.displayName;
  const preview = {
    displayName: draft.displayName.trim() || fallbackName,
    legalName: draft.legalName.trim(), address: draft.address.trim(), phone: draft.phone.trim(), email: draft.email.trim(),
    tax: draft.taxRegistrationNumber.trim(), commercial: draft.commercialRegistrationNumber.trim(), footer: draft.footerText.trim(),
  };

  return (
    <Grid container columnSpacing={4} rowSpacing={0}>
      <Grid size={{ xs: 12, lg: 7 }}>
        {canEdit && (
          <Alert severity="info" variant="outlined" sx={{ mb: tokens.sectionGap }}>{t('tenantAdmin.branding.replaceHint')}</Alert>
        )}
        <Box>
          <SurfaceSection title={t('tenantAdmin.branding.groupIdentity')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>{field('displayName', { helper: t('tenantAdmin.branding.displayNameHint'), placeholder: fallbackName })}</Grid>
              <Grid size={{ xs: 12, sm: 6 }}>{field('legalName')}</Grid>
            </Grid>
          </SurfaceSection>

          <SurfaceSection title={t('tenantAdmin.branding.groupContact')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12 }}>{field('address', { multiline: true })}</Grid>
              <Grid size={{ xs: 12, sm: 6 }}>{field('phone')}</Grid>
              <Grid size={{ xs: 12, sm: 6 }}>{field('email')}</Grid>
            </Grid>
          </SurfaceSection>

          <SurfaceSection title={t('tenantAdmin.branding.groupRegistration')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>{field('taxRegistrationNumber')}</Grid>
              <Grid size={{ xs: 12, sm: 6 }}>{field('commercialRegistrationNumber')}</Grid>
              <Grid size={{ xs: 12 }}>{field('footerText', { multiline: true })}</Grid>
            </Grid>
          </SurfaceSection>
        </Box>
        {canEdit && (
          <Stack
            direction={{ xs: 'column-reverse', sm: 'row' }}
            spacing={1.5}
            sx={{ mt: tokens.sectionGap, pt: 2, borderTop: '1px solid', borderColor: 'divider', alignItems: { sm: 'center' }, justifyContent: 'space-between' }}
          >
            <Box>{dirty && <StatusBadge tone="warning" indicator="diamond" label={t('tenantAdmin.branding.unsaved')} />}</Box>
            <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
              <Button variant="outlined" startIcon={<UndoOutlined />} disabled={!dirty || save.isPending} onClick={() => setDraft(initial)}>{t('tenantAdmin.common.cancel')}</Button>
              <Button variant="contained" startIcon={<SaveOutlined />} disabled={!dirty || invalid || save.isPending} onClick={() => save.mutate(toBody(draft))}>
                {t('tenantAdmin.common.save')}
              </Button>
            </Stack>
          </Stack>
        )}
      </Grid>

      <Grid size={{ xs: 12, lg: 5 }}>
        {/* Preview column: a rule above it when it stacks under the form, a sticky column beside it on wide screens. */}
        <Box
          sx={{
            position: { lg: 'sticky' }, top: { lg: 72 },
            mt: { xs: tokens.sectionGap, lg: 0 }, pt: { xs: tokens.sectionGap, lg: 0 },
            borderTop: { xs: '1px solid', lg: 0 }, borderColor: 'divider',
          }}
        >
          <SurfaceSection title={t('tenantAdmin.branding.preview')} description={letterhead.isConfigured ? undefined : t('tenantAdmin.branding.notConfigured')}>
            <LetterheadSheet logoUrl={logoUrl} onLogoBroken={logoBroken} {...preview} />
          </SurfaceSection>
          <LogoSection hasLogo={Boolean(letterhead.logoFileId)} logoUrl={logoUrl} canEdit={canEdit} onConfirmed={onLogoConfirmed} onLogoBroken={logoBroken} />
        </Box>
      </Grid>
    </Grid>
  );
}

/** A printed-page rendition of the letterhead: header band, body area, footer with registrations. */
function LetterheadSheet(p: {
  displayName: string; legalName: string; address: string; phone: string; email: string; tax: string; commercial: string; footer: string;
  logoUrl: string | null; onLogoBroken: () => void;
}) {
  const { t } = useTranslation();
  const hasContact = Boolean(p.address || p.phone || p.email);
  const hasFooter = Boolean(p.tax || p.commercial || p.footer);
  return (
    <Box
      sx={{
        bgcolor: 'background.paper', color: 'text.primary', border: '1px solid', borderColor: 'surface.frame', borderRadius: tokens.radius,
        aspectRatio: '1 / 1.2', display: 'flex', flexDirection: 'column', px: { xs: 2, sm: 3 }, pt: { xs: 2, sm: 3 }, pb: 2, overflow: 'hidden',
      }}
    >
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ alignItems: { sm: 'flex-start' }, justifyContent: 'space-between' }}>
        <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center', minWidth: 0 }}>
          {p.logoUrl && (
            <Box component="img" src={p.logoUrl} alt="" onError={p.onLogoBroken}
              sx={{ width: 56, height: 56, objectFit: 'contain', flexShrink: 0 }} />
          )}
          <Box sx={{ minWidth: 0 }}>
            <Typography dir="auto" sx={{ fontSize: 17, fontWeight: 600, lineHeight: 1.3, color: 'text.primary', overflowWrap: 'anywhere' }}>{p.displayName}</Typography>
            {p.legalName && <Typography dir="auto" sx={{ fontSize: 12, color: 'text.secondary', mt: 0.25, overflowWrap: 'anywhere' }}>{p.legalName}</Typography>}
          </Box>
        </Stack>
        {hasContact && (
          <Stack spacing={0.5} sx={{ flexShrink: 0, maxWidth: { sm: '48%' }, alignItems: { sm: 'flex-end' } }}>
            {p.address && <ContactLine icon={<PlaceOutlined sx={{ fontSize: 14 }} />} text={p.address} dir="auto" />}
            {p.phone && <ContactLine icon={<PhoneOutlined sx={{ fontSize: 14 }} />} text={p.phone} dir="ltr" />}
            {p.email && <ContactLine icon={<EmailOutlined sx={{ fontSize: 14 }} />} text={p.email} dir="ltr" />}
          </Stack>
        )}
      </Stack>

      <Box sx={{ mt: 2, height: 3, borderRadius: tokens.radiusXs, bgcolor: 'primary.main' }} />

      {/* Body area of the printed document. */}
      <Stack spacing={1.25} sx={{ flex: 1, py: 3 }} aria-hidden>
        {[92, 100, 84, 96, 60].map((w, i) => <Box key={i} sx={{ height: 6, width: `${w}%`, borderRadius: tokens.radiusXs, bgcolor: 'surface.line2' }} />)}
      </Stack>

      {hasFooter && (
        <Box sx={{ borderTop: '1px solid', borderColor: 'divider', pt: 1.25 }}>
          {(p.tax || p.commercial) && (
            <Stack direction="row" sx={{ flexWrap: 'wrap', columnGap: 2, rowGap: 0.5, justifyContent: 'center' }}>
              {p.tax && <FooterItem label={t('tenantAdmin.branding.tax')} value={p.tax} />}
              {p.commercial && <FooterItem label={t('tenantAdmin.branding.commercial')} value={p.commercial} />}
            </Stack>
          )}
          {p.footer && <Typography dir="auto" sx={{ fontSize: 11, color: 'text.secondary', textAlign: 'center', mt: 0.5, whiteSpace: 'pre-line', overflowWrap: 'anywhere' }}>{p.footer}</Typography>}
        </Box>
      )}
    </Box>
  );
}

function ContactLine({ icon, text, dir }: { icon: ReactNode; text: string; dir: 'ltr' | 'auto' }) {
  return (
    <Stack direction="row" spacing={0.75} sx={{ alignItems: 'flex-start', color: 'text.secondary', minWidth: 0 }}>
      <Box sx={{ display: 'flex', pt: '2px', color: 'primary.main' }}>{icon}</Box>
      <Typography dir={dir} sx={{ fontSize: 11.5, lineHeight: 1.5, color: 'text.secondary', overflowWrap: 'anywhere', whiteSpace: 'pre-line' }}>{text}</Typography>
    </Stack>
  );
}

function FooterItem({ label, value }: { label: string; value: string }) {
  return (
    <Typography component="span" sx={{ fontSize: 11, color: 'text.secondary' }}>
      {label}: <Box component="span" dir="ltr" sx={{ ...numericSx, color: 'text.primary', fontWeight: 600 }}>{value}</Box>
    </Typography>
  );
}

function LogoSection({ hasLogo, logoUrl, canEdit, onConfirmed, onLogoBroken }: {
  hasLogo: boolean; logoUrl: string | null; canEdit: boolean; onConfirmed: (f: MediaFileInfo) => void; onLogoBroken: () => void;
}) {
  const { t } = useTranslation();
  const { notify } = useToast();
  const input = useRef<HTMLInputElement>(null);

  const upload = useApiMutation({
    mutationFn: async (file: File) => {
      const ticket = await tenantAdminApi.requestLogoUpload(file);
      await putToUploadTicket(ticket, file);
      return tenantAdminApi.confirmLogo(ticket.fileId);
    },
    invalidate: [tenantAdminKeys.branding], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.branding.logoUploaded',
    onSuccess: (f) => onConfirmed(f),
  });

  const pick = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    const check = validateMediaFile(file, LOGO_TYPES);
    if (check === 'ok') upload.mutate(file);
    else notify(t(check === 'badType' ? 'tenantAdmin.branding.badType' : 'tenantAdmin.branding.tooLarge'), 'error');
  };

  const pending = hasLogo && !logoUrl;
  return (
    <SurfaceSection title={t('tenantAdmin.branding.logo')}>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2.5} sx={{ alignItems: { sm: 'center' } }}>
        <Box
          sx={{
            width: 112, height: 112, flexShrink: 0, borderRadius: tokens.radius, border: '1px dashed', borderColor: 'surface.frame', bgcolor: 'surface.sunk',
            display: 'flex', alignItems: 'center', justifyContent: 'center', overflow: 'hidden',
          }}
        >
          {logoUrl
            ? <Box component="img" src={logoUrl} alt={t('tenantAdmin.branding.logo')} onError={onLogoBroken} sx={{ maxWidth: '88%', maxHeight: '88%', objectFit: 'contain' }} />
            : <ImageOutlined aria-hidden sx={{ fontSize: 36, color: 'text.disabled' }} />}
        </Box>
        <Stack spacing={1} sx={{ minWidth: 0 }}>
          <Typography variant="body2" sx={{ color: pending ? 'status.warn' : 'text.secondary' }}>
            {logoUrl ? t('tenantAdmin.branding.logoHint') : pending ? t('tenantAdmin.branding.logoPending') : t('tenantAdmin.branding.noLogo')}
          </Typography>
          {!logoUrl && !pending && canEdit && <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('tenantAdmin.branding.logoHint')}</Typography>}
          {canEdit && (
            <Box>
              <input ref={input} type="file" hidden accept={LOGO_TYPES.join(',')} onChange={pick} aria-label={t('tenantAdmin.branding.uploadLogo')} />
              <Button variant="outlined" startIcon={<CloudUploadOutlined />} disabled={upload.isPending} onClick={() => input.current?.click()}>
                {t('tenantAdmin.branding.uploadLogo')}
              </Button>
            </Box>
          )}
        </Stack>
      </Stack>
      {upload.isPending && <LinearProgress aria-label={t('tenantAdmin.branding.uploadLogo')} sx={{ mt: 2 }} />}
    </SurfaceSection>
  );
}
