import { useEffect, useRef, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Paper,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import SendIcon from '@mui/icons-material/Send';
import ChatBubbleOutlineOutlined from '@mui/icons-material/ChatBubbleOutlineOutlined';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { MAX_MESSAGE_LENGTH, type ChatMessageResponse } from '../api/chatApi';
import { useChat } from '../hooks/useChat';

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

/**
 * Consultation chat — history + live SignalR messages + composer.
 *
 * - Own messages align to the flex-end side (left in RTL, right in LTR —
 *   the same mirroring as WhatsApp); the sender is labelled by role
 *   (patient / pharmacist / system), never by a fabricated name.
 * - The composer is disabled when the room is read-only (a prescription
 *   closed it — contract §3.5) and the send button is disabled while the
 *   connection is not live. No attachment UI exists anywhere: the backend
 *   rejects attachments (contract §5.4 rule 7, BACKEND_FIXES.md #14).
 * - Enter sends, Shift+Enter adds a line. A failed send restores the
 *   draft; a rate-limit failure shows a friendly message and is NOT
 *   retried (the hub has no idempotency key — a retry would duplicate).
 */
export function ChatPanel({ consultationId, chatRoomId, isChatReadOnly, stretch = false }: ChatPanelProps) {
  const { t } = useTranslation();
  const direction = useUiStore((s) => s.direction);
  const myUserId = useAuthStore((s) => s.user?.id);
  const chat = useChat(consultationId, chatRoomId, isChatReadOnly);
  const [draft, setDraft] = useState('');

  const listRef = useRef<HTMLDivElement | null>(null);
  const stickToBottomRef = useRef(true);

  const handleScroll = () => {
    const el = listRef.current;
    if (!el) return;
    stickToBottomRef.current = el.scrollHeight - el.scrollTop - el.clientHeight < 80;
  };

  useEffect(() => {
    const el = listRef.current;
    if (el && stickToBottomRef.current) el.scrollTop = el.scrollHeight;
  }, [chat.messages.length]);

  const overLimit = draft.length > MAX_MESSAGE_LENGTH;
  const canSend =
    !chat.readOnly &&
    chat.status === 'connected' &&
    !chat.sending &&
    draft.trim().length > 0 &&
    !overLimit;

  const handleSend = async () => {
    if (!canSend) return;
    const text = draft;
    setDraft('');
    const ok = await chat.send(text);
    if (!ok) setDraft(text);
  };

  const sendErrorText =
    chat.sendError === 'tooLong'
      ? t('consultation.chat.tooLong', { max: MAX_MESSAGE_LENGTH })
      : chat.sendError === 'rateLimited'
        ? t('consultation.chat.rateLimited')
        : chat.sendError === 'readOnly'
          ? t('consultation.chat.readOnlyNote')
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
            gap: 1,
            p: 1.5,
            border: 1,
            borderColor: 'divider',
            borderRadius: '12px',
            bgcolor: 'background.default',
          }}
        >
          {chat.canLoadOlder && (
            <Box sx={{ textAlign: 'center' }}>
              <Button size="small" disabled={chat.loadingOlder} onClick={chat.loadOlder}>
                {t('consultation.chat.loadOlder')}
              </Button>
            </Box>
          )}
          {chat.olderError && <Alert severity="error">{chat.olderError}</Alert>}
          {chat.messages.length === 0 ? (
            <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 1, py: 3, color: 'text.secondary' }}>
              <ChatBubbleOutlineOutlined sx={{ fontSize: 36, color: 'primary.light' }} />
              <Typography variant="body2" align="center">
                {t('consultation.chat.noMessages')}
              </Typography>
            </Box>
          ) : (
            chat.messages.map((m) => (
              <ChatMessageBubble key={m.id} message={m} mine={m.senderUserId === myUserId} />
            ))
          )}
        </Box>
      )}

      {chat.readOnly && (
        <Alert severity="info">{t('consultation.chat.readOnlyNote')}</Alert>
      )}

      {/* The composer row centers the send button against the input box:
          `flex-end` dropped it to the bottom of the row (below the input,
          level with the char-count helper) so it read as a broken,
          detached button. `center` keeps it glued to the input — but only
          once the counter left the field's `helperText`: that renders
          BELOW the input inside the field's height, so the row was
          input-box + helper line tall and even `center` put the button
          ~10px below the input's true center. The counter is now its own
          caption line below the row and the field has no helper text, so
          the row is exactly one input tall and the button centers on it. */}
      <Stack direction="row" sx={{ gap: 1, alignItems: 'center' }}>
        <TextField
          fullWidth
          multiline
          maxRows={4}
          label={t('consultation.chat.typeMessage')}
          value={draft}
          disabled={chat.readOnly}
          error={overLimit}
          onChange={(e) => setDraft(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && !e.shiftKey) {
              e.preventDefault();
              void handleSend();
            }
          }}
        />
        <Button
          variant="contained"
          disabled={!canSend}
          onClick={() => void handleSend()}
          // MUI's Send icon points right; in RTL it must point left,
          // like WhatsApp's send button — otherwise it reads as "back"
          // and the button looks broken. Inline `style` (not `sx`):
          // the RTL Emotion cache runs every `sx` rule through
          // stylis-plugin-rtl, so a flip written there is fragile; an
          // inline style reaches the <svg> untouched. `direction` (not
          // the language code) decides the arrow: RTL sends left.
          endIcon={
            <SendIcon
              style={direction === 'rtl' ? { transform: 'scaleX(-1)' } : undefined}
            />
          }
          sx={{
            flexShrink: 0,
            // Enabled: unmistakably solid teal with theme-contrast text.
            bgcolor: 'primary.main',
            color: 'primary.contrastText',
            '&:hover': { bgcolor: 'primary.dark' },
            // Disabled (empty draft / not connected / read-only) must
            // stay readable: MUI's default disabled contained button is
            // grey text on grey — in the screenshot it reads as a dead,
            // broken button. It stays visibly disabled, but with real
            // contrast and a hairline border so it never looks washed out.
            '&.Mui-disabled': {
              bgcolor: 'action.disabledBackground',
              color: 'text.secondary',
              border: '1px solid',
              borderColor: 'divider',
            },
          }}
        >
          {t('consultation.chat.send')}
        </Button>
      </Stack>
      {/* Char counter — its own caption below the composer row (see the
          comment above the row). Over the limit it shows the error text
          in error color; the field keeps `error={overLimit}` so its
          border still goes red. */}
      <Typography
        variant="caption"
        color={overLimit ? 'error' : 'text.secondary'}
        sx={{ textAlign: 'right' }}
      >
        {overLimit
          ? t('consultation.chat.tooLong', { max: MAX_MESSAGE_LENGTH })
          : t('consultation.chat.charCount', { count: draft.length, max: MAX_MESSAGE_LENGTH })}
      </Typography>
      {sendErrorText && <Alert severity="error">{sendErrorText}</Alert>}
    </Stack>
  );
}

