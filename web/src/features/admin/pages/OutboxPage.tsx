import { useState } from 'react';
import { Box, Button, MenuItem, TextField, Typography } from '@mui/material';
import RefreshOutlined from '@mui/icons-material/RefreshOutlined';
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import {
  ADMIN_REASON_MAX_LENGTH, OUTBOX_ERRORS, OUTBOX_STATUSES, OUTBOX_TAKE_OPTIONS, adminOpsApi, adminOpsKeys, outboxStatusTone,
  type OutboxMessageStatus, type OutboxMessageSummary, type OutboxModuleCounts,
} from '../api/adminOpsApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';

const DEFAULT_STATUS: OutboxMessageStatus = 'DeadLettered';
const DEFAULT_TAKE = 50;

/**
 * Message outbox (SuperAdmin): integration events waiting, in flight or dead-lettered in each module's outbox, read
 * through each module's own store. Payloads are never returned (they can contain patient identifiers). A
 * dead-lettered message can be requeued with an audited reason; the backend resets its attempts and dispatches at once.
 *
 * The faceplate carries the platform-wide totals (dead-lettered is the only alarm); the status and size filters live
 * in the URL.
 */
export function OutboxPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const canWrite = role === 'SuperAdmin';
  const qc = useQueryClient();
  const urlFilters = useUrlFilters({ status: DEFAULT_STATUS as string, take: DEFAULT_TAKE });
  const status = (OUTBOX_STATUSES as readonly string[]).includes(urlFilters.filters.status)
    ? (urlFilters.filters.status as OutboxMessageStatus)
    : DEFAULT_STATUS;
  const take = (OUTBOX_TAKE_OPTIONS as readonly number[]).includes(urlFilters.filters.take) ? urlFilters.filters.take : DEFAULT_TAKE;
  const [requeueing, setRequeueing] = useState<OutboxMessageSummary | null>(null);
  const query = { status, take };
  const q = useQuery({
    queryKey: adminOpsKeys.outboxOverview(query),
    queryFn: () => adminOpsApi.getOutbox(query),
    placeholderData: keepPreviousData,
    refetchInterval: 30_000,
  });
  const requeue = useApiMutation({
    mutationFn: (v: { module: string; id: string; reason: string }) => adminOpsApi.requeueOutboxMessage(v.module, v.id, v.reason),
    invalidate: [adminOpsKeys.outbox],
    errorCodes: OUTBOX_ERRORS,
    success: 'platformOps.outbox.requeued',
    onSuccess: () => setRequeueing(null),
  });
  const moduleLabel = (m: string) => t(`platformOps.module.${m}`, { defaultValue: m });
  const num = (n: number, alarm?: boolean) => (
    <Box component="span" dir="ltr" sx={{ ...numericSx, ...(alarm && { color: 'status.alarm', fontWeight: 600 }) }}>{n}</Box>
  );

  const modules = q.data?.modules;
  const totals = (modules ?? []).reduce(
    (acc, m) => ({ pending: acc.pending + m.pending, processing: acc.processing + m.processing, dead: acc.dead + m.deadLettered }),
    { pending: 0, processing: 0, dead: 0 },
  );

  const moduleCols: Column<OutboxModuleCounts>[] = [
    { id: 'module', header: t('platformOps.outbox.modules.module'), render: (m) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{moduleLabel(m.module)}</Typography> },
    { id: 'pending', header: t('platformOps.outbox.modules.pending'), numeric: true, render: (m) => num(m.pending) },
    { id: 'processing', header: t('platformOps.outbox.modules.processing'), numeric: true, render: (m) => num(m.processing) },
    { id: 'dead', header: t('platformOps.outbox.modules.deadLettered'), numeric: true, render: (m) => num(m.deadLettered, m.deadLettered > 0) },
  ];

  const cols: Column<OutboxMessageSummary>[] = [
    { id: 'module', header: t('platformOps.outbox.columns.module'), nowrap: true, render: (m) => moduleLabel(m.module) },
    { id: 'event', header: t('platformOps.outbox.columns.eventType'), render: (m) => <Box component="span" dir="ltr" sx={{ ...numericSx, fontSize: 12.5, wordBreak: 'break-all' }}>{m.eventType}</Box> },
    {
      id: 'status', header: t('platformOps.outbox.columns.status'),
      render: (m) => <StatusBadge tone={outboxStatusTone[m.status]} indicator={toneIndicator[outboxStatusTone[m.status]]} label={t(`platformOps.outbox.status.${m.status}`)} />,
    },
    { id: 'attempts', header: t('platformOps.outbox.columns.attempts'), numeric: true, render: (m) => num(m.attempts) },
    { id: 'occurred', header: t('platformOps.outbox.columns.occurred'), nowrap: true, render: (m) => <span dir="ltr">{formatDateTime(m.occurredAtUtc, language)}</span> },
    {
      id: 'next', header: t('platformOps.outbox.columns.nextAttempt'), nowrap: true,
      render: (m) => (m.status === 'Pending' || m.status === 'Processing' ? <span dir="ltr">{formatDateTime(m.nextAttemptAtUtc, language)}</span> : t('platformOps.common.none')),
    },
    { id: 'finished', header: t('platformOps.outbox.columns.finished'), nowrap: true, render: (m) => <span dir="ltr">{formatDateTime(m.processedAtUtc ?? m.deadLetteredAtUtc, language)}</span> },
    {
      id: 'error', header: t('platformOps.outbox.columns.lastError'),
      render: (m) => (m.lastError ? (
        <Typography variant="body2" dir="ltr" title={m.lastError}
          sx={{ color: 'text.secondary', ...numericSx, fontSize: 12, maxWidth: 360, display: '-webkit-box', WebkitLineClamp: 3, WebkitBoxOrient: 'vertical', overflow: 'hidden', wordBreak: 'break-word' }}>
          {m.lastError}
        </Typography>
      ) : t('platformOps.common.none')),
    },
    {
      id: 'act', header: '', align: 'end',
      render: (m) => (canWrite && m.status === 'DeadLettered'
        ? <Button size="small" variant="outlined" onClick={() => setRequeueing(m)}>{t('platformOps.outbox.requeue')}</Button>
        : null),
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('platformOps.outbox.title')}
        subtitle={t('platformOps.outbox.subtitle')}
        actions={
          <Button variant="outlined" startIcon={<RefreshOutlined />} disabled={q.isFetching} onClick={() => void q.refetch()}>
            {t('platformOps.common.refresh')}
          </Button>
        }
        instrument={modules && (
          <ReadoutStrip variant="inline" aria-label={t('uiPlatform.outbox.totals')}>
            <Readout label={t('platformOps.outbox.modules.pending')} value={totals.pending} size="md" />
            <Readout label={t('platformOps.outbox.modules.processing')} value={totals.processing} size="md" />
            <Readout label={t('platformOps.outbox.modules.deadLettered')} value={totals.dead} size="md" alarm={totals.dead > 0} />
          </ReadoutStrip>
        )}
      />
      <ConsoleSurface>
        <ConsoleSection title={t('platformOps.outbox.modules.title')} hint={t('uiPlatform.outbox.modulesHint')} ruled={false}>
          <DataTable columns={moduleCols} rows={modules ?? undefined} getRowId={(m) => m.module} loading={q.isPending}
            error={q.isError} onRetry={() => void q.refetch()} caption={t('platformOps.outbox.modules.title')} />
        </ConsoleSection>
        <ConsoleSection title={t('uiPlatform.outbox.messagesTitle')} hint={t('uiPlatform.outbox.messagesHint')}>
          <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }} onClear={urlFilters.clear} canClear={urlFilters.activeCount > 0}>
            <TextField select size="small" label={t('platformOps.outbox.filters.status')} value={status}
              onChange={(e) => urlFilters.setFilter('status', e.target.value)} sx={{ minWidth: 200 }}>
              {OUTBOX_STATUSES.map((s) => <MenuItem key={s} value={s}>{t(`platformOps.outbox.status.${s}`)}</MenuItem>)}
            </TextField>
            <TextField select size="small" label={t('platformOps.outbox.filters.take')} value={take}
              onChange={(e) => urlFilters.setFilter('take', Number(e.target.value))} sx={{ minWidth: 140 }}>
              {OUTBOX_TAKE_OPTIONS.map((n) => <MenuItem key={n} value={n}>{t('platformOps.outbox.latest', { count: n })}</MenuItem>)}
            </TextField>
          </FilterBar>
          <DataTable columns={cols} rows={q.data?.messages ?? undefined} getRowId={(m) => `${m.module}:${m.id}`} loading={q.isPending}
            fetching={q.isFetching} error={q.isError} onRetry={() => void q.refetch()}
            emptyTitle={t('platformOps.outbox.empty')}
            emptyDescription={t(status === 'DeadLettered' ? 'uiPlatform.outbox.emptyDead' : 'uiPlatform.outbox.emptyOther')}
            caption={t('platformOps.outbox.title')} />
        </ConsoleSection>
      </ConsoleSurface>
      <ReasonDialog open={Boolean(requeueing)} title={t('platformOps.outbox.requeueTitle', { event: requeueing?.eventType ?? '' })}
        hint={`${t('platformOps.outbox.requeueHint')} ${t('platformOps.common.reasonHint')}`} confirmLabel={t('platformOps.outbox.requeue')}
        loading={requeue.isPending} maxLength={ADMIN_REASON_MAX_LENGTH} onClose={() => setRequeueing(null)}
        onConfirm={(reason) => requeueing && requeue.mutate(
          { module: requeueing.module, id: requeueing.id, reason },
          {
            onError: (e) => {
              // Not dead-lettered any more (requeued elsewhere or already processed): refresh the stale list.
              if (e instanceof ApiError && e.status === 404) {
                setRequeueing(null);
                void qc.invalidateQueries({ queryKey: adminOpsKeys.outbox });
              }
            },
          },
        )} />
    </Box>
  );
}
