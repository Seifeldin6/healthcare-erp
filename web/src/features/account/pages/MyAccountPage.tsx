import { useEffect, useMemo, useRef, useState, type ChangeEvent } from 'react';
import {
  Avatar, Box, Button, FormControlLabel, LinearProgress, MenuItem, Stack, Switch, Table, TableBody, TableCell, TableContainer,
  TableHead, TableRow, TextField, Tooltip, Typography,
} from '@mui/material';
import LockOutlined from '@mui/icons-material/LockOutlined';
import LogoutOutlined from '@mui/icons-material/LogoutOutlined';
import CloudUploadOutlined from '@mui/icons-material/CloudUploadOutlined';
import DeleteOutline from '@mui/icons-material/DeleteOutlined';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { useToast } from '@/shared/components/toastContext';
import { apiFetch } from '@/shared/api/client';
import { putToUploadTicket, validateMediaFile, type MediaFileInfo, type MediaUploadTicket } from '@/shared/api/media';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { formatDateTime } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { SurfaceSection } from '@/features/admin/components/SurfaceSection';
import { TENANT_ADMIN_ERRORS } from '@/shared/i18n/locales/modules/tenantAdmin';
import type { SessionResponse } from '@/features/session/api/sessionApi';
import {
  tenantAdminApi, tenantAdminKeys, type LegalAcceptanceResponse, type PreferenceItem, type PreferencesResponse,
} from '@/features/admin/api/tenantAdminApi';

/**
 * "My account" for any signed-in user: profile photo (`ProfileEndpoints.cs`), own sign-in
 * sessions (`SessionEndpoints.cs`), notification preferences (`NotificationChannelEndpoints.cs`)
 * and accepted legal documents (`LegalEndpoints.cs`).
 */
export function MyAccountPage() {
  const { t } = useTranslation();
  return (
    <Box>
      <PageHeader title={t('tenantAdmin.account.title')} subtitle={t('tenantAdmin.account.subtitle')} />
      <Box>
        <PhotoSection />
        <SessionsSection />
        <PreferencesSection />
        <AcceptancesSection />
      </Box>
    </Box>
  );
}

/* ------------------------------------------------------------- profile photo */

/**
 * Profile photo, direct-upload flow (`ProfileEndpoints.cs`, any signed-in user):
 * POST /core/me/photo/uploads → PUT the bytes to the signed URL → POST /core/me/photo/{fileId}/confirm;
 * DELETE /core/me/photo clears it (204 even without a photo). The link is served by GET /core/me
 * (`photoUrl`) once the media worker marks the file Ready.
 */
const profilePhotoApi = {
  requestUpload: (file: File) =>
    apiFetch<MediaUploadTicket>('/core/me/photo/uploads', { method: 'POST', body: { fileName: file.name, contentType: file.type, sizeBytes: file.size } }),
  confirm: (fileId: string) => apiFetch<MediaFileInfo>(`/core/me/photo/${fileId}/confirm`, { method: 'POST' }),
  remove: () => apiFetch<void>('/core/me/photo', { method: 'DELETE' }),
};

const PHOTO_TYPES = ['image/jpeg', 'image/png', 'image/webp'] as const;
/** `ProfileEndpoints.PartitionOf`: tenant staff with a tenant, or a patient; anyone else gets 400 PHOTO_NOT_SUPPORTED. */
const PHOTO_STAFF_ROLES: ReadonlySet<string> = new Set(['TenantAdmin', 'Reception', 'Doctor', 'Nurse']);
const PHOTO_POLL_MS = 4_000;
const PHOTO_POLL_WINDOW_MS = 90_000;
const PHOTO_ERRORS: Record<string, string> = {
  ...TENANT_ADMIN_ERRORS,
  PHOTO_NOT_SUPPORTED: 'reportsExtra.photo.errors.PHOTO_NOT_SUPPORTED',
  FILE_NOT_FOUND: 'reportsExtra.photo.errors.FILE_NOT_FOUND',
};

