import { useMemo, useState } from 'react';
import {
  Box,
  Button,
  Card,
  CardContent,
  Grid,
  IconButton,
  List,
  ListItemButton,
  ListItemText,
  TextField,
  Typography,
} from '@mui/material';
import ArrowBack from '@mui/icons-material/ArrowBack';
import Search from '@mui/icons-material/Search';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { useQueries } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { consultationKeys } from '../api/pharmacistApi';
import { chatApi, type ChatMessageResponse } from '../api/chatApi';
import { consultationApi, hasNextPage, hasPreviousPage } from '../api/consultationApi';
import { useConsultationDetail, useConsultationList, useClinicalSummary } from '../hooks/useConsultations';
import { ConsultationStatusChip } from '../components/ConsultationStatusChip';
import { ChatPanel } from '../components/ChatPanel';
import { VideoCallPanel } from '../components/VideoCallPanel';

const PAGE_SIZE = 50;

interface Preview {
  last: ChatMessageResponse | null;
  hasUnread: boolean;
}

/**
 * Messages — the old project's inbox layout (conversation list on the
 * side + chat panel) on the REAL consultations list API.
 *
 * Last-message preview + time per row are fetched from each
 * consultation's messages endpoint (latest page, last item) — that is an
 * N+1 cost today; the list DTO has no `latestMessage` (BACKEND_FIXES.md,
 * "Design reference (old project)"). A consultation with no messages
 * yet shows its complaint as the preview, and "لا توجد رسائل بعد" where
 * appropriate. No preview is ever fabricated.
 *
 * The unread dot appears ONLY when the fetched messages prove an unread
 * message exists (a message not sent by me, `isRead === false`, in the
 * fetched latest page). Selecting a row loads that consultation's chat
 * (the same `useChat`/`ChatPanel` as the detail page — no duplicated
 * chat logic). `?caseId=<id>` deep-links to a conversation.
 */
