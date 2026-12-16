import { useMemo } from 'react';
import {
  Avatar,
  Box,
  Button,
  IconButton,
  InputAdornment,
  List,
  ListItemButton,
  ListItemText,
  TextField,
  Typography,
} from '@mui/material';
import { BackArrowIcon } from '@/shared/components/BackArrowIcon';
import Search from '@mui/icons-material/Search';
import PersonOutlined from '@mui/icons-material/PersonOutlined';
import { Link as RouterLink, useSearchParams } from 'react-router-dom';
import { useQueries } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx, tokens } from '@/shared/theme/theme';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import { isConsultantRole } from '@/features/access-control/policy';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, shortId } from '@/shared/utils/format';
import { consultationKeys } from '../api/consultantApi';
import { chatApi, type ChatMessageResponse } from '../api/chatApi';
import { consultationApi, hasChatRoom } from '../api/consultationApi';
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
  // Search text and page live in the URL next to ?caseId, so a reload
  // keeps the same list and the same open conversation.
  const { filters, setFilter } = useUrlFilters({ q: '', page: 1 });
  const pageNumber = Math.max(1, Math.floor(filters.page) || 1);
  const query = filters.q;
  const setPageNumber = (p: number) => setFilter('page', Math.max(1, p));

  const list = useConsultationList({ pageNumber, pageSize: PAGE_SIZE });
  const items = list.data?.items ?? [];
  const totalPages = list.data?.totalPages ?? 0;
  const totalCount = list.data?.totalCount ?? 0;
  const displayPage = list.data?.pageNumber ?? pageNumber;

  const noProfile =
    list.error instanceof ApiError && list.error.status === 404 && isConsultantRole(role);

  // Last-message preview per loaded consultation. Only statuses that can
  // have a chat room are fetched (hasChatRoom) — the others fall back to
  // the complaint text without a request. A 404 still means the room does
  // not exist yet — that is a normal "no messages yet", not an error.
  const previews = useQueries({
    queries: items.map((c) => ({
      queryKey: [...consultationKeys.messages(c.id), 'preview'],
      enabled: hasChatRoom(c.status),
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
  // Pharmacist/Doctor. One query per DISTINCT patient: several rows often
  // share a patient, and passing the same key to useQueries more than once
  // is a "Duplicate Queries" bug in React Query. A row falls back to the
  // case short id while loading / on error / with no name — never a
  // fabricated name.
  // Every distinct patient gets one query (so a row can also read a name
  // the chat header already cached); it only FETCHES when one of that
  // patient's rows has consent and the role may read summaries.
  const canReadSummaries = isConsultantRole(role) || role === 'Doctor';
  const namePatients = useMemo(() => {
    const consentById = new Map<string, boolean>();
    items.forEach((c) => {
      consentById.set(c.patientId, (consentById.get(c.patientId) ?? false) || Boolean(c.clinicalSummaryConsentGranted));
    });
    return [...consentById].map(([patientId, consent]) => ({ patientId, consent }));
  }, [items]);
  const rowNames = useQueries({
    queries: namePatients.map(({ patientId, consent }) => ({
      queryKey: consultationKeys.clinicalSummary(patientId),
      queryFn: () => consultationApi.getClinicalSummary(patientId),
      enabled: consent && canReadSummaries,
    })),
  });
  const nameByPatientId = useMemo(() => {
    const map = new Map<string, string>();
    namePatients.forEach(({ patientId }, i) => {
      const name = rowNames[i]?.data?.patient?.fullName;
      if (name) map.set(patientId, name);
    });
    return map;
  }, [namePatients, rowNames]);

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
    setSearchParams(
      (prev) => {
        const next = new URLSearchParams(prev);
        if (id) next.set('caseId', id);
        else next.delete('caseId');
        return next;
      },
      { replace: true },
    );
  };
  const detail = useConsultationDetail(selectedId ?? '');
  const canManage = isConsultantRole(role) && can(P.consultationCaseManage);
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
    Boolean(dc?.clinicalSummaryConsentGranted) && (isConsultantRole(role) || role === 'Doctor');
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
    isConsultantRole(role) &&
    canManage &&
    (dc?.status === 'ActiveChat' || dc?.status === 'Confirmed' || dc?.status === 'InVideoCall');
  const videoDisabledReason =
    dc?.status === 'Completed' ||
    dc?.status === 'Rejected' ||
    dc?.status === 'Expired' ||
    dc?.status === 'Cancelled'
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
        <EmptyState
          title={t('consultation.list.noProfile')}
          action={
            <Button component={RouterLink} to="/app/availability" variant="contained">
              {t('consultation.list.createProfileLink')}
            </Button>
          }
        />
      )}
      {list.isError && !noProfile && <ErrorState onRetry={() => void list.refetch()} />}

      {list.isSuccess && (
        // One framed two-pane unit: the conversation list is docked as a
        // column with a hairline on its inline-end edge, not a floating card.
        <Box
          sx={{
            display: 'grid',
            gridTemplateColumns: { xs: '1fr', md: 'minmax(280px, 340px) minmax(0, 1fr)' },
            border: '1px solid',
            borderColor: 'divider',
            borderRadius: tokens.radius,
            overflow: 'hidden',
            minHeight: { md: 560 },
            bgcolor: 'background.paper',
          }}
        >
          <Box
            component="section"
            aria-label={t('consultation.inbox.title')}
            sx={{
              display: { xs: selectedId ? 'none' : 'flex', md: 'flex' },
              flexDirection: 'column',
              minWidth: 0,
              bgcolor: 'surface.sunk',
              borderInlineEnd: { md: '1px solid' },
              borderColor: { md: 'divider' },
            }}
          >
            <Box sx={{ p: 1.5, borderBottom: '1px solid', borderColor: 'divider' }}>
              <TextField
                fullWidth
                size="small"
                label={t('consultation.inbox.searchLabel')}
                placeholder={t('consultation.inbox.searchPlaceholder')}
                value={query}
                onChange={(e) => setFilter('q', e.target.value)}
                slotProps={{
                  input: {
                    startAdornment: (
                      <InputAdornment position="start">
                        <Search fontSize="small" sx={{ color: 'text.secondary' }} />
                      </InputAdornment>
                    ),
                  },
                }}
                sx={{ '& .MuiOutlinedInput-root': { bgcolor: 'background.paper' } }}
              />
            </Box>
            {filtered.length === 0 && (
              <EmptyState
                title={items.length === 0 ? t('consultation.inbox.noConversationsTitle') : t('consultation.inbox.noResultsTitle')}
                description={items.length === 0 ? t('consultation.inbox.noConversationsBody') : t('consultation.inbox.noResultsBody')}
                minHeight={180}
                action={
                  items.length > 0 ? (
                    <Button variant="outlined" onClick={() => setFilter('q', '')}>
                      {t('uiCommon.clearFilters')}
                    </Button>
                  ) : undefined
                }
              />
            )}
            {filtered.length > 0 && (
              <List sx={{ flex: 1, overflowY: 'auto', py: 0 }}>
                {filtered.map((c) => {
                  const preview = previewById.get(c.id);
                  const last = preview?.last ?? null;
                  const previewText = last?.messageContent ?? c.chiefComplaintAndSymptoms ?? t('consultation.inbox.noMessagesYet');
                  const unread = Boolean(preview?.hasUnread);
                  return (
                    <ListItemButton
                      key={c.id}
                      selected={selectedId === c.id}
                      onClick={() => select(c.id)}
                      aria-label={t('consultation.inbox.caseLabel', { id: shortId(c.id) })}
                      aria-current={selectedId === c.id ? 'true' : undefined}
                      sx={(theme) => ({
                        alignItems: 'flex-start',
                        gap: 1.5,
                        py: 1.25,
                        px: 1.5,
                        borderBottom: '1px solid',
                        borderColor: 'divider',
                        '&:hover': { bgcolor: 'surface.rowHover' },
                        '&.Mui-selected': {
                          bgcolor: 'action.selected',
                          // A 3px bar on the start edge. Written LTR: the RTL
                          // style cache mirrors the inset shadow.
                          boxShadow: `inset 3px 0 0 ${theme.palette.primary.main}`,
                          '&:hover': { bgcolor: 'surface.selectedHover' },
                        },
                        '&.Mui-focusVisible': { outline: `2px solid ${theme.palette.primary.main}`, outlineOffset: -2 },
                      })}
                    >
                      <ConversationAvatar name={nameByPatientId.get(c.patientId) ?? null} />
                      <ListItemText
                        sx={{ my: 0, minWidth: 0 }}
                        primary={
                          <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
                            <Typography
                              component="span"
                              dir="auto"
                              sx={{ fontWeight: unread ? 700 : 600, flex: 1, minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
                            >
                              {nameByPatientId.get(c.patientId) ?? t('consultation.inbox.caseLabel', { id: shortId(c.id) })}
                            </Typography>
                            <Typography component="span" variant="caption" sx={{ ...numericSx, color: 'text.secondary', whiteSpace: 'nowrap' }}>
                              {formatDateTime(last?.sentAtUtc ?? c.requestedAtUtc, language)}
                            </Typography>
                            {unread && (
                              <Box
                                component="span"
                                role="img"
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
                              sx={{ display: 'block', mt: 0.25, color: 'text.primary', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
                            >
                              {previewText}
                            </Typography>
                            <Typography
                              component="span"
                              variant="caption"
                              sx={{ ...numericSx, display: 'flex', flexWrap: 'wrap', columnGap: 1.5, mt: 0.25, color: 'text.secondary' }}
                            >
                              {/* The case label moves here only when the title shows the name. */}
                              {nameByPatientId.has(c.patientId) && <span>{t('consultation.inbox.caseLabel', { id: shortId(c.id) })}</span>}
                              <span>{t('consultation.list.patientId', { id: shortId(c.patientId) })}</span>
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
              <Box sx={{ px: 1.5, py: 1.25, borderTop: '1px solid', borderColor: 'divider', mt: 'auto' }}>
                <Pager
                  pageNumber={displayPage}
                  totalPages={totalPages}
                  totalCount={totalCount}
                  disabled={list.isFetching}
                  onChange={setPageNumber}
                />
              </Box>
            )}
          </Box>

          <Box
            component="section"
            aria-label={t('consultExtra.ui.inbox.conversation')}
            sx={{
              display: { xs: selectedId ? 'flex' : 'none', md: 'flex' },
              flexDirection: 'column',
              minWidth: 0,
              minHeight: 420,
            }}
          >
            {!selectedId && (
              <EmptyState title={t('consultation.inbox.selectTitle')} description={t('consultation.inbox.selectBody')} />
            )}
            {selectedId && detail.isLoading && <LoadingState minHeight={320} />}
            {selectedId && detail.isError && <ErrorState onRetry={() => void detail.refetch()} />}
            {selectedId && detail.isSuccess && dc && (
              <Box sx={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 0 }}>
                <Box
                  sx={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: 1.5,
                    flexWrap: 'wrap',
                    px: 2,
                    py: 1.5,
                    borderBottom: '1px solid',
                    borderColor: 'divider',
                  }}
                >
                  <IconButton
                    onClick={() => select(null)}
                    aria-label={t('consultation.inbox.backToList')}
                    sx={{ display: { md: 'none' } }}
                  >
                    <BackArrowIcon />
                  </IconButton>
                  <ConversationAvatar name={patientName ?? null} size={40} />
                  <Box sx={{ flex: 1, minWidth: 160 }}>
                    <Typography component="h2" variant="h6" sx={{ fontWeight: 600, lineHeight: 1.3 }}>
                      {/* bdi: a Latin name keeps its own direction but the
                          line still aligns with the page. */}
                      <bdi>{patientName ?? t('consultation.inbox.caseLabel', { id: shortId(dc.id) })}</bdi>
                    </Typography>
                    <Typography
                      variant="body2"
                      sx={{ ...numericSx, display: 'flex', flexWrap: 'wrap', columnGap: 1.5, color: 'text.secondary' }}
                    >
                      {patientName && <span>{t('consultation.inbox.caseLabel', { id: shortId(dc.id) })}</span>}
                      <span>{t('consultation.list.patientId', { id: shortId(dc.patientId) })}</span>
                    </Typography>
                  </Box>
                  <ConsultationStatusChip status={dc.status} />
                  <Button component={RouterLink} to={`/app/consultations/${dc.id}`} variant="outlined" size="small">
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
                    <Typography variant="caption" sx={{ flexBasis: '100%', color: 'text.secondary' }}>
                      {videoDisabledReason}
                    </Typography>
                  )}
                </Box>
                <Box sx={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 0, p: 2 }}>
                  {detail.data.chatRoomId ? (
                    <ChatPanel
                      consultationId={dc.id}
                      chatRoomId={detail.data.chatRoomId}
                      isChatReadOnly={detail.data.isChatReadOnly}
                      stretch
                    />
                  ) : (
                    <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                      {t(chatNoteKey)}
                    </Typography>
                  )}
                </Box>
              </Box>
            )}
            {selectedId && detail.isSuccess && !dc && (
              <EmptyState
                title={t('consultation.detail.notFound', { id: selectedId })}
                action={
                  <Button variant="outlined" onClick={() => select(null)}>
                    {t('consultation.inbox.backToList')}
                  </Button>
                }
              />
            )}
          </Box>
        </Box>
      )}
    </>
  );
}

/** Initials avatar (or a person icon when the name is not shared); the theme's tint colours. */
function ConversationAvatar({ name, size = 36 }: { name: string | null; size?: number }) {
  const initials = name
    ? name.trim().split(/\s+/).filter(Boolean).slice(0, 2).map((p) => p[0]!.toUpperCase()).join('')
    : '';
  return (
    <Avatar aria-hidden sx={{ width: size, height: size, fontSize: size * 0.38, fontWeight: 600, flexShrink: 0 }}>
      {initials || <PersonOutlined sx={{ fontSize: size * 0.55 }} />}
    </Avatar>
  );
}
