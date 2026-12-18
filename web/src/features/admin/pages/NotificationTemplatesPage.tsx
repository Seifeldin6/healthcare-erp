import { useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, MenuItem, Stack, Switch,
  TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { keepPreviousData, useQuery, type UseQueryResult } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import {
  DEFAULT_TEMPLATE_TYPE, TEMPLATE_BODY_MAX_LENGTH, TEMPLATE_CHANNELS, TEMPLATE_ERRORS, TEMPLATE_LOCALES, TEMPLATE_PLACEHOLDERS,
  TEMPLATE_SUBJECT_MAX_LENGTH, TEMPLATE_TYPES, adminOpsApi, adminOpsKeys, templateChannelRestriction, unknownTemplatePlaceholders,
  type DeliveryStatus, type DeliverySummaryQuery, type DeliverySummaryResponse, type NotificationTemplateResponse, type TemplateChannel,
  type TemplateListQuery, type TemplateLocale,
} from '../api/adminOpsApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';

const PAGE_SIZE = 20;
const DELIVERY_STATUSES: readonly DeliveryStatus[] = ['Queued', 'Sending', 'Sent', 'Failed', 'Skipped'];
const DAY_MS = 86_400_000;
/** `GetDeliverySummary`: to must be after from, at most 366 days apart. */
const MAX_RANGE_DAYS = 366;

/**
 * Notification templates (SuperAdmin): the out-of-band texts (email, SMS, WhatsApp; Arabic and English) and the
 * delivery health per channel. A template is created once per type + channel + language; editing publishes a new
 * version and deactivates the previous one. Templates may use only the placeholders the backend allows — never
 * clinical data.
 *
 * The faceplate shows the delivery totals for the chosen period (failed is the only alarm). Both the period and the
 * template filters live in the URL.
 */
export function NotificationTemplatesPage() {
  const { t } = useTranslation();
  const range = useUrlFilters({ from: '', to: '' });
  const { from, to } = range.filters;
  const fromIso = dayToIso(from);
  const toIso = dayToIso(to, true);
  const startMs = fromIso ? new Date(fromIso).getTime() : null;
  const endMs = toIso ? new Date(toIso).getTime() : null;
  const effectiveEnd = endMs ?? Date.now();
  const effectiveStart = startMs ?? effectiveEnd - 7 * DAY_MS;
  const rangeInvalid = effectiveEnd <= effectiveStart || effectiveEnd - effectiveStart > MAX_RANGE_DAYS * DAY_MS;
  const query: DeliverySummaryQuery = { from: fromIso, to: toIso };
  const q = useQuery({
    queryKey: adminOpsKeys.deliverySummary(query),
    queryFn: () => adminOpsApi.deliverySummary(query),
    enabled: !rangeInvalid,
    placeholderData: keepPreviousData,
  });
  const totalOf = (s: DeliveryStatus) =>
    (q.data?.channels ?? []).reduce((a, c) => a + (c.statuses.find((x) => x.status === s)?.count ?? 0), 0);
  const failed = totalOf('Failed');

  return (
    <Box>
      <PageHeader
        title={t('platformOps.notifications.title')}
        subtitle={t('platformOps.notifications.subtitle')}
        instrument={q.data && !rangeInvalid && (
          <ReadoutStrip variant="inline" aria-label={t('platformOps.notifications.health.title')}>
            <Readout label={t('platformOps.notifications.deliveryStatus.Sent')} value={totalOf('Sent')} size="md" />
            <Readout label={t('platformOps.notifications.deliveryStatus.Queued')} value={totalOf('Queued') + totalOf('Sending')} size="md" />
            <Readout label={t('platformOps.notifications.deliveryStatus.Failed')} value={failed} size="md" alarm={failed > 0} />
            <Readout label={t('platformOps.notifications.deliveryStatus.Skipped')} value={totalOf('Skipped')} size="md" />
          </ReadoutStrip>
        )}
      />
      <ConsoleSurface>
        <DeliveryHealth
          from={from}
          to={to}
          onChange={(patch) => range.setFilters(patch)}
          onClear={range.clear}
          canClear={range.activeCount > 0}
          rangeInvalid={rangeInvalid}
          q={q}
        />
        <Templates />
      </ConsoleSurface>
    </Box>
  );
}

/** yyyy-mm-dd (local) → ISO instant at local midnight; `endOfDay` gives the next midnight (exclusive end). */
function dayToIso(value: string, endOfDay = false): string | undefined {
  if (!value) return undefined;
  const d = new Date(`${value}T00:00`);
  if (Number.isNaN(d.getTime())) return undefined;
  return new Date(d.getTime() + (endOfDay ? DAY_MS : 0)).toISOString();
}

interface DeliveryHealthProps {
  from: string;
  to: string;
  onChange: (patch: { from?: string; to?: string }) => void;
  onClear: () => void;
  canClear: boolean;
  rangeInvalid: boolean;
  q: UseQueryResult<DeliverySummaryResponse>;
}

function DeliveryHealth({ from, to, onChange, onClear, canClear, rangeInvalid, q }: DeliveryHealthProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);

  type Row = DeliverySummaryResponse['channels'][number];
  const countOf = (r: Row, s: DeliveryStatus) => r.statuses.find((x) => x.status === s)?.count ?? 0;
  const num = (n: number, alarm?: boolean) => (
    <Box component="span" dir="ltr" sx={{ ...numericSx, ...(alarm && { color: 'status.alarm', fontWeight: 600 }) }}>{n}</Box>
  );
  const cols: Column<Row>[] = [
    { id: 'channel', header: t('platformOps.notifications.health.channel'), render: (r) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{t(`platformOps.notifications.channel.${r.channel}`)}</Typography> },
    { id: 'provider', header: t('platformOps.notifications.health.provider'), render: (r) => <Box component="span" dir="ltr">{r.provider}</Box> },
    ...DELIVERY_STATUSES.map((s): Column<Row> => ({
      id: s, header: t(`platformOps.notifications.deliveryStatus.${s}`), numeric: true,
      render: (r) => num(countOf(r, s), s === 'Failed' && countOf(r, s) > 0),
    })),
    { id: 'total', header: t('platformOps.notifications.health.total'), numeric: true, render: (r) => num(r.statuses.reduce((a, x) => a + x.count, 0)) },
  ];

  return (
    <ConsoleSection title={t('platformOps.notifications.health.title')} hint={t('platformOps.notifications.health.subtitle')} ruled={false}>
      <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }} onClear={onClear} canClear={canClear}>
        <TextField type="date" size="small" label={t('platformOps.notifications.health.from')} value={from} onChange={(e) => onChange({ from: e.target.value })}
          error={rangeInvalid} slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} />
        <TextField type="date" size="small" label={t('platformOps.notifications.health.to')} value={to} onChange={(e) => onChange({ to: e.target.value })}
          error={rangeInvalid} slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} />
      </FilterBar>
      <Typography variant="body2" role={rangeInvalid ? 'alert' : undefined} sx={{ mb: 1.5, color: rangeInvalid ? 'error.main' : 'text.secondary' }}>
        {rangeInvalid
          ? t('uiPlatform.notifications.rangeInvalid')
          : q.data
            ? t('platformOps.notifications.health.period', { from: formatDateTime(q.data.fromUtc, language), to: formatDateTime(q.data.toUtc, language) })
            : t('platformOps.notifications.health.defaultRange')}
      </Typography>
      <DataTable columns={cols} rows={rangeInvalid ? [] : q.data?.channels ?? undefined} getRowId={(r) => r.channel}
        loading={!rangeInvalid && q.isPending} fetching={q.isFetching} error={q.isError} onRetry={() => void q.refetch()}
        emptyTitle={t(rangeInvalid ? 'uiPlatform.notifications.rangeInvalidTitle' : 'uiPlatform.notifications.healthEmpty')}
        caption={t('platformOps.notifications.health.title')} />
    </ConsoleSection>
  );
}