function PhotoSection() {
  const { t } = useTranslation();
  const { notify } = useToast();
  const { role, profile, refresh } = useAccess();
  const input = useRef<HTMLInputElement>(null);
  const [confirmRemove, setConfirmRemove] = useState(false);
  // Set after a confirm: refresh the profile until the new photo's link appears (bounded window).
  const [awaitingSince, setAwaitingSince] = useState<number | null>(null);

  const supported = role === 'Patient' || (role !== null && PHOTO_STAFF_ROLES.has(role) && Boolean(profile?.tenantId));
  const photoUrl = profile?.photoUrl ?? null;
  const processing = awaitingSince !== null && !photoUrl;

  useEffect(() => {
    if (awaitingSince === null) return;
    if (photoUrl || Date.now() - awaitingSince > PHOTO_POLL_WINDOW_MS) {
      setAwaitingSince(null);
      return;
    }
    const id = setInterval(() => {
      if (Date.now() - awaitingSince > PHOTO_POLL_WINDOW_MS) setAwaitingSince(null);
      else void refresh();
    }, PHOTO_POLL_MS);
    return () => clearInterval(id);
  }, [awaitingSince, photoUrl, refresh]);

  const upload = useApiMutation({
    mutationFn: async (file: File) => {
      const ticket = await profilePhotoApi.requestUpload(file);
      await putToUploadTicket(ticket, file);
      return profilePhotoApi.confirm(ticket.fileId);
    },
    errorCodes: PHOTO_ERRORS, success: 'reportsExtra.photo.uploaded',
    // The old link stays in the cached profile until it is re-read: wait for that before polling.
    onSuccess: () => { void refresh().then(() => setAwaitingSince(Date.now())); },
  });
  const remove = useApiMutation({
    mutationFn: () => profilePhotoApi.remove(),
    errorCodes: PHOTO_ERRORS, success: 'reportsExtra.photo.removed',
    onSuccess: () => { setConfirmRemove(false); setAwaitingSince(null); void refresh(); },
  });

  const pick = (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    const check = validateMediaFile(file, PHOTO_TYPES);
    if (check === 'ok') upload.mutate(file);
    else notify(t(check === 'badType' ? 'reportsExtra.photo.badType' : 'reportsExtra.photo.tooLarge'), 'error');
  };

  const name = profile?.fullName ?? '';
  const initials = name.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0]).join('').toUpperCase();
  const busy = upload.isPending || remove.isPending;

  return (
    <SurfaceSection title={t('reportsExtra.photo.title')} description={t('reportsExtra.photo.description')}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2.5} sx={{ alignItems: { sm: 'center' } }}>
            <Avatar
              src={photoUrl ?? undefined}
              alt={photoUrl ? t('reportsExtra.photo.alt', { name }) : ''}
              sx={{ width: 88, height: 88, fontSize: 30, fontWeight: 600, bgcolor: 'primary.light', color: 'primary.main', border: '1px solid', borderColor: 'surface.primaryLine' }}
            >
              {initials}
            </Avatar>
            <Stack spacing={1} sx={{ minWidth: 0 }}>
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                {!supported
                  ? t('reportsExtra.photo.notSupported')
                  : processing
                    ? t('reportsExtra.photo.processing')
                    : photoUrl ? t('reportsExtra.photo.hint') : t('reportsExtra.photo.none')}
              </Typography>
              {supported && !photoUrl && !processing && (
                <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('reportsExtra.photo.hint')}</Typography>
              )}
              {supported && (
                <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap' }}>
                  <input ref={input} type="file" hidden accept={PHOTO_TYPES.join(',')} onChange={pick} aria-label={t('reportsExtra.photo.upload')} />
                  <Button variant="outlined" startIcon={<CloudUploadOutlined />} disabled={busy} onClick={() => input.current?.click()}>
                    {photoUrl || processing ? t('reportsExtra.photo.change') : t('reportsExtra.photo.upload')}
                  </Button>
                  {(photoUrl || processing) && (
                    <Button color="error" startIcon={<DeleteOutline />} disabled={busy} onClick={() => setConfirmRemove(true)}>
                      {t('reportsExtra.photo.remove')}
                    </Button>
                  )}
                </Stack>
              )}
            </Stack>
          </Stack>
          {upload.isPending && <LinearProgress aria-label={t('reportsExtra.photo.upload')} sx={{ mt: 2 }} />}
      <ConfirmDialog
        open={confirmRemove} title={t('reportsExtra.photo.removeTitle')} message={t('reportsExtra.photo.removeConfirm')}
        confirmLabel={t('reportsExtra.photo.remove')} destructive loading={remove.isPending}
        onConfirm={() => remove.mutate()} onClose={() => !remove.isPending && setConfirmRemove(false)}
      />
    </SurfaceSection>
  );
}