function ChatMessageBubble({ message, mine }: { message: ChatMessageResponse; mine: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);

  const senderLabel = mine
    ? t('consultation.chat.you')
    : message.senderRole === 'Pharmacist'
      ? t('consultation.chat.senderPharmacist')
      : message.senderRole === 'Patient'
        ? t('consultation.chat.senderPatient')
        : message.senderRole === 'System'
          ? t('consultation.chat.senderSystem')
          : (message.senderRole ?? '—');

  // System notices are centered, un-bubbled.
  if (message.senderRole === 'System') {
    return (
      <Typography variant="body2" color="text.secondary" align="center" sx={{ py: 0.5 }}>
        {message.messageContent ?? '—'}
      </Typography>
    );
  }

  return (
    <Box sx={{ display: 'flex', flexDirection: 'column', alignItems: mine ? 'flex-end' : 'flex-start' }}>
      <Typography variant="caption" color="text.secondary" sx={{ mb: 0.25 }}>
        {senderLabel} · {formatDateTime(message.sentAtUtc, language)}
      </Typography>
      <Paper
        elevation={0}
        sx={{
          px: 1.75,
          py: 1.25,
          maxWidth: '75%',
          borderRadius: '14px',
          // Own messages: solid teal. Others: paper card on the chat
          // background, with a hairline border.
          bgcolor: mine ? 'primary.main' : 'background.paper',
          color: mine ? 'primary.contrastText' : 'text.primary',
          border: mine ? 0 : 1,
          borderColor: 'divider',
        }}
      >
        <Typography
          variant="body2"
          component="div"
          dir="auto"
          sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}
        >
          {message.messageContent ?? '—'}
        </Typography>
      </Paper>
    </Box>
  );
}