const TEMPLATE_FILTERS = { type: '', channel: '', locale: '', history: false };

function Templates() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const canWrite = role === 'SuperAdmin';
  const urlFilters = useUrlFilters(TEMPLATE_FILTERS);
  const notificationType = urlFilters.filters.type;
  const channel = (TEMPLATE_CHANNELS as readonly string[]).includes(urlFilters.filters.channel) ? (urlFilters.filters.channel as TemplateChannel) : '';
  const locale = (TEMPLATE_LOCALES as readonly string[]).includes(urlFilters.filters.locale) ? (urlFilters.filters.locale as TemplateLocale) : '';
  const includeHistory = urlFilters.filters.history;
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<NotificationTemplateResponse | null>(null);
  const query: TemplateListQuery = {
    pageNumber: page, pageSize: PAGE_SIZE, notificationType: notificationType || undefined,
    channel: channel || undefined, locale: locale || undefined, includeHistory,
  };
  const q = useQuery({ queryKey: adminOpsKeys.templateList(query), queryFn: () => adminOpsApi.listTemplates(query), placeholderData: keepPreviousData });
  const setFilter = (patch: Partial<typeof TEMPLATE_FILTERS>) => { urlFilters.setFilters(patch); setPage(1); };

  const cols: Column<NotificationTemplateResponse>[] = [
    { id: 'type', header: t('platformOps.notifications.templates.columns.type'), render: (r) => <Box component="span" dir="ltr" sx={{ ...numericSx, fontSize: 12.5 }}>{r.notificationType}</Box> },
    { id: 'channel', header: t('platformOps.notifications.templates.columns.channel'), nowrap: true, render: (r) => t(`platformOps.notifications.channel.${r.channel}`) },
    { id: 'locale', header: t('platformOps.notifications.templates.columns.locale'), nowrap: true, render: (r) => t(`platformOps.notifications.locale.${r.locale}`) },
    { id: 'version', header: t('platformOps.notifications.templates.columns.version'), numeric: true, render: (r) => <Box component="span" dir="ltr" sx={numericSx}>{r.version}</Box> },
    {
      id: 'text', header: t('platformOps.notifications.templates.columns.text'),
      render: (r) => (
        <Stack spacing={0.25} sx={{ maxWidth: 420 }}>
          {r.subject && <Typography variant="body2" dir={r.locale === 'ar' ? 'rtl' : 'ltr'} sx={{ fontWeight: 600 }}>{r.subject}</Typography>}
          <Typography variant="body2" dir={r.locale === 'ar' ? 'rtl' : 'ltr'}
            sx={{ color: 'text.secondary', whiteSpace: 'pre-line', display: '-webkit-box', WebkitLineClamp: 3, WebkitBoxOrient: 'vertical', overflow: 'hidden' }}>
            {r.body}
          </Typography>
        </Stack>
      ),
    },
    {
      id: 'state', header: t('platformOps.notifications.templates.columns.state'),
      render: (r) => (
        <StatusBadge tone={r.isActive ? 'success' : 'neutral'} indicator={r.isActive ? 'dot' : 'ring'}
          label={t(r.isActive ? 'platformOps.notifications.templates.active' : 'platformOps.notifications.templates.inactive')} />
      ),
    },
    { id: 'created', header: t('platformOps.notifications.templates.columns.created'), nowrap: true, render: (r) => <span dir="ltr">{formatDateTime(r.createdAtUtc, language)}</span> },
    {
      id: 'act', header: '', align: 'end',
      render: (r) => (canWrite && r.isActive ? <Button size="small" variant="outlined" onClick={() => setEditing(r)}>{t('platformOps.notifications.templates.newVersion')}</Button> : null),
    },
  ];

  const filtered = urlFilters.activeCount > 0;

  return (
    <ConsoleSection
      title={t('platformOps.notifications.templates.title')}
      hint={t('uiPlatform.notifications.templatesHint')}
      actions={canWrite && (
        <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setCreating(true)}>{t('platformOps.notifications.templates.new')}</Button>
      )}
    >
      <FilterBar direction={{ xs: 'column', md: 'row' }} sx={{ gap: 1.5, alignItems: { md: 'center' } }}
        onClear={() => { urlFilters.clear(); setPage(1); }} canClear={filtered}>
        <TextField select size="small" label={t('platformOps.notifications.templates.type')} value={notificationType}
          onChange={(e) => setFilter({ type: e.target.value })} sx={{ minWidth: 260 }}>
          <MenuItem value="">{t('platformOps.common.all')}</MenuItem>
          {TEMPLATE_TYPES.map((ty) => (
            <MenuItem key={ty} value={ty}><Box component="span" dir="ltr">{ty === DEFAULT_TEMPLATE_TYPE ? t('platformOps.notifications.templates.defaultType') : ty}</Box></MenuItem>
          ))}
        </TextField>
        <TextField select size="small" label={t('platformOps.notifications.templates.channel')} value={channel}
          onChange={(e) => setFilter({ channel: e.target.value })} sx={{ minWidth: 160 }}>
          <MenuItem value="">{t('platformOps.common.all')}</MenuItem>
          {TEMPLATE_CHANNELS.map((c) => <MenuItem key={c} value={c}>{t(`platformOps.notifications.channel.${c}`)}</MenuItem>)}
        </TextField>
        <TextField select size="small" label={t('platformOps.notifications.templates.locale')} value={locale}
          onChange={(e) => setFilter({ locale: e.target.value })} sx={{ minWidth: 140 }}>
          <MenuItem value="">{t('platformOps.common.all')}</MenuItem>
          {TEMPLATE_LOCALES.map((l) => <MenuItem key={l} value={l}>{t(`platformOps.notifications.locale.${l}`)}</MenuItem>)}
        </TextField>
        <FormControlLabel control={<Switch checked={includeHistory} onChange={(e) => setFilter({ history: e.target.checked })} />}
          label={t('platformOps.notifications.templates.includeHistory')} />
      </FilterBar>
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(r) => r.id} loading={q.isPending} fetching={q.isFetching}
        error={q.isError} onRetry={() => void q.refetch()} emptyTitle={t('platformOps.notifications.templates.empty')}
        emptyDescription={t(filtered ? 'uiCommon.emptyFiltered' : canWrite ? 'uiPlatform.notifications.templatesEmptyBody' : 'uiPlatform.notifications.templatesEmptyRead')}
        emptyAction={!filtered && canWrite
          ? <Button variant="outlined" startIcon={<AddOutlined />} onClick={() => setCreating(true)}>{t('platformOps.notifications.templates.new')}</Button>
          : undefined}
        caption={t('platformOps.notifications.templates.title')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} disabled={q.isFetching} onChange={setPage} /> : undefined} />
      {creating && <TemplateDialog template={null} onClose={() => setCreating(false)} />}
      {editing && <TemplateDialog template={editing} onClose={() => setEditing(null)} />}
    </ConsoleSection>
  );
}