/* ------------------------------------------------------------------ sessions */

function SessionsSection() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [includeEnded, setIncludeEnded] = useState(false);
  const [page, setPage] = useState(1);
  const [ending, setEnding] = useState<SessionResponse | null>(null);
  const q = useQuery({
    queryKey: tenantAdminKeys.mySessions(includeEnded, page),
    queryFn: () => tenantAdminApi.mySessions(includeEnded, page),
    placeholderData: keepPreviousData,
  });
  const signOut = useApiMutation({
    mutationFn: (id: string) => tenantAdminApi.signOutMySession(id),
    // Both caches list the caller's sessions: this page's and the session feature's own (`sessionKeys.mySessions`).
    invalidate: [['me', 'sessions'], ['session', 'me', 'sessions']], errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.account.signedOut',
    onSuccess: () => setEnding(null),
  });

  // Signing out the last open session of a later page leaves that page empty: step back to the last real page.
  const totalPages = q.data?.totalPages;
  useEffect(() => {
    if (totalPages !== undefined && totalPages > 0 && page > totalPages) setPage(totalPages);
  }, [page, totalPages]);

  const branchLabel = (s: SessionResponse) => s.branchName ?? t('tenantAdmin.staff.noBranch');
  const lastSeen = (s: SessionResponse) => (s.lastSeenAtUtc
    ? <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(s.lastSeenAtUtc, language)}</Box>
    : t('tenantAdmin.common.never'));
  const signedIn = (s: SessionResponse) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(s.signedInAtUtc, language)}</Box>;
  const status = (s: SessionResponse) => {
    if (s.isOpen) return <StatusBadge tone="success" indicator="dot" label={t('tenantAdmin.account.active')} />;
    const label = s.endReason ? t(`tenantAdmin.account.endReason_${s.endReason}`, { defaultValue: t('tenantAdmin.account.ended') }) : t('tenantAdmin.account.ended');
    return (
      <Stack spacing={0.25} sx={{ alignItems: 'flex-start' }}>
        <StatusBadge tone="neutral" indicator="square" label={label} />
        {s.signedOutAtUtc && <Typography variant="caption" dir="ltr" sx={{ ...numericSx, color: 'text.secondary', whiteSpace: 'nowrap' }}>{formatDateTime(s.signedOutAtUtc, language)}</Typography>}
      </Stack>
    );
  };
  const action = (s: SessionResponse) =>
    s.isOpen && !s.isCurrent ? (
      <Button size="small" variant="outlined" color="error" startIcon={<LogoutOutlined />} onClick={() => setEnding(s)}>{t('tenantAdmin.account.signOut')}</Button>
    ) : null;
  const where = (s: SessionResponse) => (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'center', flexWrap: 'wrap', rowGap: 0.5 }}>
      <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>{branchLabel(s)}</Typography>
      {s.isCurrent && <StatusBadge tone="info" indicator="ring" label={t('tenantAdmin.account.current')} />}
    </Stack>
  );

  const cols: Column<SessionResponse>[] = [
    { id: 'branch', header: t('tenantAdmin.common.branch'), render: where },
    { id: 'device', header: t('tenantAdmin.account.device'), render: (s) => <span dir="auto">{s.deviceName ?? '—'}</span> },
    { id: 'signedIn', header: t('tenantAdmin.account.signedIn'), nowrap: true, render: signedIn },
    { id: 'lastSeen', header: t('tenantAdmin.account.lastSeen'), nowrap: true, render: lastSeen },
    { id: 'status', header: t('tenantAdmin.common.status'), render: status },
    { id: 'act', header: '', align: 'end', render: action },
  ];

  return (
    <SurfaceSection
      title={t('tenantAdmin.account.sessions')}
      actions={(
        <FormControlLabel
          control={<Switch checked={includeEnded} onChange={(e) => { setIncludeEnded(e.target.checked); setPage(1); }} />}
          label={t('tenantAdmin.account.includeEnded')}
          sx={{ mx: 0 }}
        />
      )}
    >
      <DataTable
        columns={cols} rows={q.data?.items ?? undefined} getRowId={(s) => s.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('tenantAdmin.account.noSessions')} caption={t('tenantAdmin.account.sessions')}
        renderCard={(s) => (
          <Box>
            <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start', justifyContent: 'space-between' }}>
              {where(s)}
              {status(s)}
            </Stack>
            <Typography variant="body2" sx={{ color: 'text.secondary', mt: 0.5 }}>{t('tenantAdmin.account.device')}: <span dir="auto">{s.deviceName ?? '—'}</span></Typography>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('tenantAdmin.account.signedIn')}: {signedIn(s)}</Typography>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('tenantAdmin.account.lastSeen')}: {lastSeen(s)}</Typography>
            {s.isOpen && !s.isCurrent && <Box sx={{ mt: 1 }}>{action(s)}</Box>}
          </Box>
        )}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined}
      />
      <ConfirmDialog
        open={Boolean(ending)} title={t('tenantAdmin.account.signOut')}
        message={t('tenantAdmin.account.signOutConfirm', { branch: ending ? branchLabel(ending) : '', device: ending?.deviceName ?? '—' })}
        confirmLabel={t('tenantAdmin.account.signOut')} destructive loading={signOut.isPending}
        onConfirm={() => ending && signOut.mutate(ending.id)} onClose={() => !signOut.isPending && setEnding(null)}
      />
    </SurfaceSection>
  );
}

