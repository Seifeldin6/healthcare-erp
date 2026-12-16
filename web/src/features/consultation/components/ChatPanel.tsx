import { Fragment, useEffect, useRef, useState } from 'react';
import {
  Alert,
  Avatar,
  Box,
  Button,
  CircularProgress,
  IconButton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import AttachFileOutlined from '@mui/icons-material/AttachFileOutlined';
import DownloadOutlined from '@mui/icons-material/DownloadOutlined';
import SendIcon from '@mui/icons-material/Send';
import ChatBubbleOutlineOutlined from '@mui/icons-material/ChatBubbleOutlineOutlined';
import InfoOutlined from '@mui/icons-material/InfoOutlined';
import LocalPharmacyOutlined from '@mui/icons-material/LocalPharmacyOutlined';
import PersonOutlined from '@mui/icons-material/PersonOutlined';
import LockOutlined from '@mui/icons-material/LockOutlined';
import DoneOutlined from '@mui/icons-material/DoneOutlined';
import DoneAllOutlined from '@mui/icons-material/DoneAllOutlined';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { isConsultantRole } from '@/features/access-control/policy';
import { ALLOWED_ATTACHMENT_TYPES, chatApi, MAX_MESSAGE_LENGTH } from '../api/chatApi';
import { useChat, type ChatMessageView, type ChatTypingState } from '../hooks/useChat';

interface ChatPanelProps {
  consultationId: string;
  chatRoomId: string;
  isChatReadOnly: boolean;
  /**
   * When true (consultation detail page), the panel stretches to fill its
   * card and the message list grows with the available height (taller
   * minimum, viewport-capped maximum) instead of the fixed 360px box.
   * Default false keeps the compact height everywhere else.
   */
  stretch?: boolean;
}

/** Roles the chat endpoints and the hub admit (`ConsultationChatEndpoints` Participants policy + `ChatService.AuthorizeAsync`). */
const CHAT_PARTICIPANT_ROLES: ReadonlySet<string> = new Set(['Patient', 'Consultant', 'Pharmacist', 'Doctor']);

/** File states that are still being uploaded or scanned (`MediaFileStatus`). */
const PENDING_FILE_STATES: ReadonlySet<string> = new Set(['PendingUpload', 'Queued', 'Processing']);
const REJECTED_FILE_STATES: ReadonlySet<string> = new Set(['Rejected', 'Failed']);
const GONE_FILE_STATES: ReadonlySet<string> = new Set(['Expired', 'Purged']);

/**
 * Consultation chat — history + live SignalR messages + composer.
 *
 * - Own messages align to the flex-end side (left in RTL, right in LTR);
 *   the sender is labelled by role (patient / consultant / doctor /
 *   system), never by a fabricated name. Own messages carry a receipt
 *   tick: one check = sent, two = delivered, two highlighted = read.
 * - "Load older" pages back through the cursor history.
 * - The other participant's typing shows above the composer; our own
 *   keystrokes send throttled StartTyping / idle StopTyping.
 * - The composer is disabled when the room is read-only (closed by a
 *   prescription, completion or cancellation). While the live connection
 *   is down, messages and attachments still go out over REST.
 * - Attachments: the paper-clip button uploads a JPEG/PNG/WEBP image
 *   (max 10 MB) or a PDF (max 15 MB), validated client-side first; a
 *   received attachment shows "checking" until the media worker marks it
 *   Ready, then an image preview or a download link.
 * - Enter sends, Shift+Enter adds a line. A failed send restores the
 *   draft and is NOT retried automatically (a hub retry could duplicate);
 *   sending the restored draft over REST reuses its client message id.
 */
export function ChatPanel({ consultationId, chatRoomId, isChatReadOnly, stretch = false }: ChatPanelProps) {
  const { t } = useTranslation();
  const direction = useUiStore((s) => s.direction);
  const myUserId = useAuthStore((s) => s.user?.id ?? null);
  const myRole = useAuthStore((s) => s.user?.role ?? null);
  const isParticipant = myRole !== null && CHAT_PARTICIPANT_ROLES.has(myRole);
  const chat = useChat(consultationId, chatRoomId, isChatReadOnly, myUserId);
  const [draft, setDraft] = useState('');

  const listRef = useRef<HTMLDivElement | null>(null);
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const stickToBottomRef = useRef(true);

  const handleScroll = () => {
    const el = listRef.current;
    if (!el) return;
    stickToBottomRef.current = el.scrollHeight - el.scrollTop - el.clientHeight < 80;
  };

  const lastMessageId = chat.messages.at(-1)?.id;
  useEffect(() => {
    const el = listRef.current;
    if (el && stickToBottomRef.current) el.scrollTop = el.scrollHeight;
  }, [lastMessageId]);

  const composerLocked = chat.readOnly || !isParticipant;
  const overLimit = draft.length > MAX_MESSAGE_LENGTH;
  const canSend = !composerLocked && !chat.sending && draft.trim().length > 0 && !overLimit;

  const handleSend = async () => {
    if (!canSend) return;
    const text = draft;
    setDraft('');
    const ok = await chat.send(text);
    if (!ok) setDraft(text);
  };

  const limitText =
    chat.sendErrorLimitBytes !== null
      ? t('chatExtra.megabytes', { value: Math.round(chat.sendErrorLimitBytes / (1024 * 1024)) })
      : '';

  const sendErrorText =
    chat.sendError === 'tooLong'
      ? t('consultation.chat.tooLong', { max: MAX_MESSAGE_LENGTH })
      : chat.sendError === 'uploadRateLimited'
        ? t('chatExtra.uploadRateLimited')
        : chat.sendError === 'readOnly'
          ? // The read-only note below already says the chat is closed.
            chat.readOnly
            ? null
            : t('chatExtra.chatClosed')
          : chat.sendError === 'tooLarge'
            ? t('consultation.chat.fileTooLarge', { max: limitText })
            : chat.sendError === 'badType'
              ? t('consultation.chat.invalidFileType')
              : chat.sendError === 'uploadFailed'
                ? t('consultation.chat.uploadFailed')
                : chat.sendError === 'failed'
                  ? t('consultation.chat.sendFailed')
                  : null;

  return (
    <Stack sx={{ gap: 1.5, ...(stretch ? { flex: 1, minHeight: 0 } : {}) }}>
      {chat.status === 'connecting' && (
        <Alert severity="info" icon={<CircularProgress size={16} />}>
          {t('consultation.chat.connecting')}
        </Alert>
      )}
      {chat.status === 'reconnecting' && (
        <Alert severity="warning">{t('consultation.chat.reconnecting')}</Alert>
      )}
      {chat.status === 'failed' && (
        <Alert
          severity="error"
          action={
            <Button color="inherit" size="small" onClick={chat.reconnect}>
              {t('common.retry')}
            </Button>
          }
        >
          {t('consultation.chat.connectionFailed')}
        </Alert>
      )}
      {chat.usingRestFallback && !composerLocked && (
        <Typography variant="caption" sx={{ color: 'text.secondary', px: 0.5, mt: -0.5 }}>
          {t('chatExtra.restFallback')}
        </Typography>
      )}
      {chat.videoNotice === 'started' && (
        <Alert severity="info">{t('consultation.chat.videoStarted')}</Alert>
      )}
      {chat.videoNotice === 'ended' && (
        <Alert severity="info">{t('consultation.chat.videoEnded')}</Alert>
      )}
      {chat.prescriptionIssued && (
        <Alert severity="info">{t('consultation.chat.prescriptionIssued')}</Alert>
      )}

      {chat.historyLoading ? (
        <LoadingState minHeight={200} />
      ) : chat.historyError ? (
        <ErrorState onRetry={chat.refetchHistory} minHeight={200} />
      ) : (
        <Box
          ref={listRef}
          onScroll={handleScroll}
          sx={{
            ...(stretch
              ? { flex: 1, minHeight: 420, maxHeight: 'min(62vh, 720px)' }
              : { maxHeight: 360 }),
            overflowY: 'auto',
            display: 'flex',
            flexDirection: 'column',
            gap: 0.5,
            px: { xs: 1.5, sm: 2.5 },
            py: 2,
            borderRadius: tokens.radius,
            border: '1px solid',
            borderColor: 'surface.frame',
            bgcolor: 'surface.sunk',
            overscrollBehavior: 'contain',
            scrollbarWidth: 'thin',
          }}
        >
          {chat.canLoadOlder && (
            <Box sx={{ textAlign: 'center', mb: 1 }}>
              <Button
                size="small"
                variant="outlined"
                disabled={chat.loadingOlder}
                onClick={chat.loadOlder}
                startIcon={chat.loadingOlder ? <CircularProgress size={14} /> : undefined}
                sx={{ bgcolor: 'surface.controlBg' }}
              >
                {t('consultation.chat.loadOlder')}
              </Button>
            </Box>
          )}
          {chat.olderError && <Alert severity="error">{t('chatExtra.olderFailed')}</Alert>}
          {chat.messages.length === 0 ? (
            <Box sx={{ m: 'auto', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1.5, py: 4, color: 'text.secondary' }}>
              <ChatBubbleOutlineOutlined aria-hidden sx={{ fontSize: 32, color: 'text.disabled' }} />
              <Typography variant="body2" align="center">
                {t('consultation.chat.noMessages')}
              </Typography>
            </Box>
          ) : (
            chat.messages.map((m, i) => {
              const prev = i > 0 ? chat.messages[i - 1] : undefined;
              const next = chat.messages[i + 1];
              const newDay = !prev || dayKey(prev.sentAtUtc) !== dayKey(m.sentAtUtc);
              // A "group" is a run of messages from the same sender on the
              // same day: the sender line shows once, at its start.
              const groupStart = newDay || prev?.senderUserId !== m.senderUserId;
              const groupEnd = !next || next.senderUserId !== m.senderUserId || dayKey(next.sentAtUtc) !== dayKey(m.sentAtUtc);
              return (
                <Fragment key={m.id}>
                  {newDay && <DaySeparator iso={m.sentAtUtc} />}
                  <ChatMessageBubble
                    message={m}
                    mine={m.senderUserId === myUserId}
                    groupStart={groupStart}
                    groupEnd={groupEnd}
                  />
                </Fragment>
              );
            })
          )}
        </Box>
      )}

      {chat.readOnly && (
        <Alert severity="info" icon={<LockOutlined fontSize="small" />}>
          {t('chatExtra.chatClosed')}
        </Alert>
      )}

      <TypingIndicator typing={chat.readOnly ? null : chat.typing} />

      {/* The file input is visually hidden; the paper-clip button opens it.
          `value` is cleared on every pick so the same file can be sent twice. */}
      <input
        ref={fileInputRef}
        type="file"
        hidden
        accept={ALLOWED_ATTACHMENT_TYPES.join(',')}
        aria-label={t('consultation.chat.attachLabel')}
        onChange={(e) => {
          const file = e.target.files?.[0];
          e.target.value = '';
          if (file) void chat.sendAttachment(file);
        }}
      />
      {/* Composer — a rounded field with a round send button centred on it.
          The counter is its own caption below the row (not the field's
          helper text), so the row is exactly one input tall. */}
      <Stack direction="row" sx={{ gap: 1, alignItems: 'center' }}>
        <IconButton
          aria-label={t('consultation.chat.attach')}
          disabled={composerLocked || chat.uploading}
          onClick={() => fileInputRef.current?.click()}
          sx={{ flexShrink: 0 }}
        >
          {chat.uploading ? <CircularProgress size={20} aria-label={t('consultation.chat.uploading')} /> : <AttachFileOutlined aria-hidden />}
        </IconButton>
        <TextField
          fullWidth
          multiline
          maxRows={4}
          placeholder={t('consultation.chat.typeMessage')}
          value={draft}
          disabled={composerLocked}
          error={overLimit}
          onChange={(e) => {
            setDraft(e.target.value);
            chat.notifyTyping(e.target.value);
          }}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && !e.shiftKey) {
              e.preventDefault();
              void handleSend();
            }
          }}
          slotProps={{ htmlInput: { 'aria-label': t('consultation.chat.typeMessage'), dir: 'auto' } }}
          sx={{
            '& .MuiOutlinedInput-root': {
              borderRadius: tokens.radius,
              px: 1.75,
              py: 1.125,
              bgcolor: 'background.paper',
            },
          }}
        />
        <IconButton
          aria-label={t('consultation.chat.send')}
          disabled={!canSend}
          onClick={() => void handleSend()}
          sx={{
            flexShrink: 0,
            width: 44,
            height: 44,
            borderRadius: tokens.radius,
            color: 'surface.onPrimarySolid',
            bgcolor: 'surface.primarySolid',
            '&:hover': { bgcolor: 'surface.primarySolidHover' },
            // Disabled stays readable, never a washed-out dead button.
            '&.Mui-disabled': {
              bgcolor: 'action.disabledBackground',
              color: 'text.secondary',
              border: '1px solid',
              borderColor: 'divider',
            },
          }}
        >
          {/* MUI's Send icon points right; in RTL it must point left.
              Inline `style` (not `sx`): the RTL Emotion cache runs every
              `sx` rule through stylis-plugin-rtl, so a flip written there
              is fragile; an inline style reaches the <svg> untouched.
              `direction` (not the language) decides. */}
          <SendIcon aria-hidden style={direction === 'rtl' ? { transform: 'scaleX(-1)' } : undefined} />
        </IconButton>
      </Stack>
      {/* Char counter — its own caption below the composer row. Over the
          limit it shows the error text in error color; the field keeps
          `error={overLimit}` so its border still goes red. */}
      <Typography
        variant="caption"
        sx={{ textAlign: 'end', px: 1, mt: -0.75, color: overLimit ? 'error.main' : 'text.secondary', ...numericSx }}
      >
        {overLimit
          ? t('consultation.chat.tooLong', { max: MAX_MESSAGE_LENGTH })
          : t('consultation.chat.charCount', { count: draft.length, max: MAX_MESSAGE_LENGTH })}
      </Typography>
      {sendErrorText && <Alert severity="error">{sendErrorText}</Alert>}
    </Stack>
  );
}