function TemplateDialog({ template, onClose }: { template: NotificationTemplateResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [type, setType] = useState(template?.notificationType ?? DEFAULT_TEMPLATE_TYPE);
  const [channel, setChannel] = useState<TemplateChannel>(template?.channel ?? 'Email');
  const [locale, setLocale] = useState<TemplateLocale>(template?.locale ?? 'ar');
  const [subject, setSubject] = useState(template?.subject ?? '');
  const [body, setBody] = useState(template?.body ?? '');
  const isEmail = channel === 'Email';
  const save = useApiMutation({
    mutationFn: () =>
      template
        ? adminOpsApi.updateTemplate(template.id, template.channel, { subject, body })
        : adminOpsApi.createTemplate({ notificationType: type, channel, locale, subject, body }),
    invalidate: [adminOpsKeys.templates],
    errorCodes: TEMPLATE_ERRORS,
    success: template ? 'platformOps.notifications.dialog.saved' : 'platformOps.notifications.dialog.created',
    onSuccess: onClose,
  });
  const close = () => { if (!save.isPending) onClose(); };
  const restriction = templateChannelRestriction(type, channel);
  // Unknown {{placeholders}} are refused by the validator (subject checked only where it is sent: Email).
  const badSubject = isEmail ? unknownTemplatePlaceholders(subject) : [];
  const badBody = unknownTemplatePlaceholders(body);
  const placeholderError = (bad: string[]) =>
    t('platformOps.notifications.dialog.unknownPlaceholders', { list: bad.map((p) => `{{${p}}}`).join(', '), interpolation: { escapeValue: false } });
  // Create: an email template needs a subject. Update: a blank subject keeps the current one.
  const valid = body.trim().length > 0 && (!isEmail || template !== null || subject.trim().length > 0)
    && badSubject.length === 0 && badBody.length === 0;
  const textDir = locale === 'ar' ? 'rtl' : 'ltr';

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <DialogTitle>
        {template ? t('platformOps.notifications.dialog.editTitle', { type: template.notificationType }) : t('platformOps.notifications.dialog.createTitle')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {template && <Alert severity="info">{t('platformOps.notifications.dialog.editHint')}</Alert>}
          <TextField select required label={t('platformOps.notifications.templates.type')} value={type} disabled={template !== null}
            onChange={(e) => setType(e.target.value)} helperText={t('platformOps.notifications.dialog.typeHint')}>
            {TEMPLATE_TYPES.map((ty) => (
              <MenuItem key={ty} value={ty}><Box component="span" dir="ltr">{ty === DEFAULT_TEMPLATE_TYPE ? t('platformOps.notifications.templates.defaultType') : ty}</Box></MenuItem>
            ))}
          </TextField>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField select required fullWidth label={t('platformOps.notifications.templates.channel')} value={channel} disabled={template !== null}
              onChange={(e) => setChannel(e.target.value as TemplateChannel)}>
              {TEMPLATE_CHANNELS.map((c) => <MenuItem key={c} value={c}>{t(`platformOps.notifications.channel.${c}`)}</MenuItem>)}
            </TextField>
            <TextField select required fullWidth label={t('platformOps.notifications.templates.locale')} value={locale} disabled={template !== null}
              onChange={(e) => setLocale(e.target.value as TemplateLocale)}>
              {TEMPLATE_LOCALES.map((l) => <MenuItem key={l} value={l}>{t(`platformOps.notifications.locale.${l}`)}</MenuItem>)}
            </TextField>
          </Stack>
          {restriction && (
            <Alert severity="warning">
              {t(restriction === 'clinical' ? 'platformOps.notifications.dialog.clinicalWarning' : 'platformOps.notifications.dialog.sensitiveWarning')}
            </Alert>
          )}
          {isEmail && (
            <TextField required={template === null} label={t('platformOps.notifications.dialog.subject')} value={subject}
              onChange={(e) => setSubject(e.target.value.slice(0, TEMPLATE_SUBJECT_MAX_LENGTH))}
              error={badSubject.length > 0}
              helperText={badSubject.length > 0 ? placeholderError(badSubject) : t('platformOps.notifications.dialog.subjectHint')}
              slotProps={{ htmlInput: { dir: textDir, maxLength: TEMPLATE_SUBJECT_MAX_LENGTH } }} />
          )}
          <TextField required multiline minRows={5} maxRows={16} label={t('platformOps.notifications.dialog.body')} value={body}
            onChange={(e) => setBody(e.target.value.slice(0, TEMPLATE_BODY_MAX_LENGTH))}
            error={badBody.length > 0}
            helperText={badBody.length > 0 ? placeholderError(badBody) : t('platformOps.common.charCount', { count: body.length, max: TEMPLATE_BODY_MAX_LENGTH })}
            slotProps={{ htmlInput: { dir: textDir, maxLength: TEMPLATE_BODY_MAX_LENGTH } }} />
          <Box>
            <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('platformOps.notifications.dialog.placeholders')}</Typography>
            <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', mt: 0.5 }}>
              {TEMPLATE_PLACEHOLDERS.map((p) => (
                <Box key={p} component="code" dir="ltr" sx={{ px: 0.75, py: 0.25, borderRadius: tokens.radiusSm, bgcolor: 'surface.sunk', border: '1px solid', borderColor: 'divider', ...numericSx, fontSize: 12.5 }}>
                  {`{{${p}}}`}
                </Box>
              ))}
            </Stack>
            <Typography variant="caption" sx={{ display: 'block', mt: 0.5, color: 'text.secondary' }}>{t('platformOps.notifications.dialog.linksHint')}</Typography>
          </Box>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button color="inherit" onClick={close} disabled={save.isPending}>{t('platformOps.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>
          {save.isPending ? t('common.loading') : t('platformOps.common.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