/* ---------------------------------------------------------- notification prefs */

const pairKey = (category: string, channel: string) => `${category}|${channel}`;

/**
 * `UpdatePreferencesRequestValidator` refuses switching Push off for every mandatory
 * category and Email off for Security/PaymentIssues; `NotificationPreferencePolicy`
 * additionally keeps Push and Email effective for every mandatory category (a stored
 * "off" has no effect), so both are shown locked on.
 */
const isLocked = (mandatory: boolean, channel: string) => mandatory && (channel === 'Push' || channel === 'Email');

/**
 * `NotificationTypeCatalog.AllowedExternalChannels`: clinical alerts go out in-app and by push only, never by
 * email, SMS or WhatsApp, so those cells are not a real choice (GET still reports Email "on" via the mandatory rule).
 */
const isUnused = (category: string, channel: string) => category === 'ClinicalAlerts' && channel !== 'Push';

function PreferencesSection() {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const q = useQuery({ queryKey: tenantAdminKeys.myPreferences, queryFn: tenantAdminApi.myPreferences });
  const [overrides, setOverrides] = useState<Record<string, boolean>>({});
  const [localeDraft, setLocaleDraft] = useState<string | null>(null);

  const data = q.data;
  const changes = useMemo<PreferenceItem[]>(() => {
    if (!data) return [];
    const out: PreferenceItem[] = [];
    for (const cat of data.categories) {
      for (const ch of cat.channels) {
        const next = overrides[pairKey(cat.category, ch.channel)];
        if (next !== undefined && next !== ch.enabled) out.push({ category: cat.category, channel: ch.channel, enabled: next });
      }
    }
    return out;
  }, [data, overrides]);
  const locale = localeDraft ?? data?.preferredLocale ?? 'ar';
  const localeChanged = Boolean(data) && localeDraft !== null && localeDraft !== data?.preferredLocale;
  const dirty = changes.length > 0 || localeChanged;

  const reset = () => { setOverrides({}); setLocaleDraft(null); };
  const save = useApiMutation<void, PreferencesResponse>({
    mutationFn: () => tenantAdminApi.updateMyPreferences({
      preferredLocale: localeChanged ? locale : null,
      preferences: changes.length > 0 ? changes : null,
    }),
    errorCodes: TENANT_ADMIN_ERRORS, success: 'tenantAdmin.account.prefsSaved',
    onSuccess: (r) => { qc.setQueryData(tenantAdminKeys.myPreferences, r); reset(); },
  });

  const channels = data?.categories[0]?.channels ?? [];

  return (
    <SurfaceSection
      title={t('tenantAdmin.account.notifications')}
      description={t('tenantAdmin.account.mandatoryHint')}
      actions={data && (
          <TextField
            select size="small" label={t('tenantAdmin.account.language')} value={locale}
            onChange={(e) => setLocaleDraft(e.target.value)} disabled={save.isPending} sx={{ minWidth: 180 }}
          >
            <MenuItem value="ar">{t('common.arabic')}</MenuItem>
            <MenuItem value="en">{t('common.english')}</MenuItem>
          </TextField>
        )}
    >
      <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
        {q.isPending ? (
          <LoadingState minHeight={200} />
        ) : q.isError || !data ? (
          <ErrorState onRetry={() => void q.refetch()} minHeight={200} />
        ) : (
          <>
            <TableContainer sx={{ overflowX: 'auto' }}>
              <Table size="small" aria-label={t('tenantAdmin.account.notifications')} sx={{ minWidth: 560 }}>
                <TableHead>
                  <TableRow>
                    <TableCell>{t('tenantAdmin.account.category')}</TableCell>
                    {channels.map((ch) => (
                      <TableCell key={ch.channel} align="center" sx={{ whiteSpace: 'nowrap' }}>
                        {t(`tenantAdmin.account.ch_${ch.channel}`, { defaultValue: ch.channel })}
                        {!ch.providerAvailable && (
                          <Typography component="div" variant="caption" sx={{ color: 'text.secondary', fontWeight: 400 }}>{t('tenantAdmin.account.unavailable')}</Typography>
                        )}
                      </TableCell>
                    ))}
                  </TableRow>
                </TableHead>
                <TableBody>
                  {data.categories.map((cat) => {
                    const catLabel = t(`tenantAdmin.account.cat_${cat.category}`, { defaultValue: cat.category });
                    return (
                      <TableRow key={cat.category} hover>
                        <TableCell>
                          <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
                            <Typography variant="body2" sx={{ fontWeight: 600 }}>{catLabel}</Typography>
                            {cat.mandatory && (
                              <Box
                                component="span"
                                sx={{
                                  display: 'inline-flex', alignItems: 'center', gap: '4px', height: 22, px: '7px', borderRadius: tokens.radiusSm,
                                  border: '1px solid', borderColor: 'divider', bgcolor: 'status.neutralTint', color: 'text.secondary',
                                  fontSize: 12, fontWeight: 600, whiteSpace: 'nowrap',
                                }}
                              >
                                <LockOutlined aria-hidden sx={{ fontSize: 13 }} />
                                {t('tenantAdmin.account.mandatory')}
                              </Box>
                            )}
                          </Stack>
                        </TableCell>
                        {cat.channels.map((ch) => {
                          const key = pairKey(cat.category, ch.channel);
                          const locked = isLocked(cat.mandatory, ch.channel);
                          const checked = overrides[key] ?? ch.enabled;
                          const disabled = !ch.providerAvailable || (locked && ch.enabled) || save.isPending;
                          const chLabel = t(`tenantAdmin.account.ch_${ch.channel}`, { defaultValue: ch.channel });
                          if (isUnused(cat.category, ch.channel)) {
                            const notUsed = t('tenantAdmin.account.notUsedForCategory');
                            return (
                              <TableCell key={ch.channel} align="center" padding="checkbox">
                                <Tooltip title={notUsed}>
                                  <Typography component="span" variant="body2" role="img" tabIndex={0} aria-label={`${catLabel} — ${chLabel}: ${notUsed}`} sx={{ color: 'text.disabled' }}>—</Typography>
                                </Tooltip>
                              </TableCell>
                            );
                          }
                          return (
                            <TableCell key={ch.channel} align="center" padding="checkbox">
                              <Switch
                                size="small" checked={checked} disabled={disabled}
                                onChange={(e) => setOverrides((o) => ({ ...o, [key]: e.target.checked }))}
                                slotProps={{ input: { 'aria-label': `${catLabel} — ${chLabel}` } }}
                              />
                            </TableCell>
                          );
                        })}
                      </TableRow>
                    );
                  })}
                </TableBody>
              </Table>
            </TableContainer>
            <Stack direction="row" spacing={1} useFlexGap sx={{ px: { xs: 0.5, sm: 1.5 }, py: 1.5, alignItems: 'center', justifyContent: 'flex-end', flexWrap: 'wrap', borderTop: '1px solid', borderColor: 'divider' }}>
              {dirty && (
                <Typography variant="body2" sx={{ color: 'text.secondary', marginInlineEnd: 'auto' }}>
                  {t('tenantAdmin.account.unsavedChanges', { count: changes.length + (localeChanged ? 1 : 0) })}
                </Typography>
              )}
              <Button variant="outlined" onClick={reset} disabled={!dirty || save.isPending}>{t('tenantAdmin.common.cancel')}</Button>
              <Button variant="contained" onClick={() => save.mutate()} disabled={!dirty || save.isPending}>{t('tenantAdmin.common.save')}</Button>
            </Stack>
          </>
        )}
      </Box>
    </SurfaceSection>
  );
}