/** The other participant's typing indicator — announced politely to screen readers. */
function TypingIndicator({ typing }: { typing: ChatTypingState | null }) {
  const { t } = useTranslation();
  const text = !typing
    ? ''
    : typing.senderRole === 'Patient'
      ? t('chatExtra.typing.patient')
      : isConsultantRole(typing.senderRole) || typing.senderRole === 'Doctor'
        ? t('chatExtra.typing.consultant')
        : t('chatExtra.typing.other');
  return (
    <Typography
      variant="caption"
      role="status"
      aria-live="polite"
      sx={{ color: 'text.secondary', px: 2, minHeight: 18, mt: -0.75, fontStyle: 'italic' }}
    >
      {text}
    </Typography>
  );
}

/** Calendar day of a timestamp, for day separators and grouping. */
function dayKey(iso: string): string {
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? iso : `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;
}

function timeOnly(iso: string, language: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', { hour: 'numeric', minute: '2-digit' }).format(d);
}

function DaySeparator({ iso }: { iso: string }) {
  const language = useUiStore((s) => s.language);
  return (
    <Box sx={{ display: 'flex', justifyContent: 'center', my: 1.5 }}>
      <Typography
        variant="caption"
        sx={{
          px: 1,
          py: 0.25,
          borderRadius: tokens.radiusSm,
          fontWeight: 600,
          color: 'text.secondary',
          bgcolor: 'background.paper',
          border: '1px solid',
          borderColor: 'divider',
          ...numericSx,
        }}
      >
        {formatDate(iso, language)}
      </Typography>
    </Box>
  );
}

/**
 * An attachment inside a bubble. While the media worker is still
 * scanning the file (PendingUpload / Queued / Processing) a "checking"
 * line shows and nothing is fetched; a rejected or expired file says so.
 * Otherwise the bytes are fetched through the authenticated API (JSON
 * with a short-lived signed link, then the link) and rendered from an
 * object URL. Object URLs are revoked on unmount. The token is never put
 * in a URL. `AttachmentStatusChanged` flips the state live, and the
 * parent keys this component on it so a newly Ready file is fetched.
 */
function ChatAttachment({ message }: { message: ChatMessageView }) {
  const { t } = useTranslation();
  const [objectUrl, setObjectUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);
  const attachmentUrl = message.attachmentUrl ?? '';
  const fileState = message.attachmentStatus;
  const fetchable = !fileState || fileState === 'Ready';

  useEffect(() => {
    if (!attachmentUrl || !fetchable) return undefined;
    let cancelled = false;
    let current: string | null = null;
    chatApi
      .downloadAttachment(attachmentUrl)
      .then((blob) => {
        if (cancelled) return;
        current = URL.createObjectURL(blob);
        setObjectUrl(current);
      })
      .catch(() => {
        if (!cancelled) setFailed(true);
      });
    return () => {
      cancelled = true;
      if (current) URL.revokeObjectURL(current);
    };
  }, [attachmentUrl, fetchable]);

  const fileName = message.attachment?.fileName ?? message.messageContent ?? t('consultation.chat.attachmentFile');
  const caption = (
    <Typography variant="caption" dir="auto" sx={{ overflowWrap: 'anywhere', opacity: 0.85 }}>
      {fileName}
    </Typography>
  );

  const stateLine = (text: string, spinner = false) => (
    <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
        {spinner && <CircularProgress size={14} color="inherit" />}
        <Typography variant="caption" sx={{ overflowWrap: 'anywhere', opacity: 0.9 }}>
          {text}
        </Typography>
      </Box>
      {caption}
    </Box>
  );

  if (fileState && PENDING_FILE_STATES.has(fileState)) return stateLine(t('chatExtra.attachment.processing'), true);
  if (fileState && REJECTED_FILE_STATES.has(fileState)) return stateLine(t('chatExtra.attachment.rejected'));
  if (fileState && GONE_FILE_STATES.has(fileState)) return stateLine(t('chatExtra.attachment.unavailable'));
  if (failed) return stateLine(t('consultation.chat.attachmentLoadFailed'));

  if (!objectUrl) {
    return (
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, py: 0.5 }}>
        <CircularProgress size={16} color="inherit" />
        {caption}
      </Box>
    );
  }

  if (message.messageType === 'Image') {
    return (
      <Box sx={{ display: 'flex', flexDirection: 'column', gap: 0.5 }}>
        <Box
          component="img"
          src={objectUrl}
          alt={t('consultation.chat.attachmentImage')}
          sx={{ display: 'block', maxWidth: '100%', maxHeight: 240, borderRadius: 1.5 }}
        />
        {caption}
      </Box>
    );
  }
  return (
    <Button
      component="a"
      href={objectUrl}
      target="_blank"
      rel="noreferrer"
      download={fileName}
      startIcon={<DownloadOutlined aria-hidden />}
      size="small"
      color="inherit"
      sx={{ textTransform: 'none', justifyContent: 'flex-start', px: 0, minWidth: 0 }}
    >
      <Box component="span" dir="auto" sx={{ overflowWrap: 'anywhere', textAlign: 'start' }}>
        {fileName}
      </Box>
    </Button>
  );
}

/** Receipt tick on the caller's own messages. */
function ReceiptTick({ message }: { message: ChatMessageView }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const label =
    message.receipt === 'Read'
      ? t('chatExtra.receipt.read')
      : message.receipt === 'Delivered'
        ? t('chatExtra.receipt.delivered')
        : t('chatExtra.receipt.sent');
  const at =
    message.receipt === 'Read' && message.readAtUtc
      ? formatDateTime(message.readAtUtc, language)
      : message.receipt === 'Delivered' && message.deliveredAtUtc
        ? formatDateTime(message.deliveredAtUtc, language)
        : null;
  const Icon = message.receipt === 'Sent' ? DoneOutlined : DoneAllOutlined;
  return (
    <Box
      component="span"
      role="img"
      aria-label={label}
      title={at ? `${label} — ${at}` : label}
      data-receipt={message.receipt}
      sx={{
        display: 'inline-flex',
        // Read: full strength; delivered / sent: dimmed (the icon shape tells them apart too).
        opacity: message.receipt === 'Read' ? 1 : 0.65,
        '& svg': { fontSize: 15 },
      }}
    >
      <Icon />
    </Box>
  );
}

function ChatMessageBubble({
  message,
  mine,
  groupStart,
  groupEnd,
}: {
  message: ChatMessageView;
  mine: boolean;
  groupStart: boolean;
  groupEnd: boolean;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const clinician = isConsultantRole(message.senderRole) || message.senderRole === 'Doctor';

  const senderLabel = mine
    ? t('consultation.chat.you')
    : isConsultantRole(message.senderRole)
      ? t('consultation.chat.senderPharmacist')
      : message.senderRole === 'Doctor'
        ? t('nav.roles.Doctor')
        : message.senderRole === 'Patient'
          ? t('consultation.chat.senderPatient')
          : message.senderRole === 'System'
            ? t('consultation.chat.senderSystem')
            : (message.senderRole ?? '—');

  // System notices: a centred pill, no bubble.
  if (message.senderRole === 'System' || message.messageType === 'SystemNotice') {
    return (
      <Box sx={{ display: 'flex', justifyContent: 'center', my: 1 }}>
        <Typography
          variant="body2"
          align="center"
          dir="auto"
          sx={{
            display: 'inline-flex',
            alignItems: 'center',
            gap: 0.75,
            px: 1.25,
            py: 0.5,
            borderRadius: tokens.radiusSm,
            border: '1px solid',
            borderColor: 'surface.primaryLine',
            color: 'text.secondary',
            bgcolor: 'status.infoTint',
            '& svg': { fontSize: 16, color: 'primary.main' },
          }}
        >
          <InfoOutlined aria-hidden />
          {message.messageContent ?? '—'}
        </Typography>
      </Box>
    );
  }

  const time = timeOnly(message.sentAtUtc, language);
  // Physical corners on purpose: the RTL stylis plugin flips them, so
  // the "tail" corner lands on the sender's side in both directions.
  const tail = mine
    ? { borderBottomRightRadius: groupEnd ? 3 : 10, borderTopRightRadius: groupStart ? 10 : 3 }
    : { borderBottomLeftRadius: groupEnd ? 3 : 10, borderTopLeftRadius: groupStart ? 10 : 3 };

  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'flex-end',
        gap: 1,
        flexDirection: mine ? 'row-reverse' : 'row',
        mt: groupStart ? 1.25 : 0,
      }}
    >
      {/* The other side gets an avatar (role icon — never a made-up face)
          on the last bubble of its group; a spacer keeps the column. */}
      {!mine && (
        <Box sx={{ width: 32, flexShrink: 0 }}>
          {groupEnd && (
            <Avatar
              aria-hidden
              sx={{
                width: 32,
                height: 32,
                bgcolor: clinician ? 'status.infoTint' : 'status.neutralTint',
                color: clinician ? 'primary.main' : 'text.secondary',
                '& svg': { fontSize: 18 },
              }}
            >
              {clinician ? <LocalPharmacyOutlined /> : <PersonOutlined />}
            </Avatar>
          )}
        </Box>
      )}
      <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: mine ? 'flex-end' : 'flex-start', maxWidth: { xs: '82%', sm: '70%' }, minWidth: 0 }}>
        {groupStart && (
          <Typography variant="caption" sx={{ mb: 0.5, px: 0.5, fontWeight: 600, color: 'text.secondary' }}>
            {senderLabel}
          </Typography>
        )}
        <Box
          sx={{
            px: 1.75,
            pt: 1,
            pb: 0.75,
            borderRadius: '10px',
            ...tail,
            ...(mine
              ? { color: 'surface.onPrimarySolid', bgcolor: 'surface.primarySolid' }
              : { color: 'text.primary', bgcolor: 'background.paper', border: 1, borderColor: 'divider' }),
          }}
        >
          {message.attachmentUrl ? (
            <ChatAttachment key={message.attachmentStatus ?? 'unknown'} message={message} />
          ) : (
            <Typography
              variant="body2"
              component="div"
              dir="auto"
              sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', lineHeight: 1.65 }}
            >
              {message.messageContent ?? '—'}
            </Typography>
          )}
          <Box
            sx={{
              mt: 0.25,
              display: 'flex',
              alignItems: 'center',
              gap: 0.5,
              justifyContent: mine ? 'flex-start' : 'flex-end',
              opacity: mine ? 0.85 : 0.6,
            }}
          >
            <Typography
              component="span"
              variant="caption"
              title={formatDateTime(message.sentAtUtc, language)}
              sx={{ fontSize: 11, ...numericSx }}
            >
              {time}
            </Typography>
            {mine && <ReceiptTick message={message} />}
          </Box>
        </Box>
      </Box>
    </Box>
  );
}