export function MessagesPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role, can } = useAccess();
  const myUserId = useAuthStore((s) => s.user?.id);
  const [searchParams, setSearchParams] = useSearchParams();
  const [pageNumber, setPageNumber] = useState(1);
  const [query, setQuery] = useState('');

  const list = useConsultationList({ pageNumber, pageSize: PAGE_SIZE });
  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  const displayPage = list.data?.pageNumber ?? pageNumber;
  const hasNext = list.data ? hasNextPage(list.data) : false;
  const hasPrev = list.data ? hasPreviousPage(list.data) : false;

  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && role === 'Pharmacist';

  // Last-message preview per loaded consultation. A 404 means the room
  // does not exist yet — that is a normal "no messages yet", not an error.
  const previews = useQueries({
    queries: items.map((c) => ({
      queryKey: [...consultationKeys.messages(c.id), 'preview'],
      queryFn: async (): Promise<Preview> => {
        try {
          const first = await chatApi.listMessages(c.id, { pageNumber: 1, pageSize: 50 });
          let page = first;
          if ((first.totalPages ?? 1) > 1) {
            page = await chatApi.listMessages(c.id, { pageNumber: first.totalPages, pageSize: 50 });
          }
          const messages = page.items ?? [];
          return {
            last: messages.length > 0 ? (messages.at(-1) ?? null) : null,
            hasUnread: messages.some((m) => !m.isRead && m.senderUserId !== myUserId),
          };
        } catch (e) {
          if (e instanceof ApiError && e.status === 404) return { last: null, hasUnread: false };
          throw e;
        }
      },
    })),
  });
  const previewById = useMemo(() => {
    const map = new Map<string, Preview>();
    items.forEach((c, i) => {
      const data = previews[i]?.data;
      if (data) map.set(c.id, data);
    });
    return map;
  }, [items, previews]);

  // Patient names for the list rows — the same clinical-summary query
  // (and the same gating) as the open-chat header: consent granted AND
  // Pharmacist/Doctor, per consultation. React Query caches by patient
  // id, so rows sharing a patient share one request — no dedupe layer.
  // A row falls back to the case short id while loading / on error /
  // with no name — never a fabricated name.
  const rowNames = useQueries({
    queries: items.map((c) => ({
      queryKey: consultationKeys.clinicalSummary(c.patientId),
      queryFn: () => consultationApi.getClinicalSummary(c.patientId),
      enabled:
        Boolean(c.clinicalSummaryConsentGranted) &&
        (role === 'Pharmacist' || role === 'Doctor'),
    })),
  });
  const nameByPatientId = useMemo(() => {
    const map = new Map<string, string>();
    items.forEach((c, i) => {
      const name = rowNames[i]?.data?.patient?.fullName;
      if (name) map.set(c.patientId, name);
    });
    return map;
  }, [items, rowNames]);

  // Client-side search over the loaded page only (id, patient id,
  // complaint, or preview text).
  const needle = query.trim().toLowerCase();
  const filtered = useMemo(
    () =>
      needle
        ? items.filter((c) => {
            const preview = previewById.get(c.id)?.last?.messageContent ?? '';
            return (
              shortId(c.id).toLowerCase().includes(needle) ||
              c.id.toLowerCase().includes(needle) ||
              shortId(c.patientId).toLowerCase().includes(needle) ||
              c.patientId.toLowerCase().includes(needle) ||
              (c.chiefComplaintAndSymptoms ?? '').toLowerCase().includes(needle) ||
              preview.toLowerCase().includes(needle)
            );
          })
        : items,
    [items, needle, previewById],
  );

  const selectedId = searchParams.get('caseId');
  const select = (id: string | null) => {
    setSearchParams(id ? { caseId: id } : {}, { replace: true });
  };
  const detail = useConsultationDetail(selectedId ?? '');
  const canManage = role === 'Pharmacist' && can(P.consultationCaseManage);
  const dc = detail.data?.consultation;
  const isFree = dc?.agreedFeeAmount === 0;

  // Patient name for the open-chat header — the same clinical-summary
  // query (and the same gating) as the detail page: consent granted
  // AND Pharmacist/Doctor. The name is the real one from the backend
  // (`patient.fullName`); on loading / error / no name / no consent the
  // header falls back to the case short id — never a fabricated name.
  // The list rows use the same query per row (see `rowNames` above), so
  // a row shows the name too when its consultation consented.
  const showSummary =
    Boolean(dc?.clinicalSummaryConsentGranted) && (role === 'Pharmacist' || role === 'Doctor');
  const summary = useClinicalSummary(dc?.patientId ?? '', showSummary);
  const patientName = summary.data?.patient?.fullName || null;

  // Video start — the REAL inline VideoCallPanel (start on ActiveChat,
  // rejoin on InVideoCall), mounted in the chat header below. It used
  // to live on the detail page's conversation tab; that tab is gone
  // (chat-messages-only patch), so this header is now the only place a
  // call can start. The panel renders nothing when there is nothing to
  // start or join — `videoEnabled` still drives the reason caption, so
  // the video action is never mysteriously missing.
  const videoEnabled =
    Boolean(dc) &&
    role === 'Pharmacist' &&
    canManage &&
    (dc?.status === 'ActiveChat' || dc?.status === 'InVideoCall');
  const videoDisabledReason =
    dc?.status === 'Completed' || dc?.status === 'Rejected' || dc?.status === 'Expired'
      ? t('consultation.inbox.videoClosed')
      : dc?.status === 'ActiveChat' || dc?.status === 'InVideoCall'
        ? t('consultation.inbox.videoPharmacistOnly')
        : t('consultation.inbox.videoNotYet');
  // Same honest-note rule as the detail page (see there): a free
  // consultation stuck in AcceptedAwaitingPayment (BACKEND_FIXES.md #21)
  // shows the "still closed" note, never the "opens without payment"
  // one; the free note stays only for Pending.
  const chatNoteKey = !dc
    ? 'consultation.detail.chatNoRoom'
    : dc.status === 'AcceptedAwaitingPayment' && isFree
      ? 'consultation.detail.freeChatWaiting'
      : dc.status === 'Pending' || dc.status === 'AcceptedAwaitingPayment'
        ? isFree
          ? 'consultation.detail.freeNote'
          : 'consultation.detail.chatOpensAfterPayment'
        : 'consultation.detail.chatNoRoom';

  return (
    <>
      <PageHeader
        title={t('consultation.inbox.title')}
        subtitle={t('consultation.inbox.subtitle')}
      />

      {list.isLoading && <LoadingState minHeight={220} />}
      {list.isError && noProfile && (
        <Card>
          <CardContent>
            <Typography variant="body1" sx={{ mb: 1 }}>
              {t('consultation.list.noProfile')}
            </Typography>
            <RouterLink to="/app/availability">{t('consultation.list.createProfileLink')}</RouterLink>
          </CardContent>
        </Card>
      )}
      {list.isError && !noProfile && <ErrorState onRetry={() => void list.refetch()} />}

      {list.isSuccess && (
        <Grid container spacing={2.5} sx={{ alignItems: 'stretch' }}>
          <Grid
            size={{ xs: 12, md: 4 }}
            sx={{ display: { xs: selectedId ? 'none' : 'block', md: 'block' } }}
          >
            <Card sx={{ height: '100%', display: 'flex', flexDirection: 'column' }}>
              <CardContent sx={{ pb: 1 }}>
                <TextField
                  fullWidth
                  size="small"
                  label={t('consultation.inbox.searchLabel')}
                  placeholder={t('consultation.inbox.searchPlaceholder')}
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                  slotProps={{ input: { startAdornment: <Search fontSize="small" sx={{ color: 'text.secondary', me: 0.5 }} /> } }}
                />
              </CardContent>
              {filtered.length === 0 && (
                <EmptyState
                  title={items.length === 0 ? t('consultation.inbox.noConversationsTitle') : t('consultation.inbox.noResultsTitle')}
                  description={items.length === 0 ? t('consultation.inbox.noConversationsBody') : t('consultation.inbox.noResultsBody')}
                  minHeight={180}
                />
              )}
              {filtered.length > 0 && (
                <List sx={{ flex: 1, overflowY: 'auto', py: 0 }}>
                  {filtered.map((c) => {
                    const preview = previewById.get(c.id);
                    const last = preview?.last ?? null;
                    const previewText = last?.messageContent ?? c.chiefComplaintAndSymptoms ?? t('consultation.inbox.noMessagesYet');
                    return (
                      <ListItemButton
                        key={c.id}
                        selected={selectedId === c.id}
                        onClick={() => select(c.id)}
                        aria-label={t('consultation.inbox.caseLabel', { id: shortId(c.id) })}
                        sx={{
                          alignItems: 'flex-start',
                          borderTop: 1,
                          borderColor: 'divider',
                          borderInlineStart: '3px solid transparent',
                          '&.Mui-selected': {
                            backgroundColor: (th) =>
                              th.palette.mode === 'dark' ? 'rgba(61,184,196,0.16)' : 'rgba(14,140,153,0.08)',
                            borderInlineStartColor: 'primary.main',
                            '&:hover': {
                              backgroundColor: (th) =>
                                th.palette.mode === 'dark' ? 'rgba(61,184,196,0.22)' : 'rgba(14,140,153,0.12)',
                            },
                          },
                        }}
                      >
                        <ListItemText
                          primary={
                            <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
                              <Typography component="span" dir="auto" sx={{ fontWeight: 600 }}>
                                {nameByPatientId.get(c.patientId) ??
                                  t('consultation.inbox.caseLabel', { id: shortId(c.id) })}
                              </Typography>
                              {preview?.hasUnread && (
                                <Box
                                  component="span"
                                  aria-label={t('consultation.inbox.unread')}
                                  title={t('consultation.inbox.unread')}
                                  sx={{ width: 8, height: 8, borderRadius: '50%', bgcolor: 'error.main', flexShrink: 0 }}
                                />
                              )}
                            </Box>
                          }
                          secondary={
                            <>
                              <Typography
                                component="span"
                                variant="body2"
                                color="text.primary"
                                sx={{ display: 'block', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
                              >
                                {previewText}
                              </Typography>
                              <Typography component="span" variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.25 }}>
                                {t('consultation.inbox.caseLabel', { id: shortId(c.id) })}
                                {' · '}
                                {t('consultation.list.patientId', { id: shortId(c.patientId) })}
                                {' · '}
                                {formatDateTime(last?.sentAtUtc ?? c.requestedAtUtc, language)}
                              </Typography>
                            </>
                          }
                        />
                      </ListItemButton>
                    );
                  })}
                </List>
              )}
              {totalPages > 0 && (
                <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, px: 2, py: 1.5, borderTop: 1, borderColor: 'divider' }}>
                  <Button
                    variant="outlined"
                    size="small"
                    disabled={!hasPrev || list.isFetching}
                    onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
                  >
                    {t('consultation.list.previous')}
                  </Button>
                  <Typography variant="body2" color="text.secondary">
                    {t('consultation.list.pageOf', { page: displayPage, pages: totalPages })}
                    {' · '}
                    {t('consultation.list.total', { count: totalCount })}
                  </Typography>
                  <Button
                    variant="outlined"
                    size="small"
                    disabled={!hasNext || list.isFetching}
                    onClick={() => setPageNumber((p) => p + 1)}
                  >
                    {t('consultation.list.next')}
                  </Button>
                </Box>
              )}
            </Card>
          </Grid>

          <Grid
            size={{ xs: 12, md: 8 }}
            sx={{ display: { xs: selectedId ? 'block' : 'none', md: 'block' } }}
          >
            <Card sx={{ height: '100%', display: 'flex', flexDirection: 'column', minHeight: 420 }}>
              {!selectedId && (
                <EmptyState title={t('consultation.inbox.selectTitle')} description={t('consultation.inbox.selectBody')} />
              )}
              {selectedId && detail.isLoading && <LoadingState minHeight={320} />}
              {selectedId && detail.isError && <ErrorState onRetry={() => void detail.refetch()} />}
              {selectedId && detail.isSuccess && dc && (
                <CardContent sx={{ flex: 1, display: 'flex', flexDirection: 'column', gap: 1.5, minHeight: 0 }}>
                  <Box sx={{ display: 'flex', alignItems: 'center', gap: 1.5, flexWrap: 'wrap' }}>
                    <IconButton
                      onClick={() => select(null)}
                      aria-label={t('consultation.inbox.backToList')}
                      sx={{ display: { md: 'none' } }}
                    >
                      <ArrowBack />
                    </IconButton>
                    <Box sx={{ flex: 1, minWidth: 160 }}>
                      <Typography variant="h6" dir="auto">
                        {patientName ?? t('consultation.inbox.caseLabel', { id: shortId(dc.id) })}
                      </Typography>
                      <Typography variant="body2" color="text.secondary">
                        {patientName ? (
                          <>
                            {t('consultation.inbox.caseLabel', { id: shortId(dc.id) })}
                            {' · '}
                            {t('consultation.list.patientId', { id: shortId(dc.patientId) })}
                          </>
                        ) : (
                          t('consultation.list.patientId', { id: shortId(dc.patientId) })
                        )}
                      </Typography>
                    </Box>
                    <ConsultationStatusChip status={dc.status} />
                    <Button
                      component={RouterLink}
                      to={`/app/consultations/${dc.id}`}
                      variant="outlined"
                      size="small"
                    >
                      {t('consultation.inbox.openCase')}
                    </Button>
                    {/* The real video panel (inline) — the only place a
                        call can start now that the detail page's
                        conversation tab is gone. */}
                    <VideoCallPanel
                      variant="inline"
                      consultationId={dc.id}
                      chatRoomId={detail.data.chatRoomId}
                      status={dc.status}
                      canManage={canManage}
                      role={role}
                    />
                    {!videoEnabled && (
                      <Typography variant="caption" color="text.secondary" sx={{ flexBasis: '100%' }}>
                        {videoDisabledReason}
                      </Typography>
                    )}
                  </Box>
                  {detail.data.chatRoomId ? (
                    <ChatPanel
                      consultationId={dc.id}
                      chatRoomId={detail.data.chatRoomId}
                      isChatReadOnly={detail.data.isChatReadOnly}
                      stretch
                    />
                  ) : (
                    <Typography variant="body2" color="text.secondary">
                      {t(chatNoteKey)}
                    </Typography>
                  )}
                </CardContent>
              )}
              {selectedId && detail.isSuccess && !dc && (
                <CardContent>
                  <Typography>{t('consultation.detail.notFound', { id: selectedId })}</Typography>
                </CardContent>
              )}
            </Card>
          </Grid>
        </Grid>
      )}
    </>
  );
}