/* ------------------------------------------------------------- legal accepted */

function AcceptancesSection() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [page, setPage] = useState(1);
  const q = useQuery({
    queryKey: tenantAdminKeys.myAcceptances(page),
    queryFn: () => tenantAdminApi.myAcceptances(page),
    placeholderData: keepPreviousData,
  });
  const docLabel = (a: LegalAcceptanceResponse) => t(`tenantAdmin.staff.doc_${a.documentType}`, { defaultValue: a.documentType.replace(/([a-z])([A-Z])/g, '$1 $2') });

  const cols: Column<LegalAcceptanceResponse>[] = [
    { id: 'doc', header: t('tenantAdmin.account.document'), render: (a) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{docLabel(a)}</Typography> },
    { id: 'version', header: t('tenantAdmin.account.version'), nowrap: true, render: (a) => <Box component="span" dir="ltr" sx={numericSx}>v{a.versionNumber}</Box> },
    { id: 'accepted', header: t('tenantAdmin.account.accepted'), nowrap: true, render: (a) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(a.acceptedAtUtc, language)}</Box> },
  ];

  return (
    <SurfaceSection title={t('tenantAdmin.account.legal')}>
      <DataTable
        columns={cols} rows={q.data?.items ?? undefined} getRowId={(a) => a.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} emptyTitle={t('tenantAdmin.account.noAcceptances')} caption={t('tenantAdmin.account.legal')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined}
      />
    </SurfaceSection>
  );
}
