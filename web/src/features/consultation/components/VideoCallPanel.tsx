import { useEffect, useRef, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Stack,
  Tooltip,
  Typography,
  useMediaQuery,
} from '@mui/material';
import { useTheme } from '@mui/material/styles';
import VideocamOutlined from '@mui/icons-material/VideocamOutlined';
import CallEnd from '@mui/icons-material/CallEnd';
import Close from '@mui/icons-material/Close';
import { useTranslation } from 'react-i18next';
import { SectionCard } from './detailUi';
import { ApiError } from '@/shared/api/errors';
import { useUiStore } from '@/app/store/uiStore';
import { isConsultantRole } from '@/features/access-control/policy';
import {
  getJitsiDomain,
  videoSessionUsable,
  type StartVideoResponse,
  type VideoTokenResponse,
} from '../api/videoApi';
import { useEndVideo, useStartVideo, useVideoToken } from '../hooks/useConsultations';
import { useVideoCallSignal } from '../hooks/useVideoCallSignal';
import { JitsiMeetingFrame } from './JitsiMeetingFrame';

interface VideoCallPanelProps {
  consultationId: string;
  chatRoomId: string | null;
  status: string | null;
  /** Pharmacist with `consultation.case.manage` (the detail page computes it). */
  canManage: boolean;
  role: string | null;
  /**
   * `'card'` (default) renders the panel as its own titled card, as in
   * Step 7. `'inline'` renders only the action buttons row (plus error
   * alerts) with no card, no title, and no status alerts — the
   * consultation detail page drops that block into the chat card's
   * header, next to the "المحادثة" title, so the video button is part
   * of the chat bar instead of floating above the page. All logic
   * (mutations, meeting dialog, minimize/return, SignalR close) is
   * identical in both variants.
   */
  variant?: 'card' | 'inline';
}

interface OpenMeeting {
  domain: string;
  roomName: string;
  jwt: string;
  /** Forces the frame to remount when a new session opens. */
  seq: number;
}

/**
 * Video calls on the detail page (Step 7) — contract §3.5/§6.4.
 * STAFF-ONLY console: only the pharmacist uses this panel.
 *
 * - The PHARMACIST starts a call from `ActiveChat` or `Confirmed`
 *   (`start-video`) and
 *   gets their token straight from that response.
 * - The pharmacist (re)joins an `InVideoCall` consultation via
 *   `video-token` — e.g. after reloading the page mid-call.
 * - The PATIENT joins from the Flutter mobile app: the `IncomingVideoCall`
 *   event is for the patient only, and this console deliberately shows
 *   no incoming-call notice and no patient join button for it.
 * - The pharmacist ends the call (`end-video`); the consultation returns
 *   to `ActiveChat` and everyone in the room gets `VideoCallEnded`, which
 *   closes an open frame. Leaving the Jitsi meeting from inside Jitsi
 *   ends the call for the pharmacist.
 * - The frame is fed ONLY with `serverUrl` / `roomName` / `token` from
 *   the API — the domain is parsed out of `serverUrl`, never hardcoded.
 *   A token response with no token or a past expiry shows an error
 *   instead of opening a dead room.
 */
export function VideoCallPanel({ consultationId, chatRoomId, status, canManage, role, variant = 'card' }: VideoCallPanelProps) {
  const { t } = useTranslation();
  const theme = useTheme();
  const isPhone = useMediaQuery(theme.breakpoints.down('sm'));
  const language = useUiStore((s) => s.language);
  const signal = useVideoCallSignal(chatRoomId);
  const [meeting, setMeeting] = useState<OpenMeeting | null>(null);
  const [minimized, setMinimized] = useState(false);
  const [joinError, setJoinError] = useState<string | null>(null);
  const seqRef = useRef(0);
  const endingRef = useRef(false);

  const openMeeting = (res: StartVideoResponse | VideoTokenResponse) => {
    try {
      const domain = getJitsiDomain(res.serverUrl);
      const token = res.token;
      if (!res.roomName || !token || !videoSessionUsable(token, res.tokenExpiresAtUtc)) {
        setJoinError(t('consultation.video.sessionExpired'));
        return;
      }
      setJoinError(null);
      seqRef.current += 1;
      setMeeting({ domain, roomName: res.roomName, jwt: token, seq: seqRef.current });
    } catch {
      setJoinError(t('consultation.video.sessionFailed'));
    }
  };

  const start = useStartVideo({ onSuccess: (res) => openMeeting(res) });
  const token = useVideoToken({
    onSuccess: (res) => {
      openMeeting(res);
    },
  });
  const end = useEndVideo({ onSuccess: () => setMeeting(null) });

  // The pharmacist leaving (hang-up inside Jitsi, or the End button)
  // ends the call server-side.
  // The ref dedupes the near-simultaneous leave paths (Jitsi's
  // videoConferenceLeft + the dialog's buttons) — it resets once the
  // end request settles. Closing the dialog (Escape/backdrop/X) only
  // MINIMIZES it — the frame stays mounted (keepMounted) so the call
  // keeps running while the user reads the chat.
  const leaveCall = () => {
    setMeeting(null);
    setMinimized(false);
    if (isConsultantRole(role) && canManage && !endingRef.current) {
      endingRef.current = true;
      end.mutate({ id: consultationId });
    }
  };
  useEffect(() => {
    if (!end.isPending) endingRef.current = false;
  }, [end.isPending]);

  // The other side ended the call — close an open frame.
  const endedCount = signal.endedCount;
  const lastEndedRef = useRef(0);
  useEffect(() => {
    if (endedCount > lastEndedRef.current) {
      lastEndedRef.current = endedCount;
      setMeeting(null);
      setMinimized(false);
    }
  }, [endedCount]);

  const canStart =
    isConsultantRole(role) && canManage && (status === 'ActiveChat' || status === 'Confirmed');
  // Rejoin only: the pharmacist re-entering an InVideoCall (e.g. after a
  // reload). The patient joins from Flutter — never from this panel.
  const canJoin = isConsultantRole(role) && canManage && status === 'InVideoCall';
  const canEnd = isConsultantRole(role) && canManage && status === 'InVideoCall';
  const joining = start.isPending || token.isPending;

  const tokenErrorText = token.error
    ? token.error instanceof ApiError && token.error.status === 409
      ? t('consultation.video.tokenFailed')
      : token.error.message
    : null;

  if (!canStart && !canJoin && !meeting) return null;

  // The action buttons alone (no alerts): the `inline` variant drops
  // this row into the chat card header. The info alerts below
  // (callActive / callLive) are redundant there — the buttons and the
  // open/minimized dialog already show the call state — but the error
  // alerts stay, so a failed start/join is never silent.
  const actionButtons = (
    <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', alignItems: 'center' }}>
      {canStart && (
        <Button
          variant="contained"
          startIcon={<VideocamOutlined />}
          disabled={joining}
          onClick={() => start.mutate(consultationId)}
        >
          {start.isPending ? t('consultation.video.starting') : t('consultation.video.start')}
        </Button>
      )}
      {canJoin && !meeting && (
        <Button
          variant="contained"
          startIcon={<VideocamOutlined />}
          disabled={joining}
          onClick={() => token.mutate(consultationId)}
        >
          {token.isPending ? t('consultation.video.joining') : t('consultation.video.join')}
        </Button>
      )}
      {canEnd && !meeting && (
        <Button
          variant="outlined"
          color="error"
          startIcon={<CallEnd />}
          disabled={end.isPending}
          onClick={leaveCall}
        >
          {end.isPending ? t('consultation.video.ending') : t('consultation.video.end')}
        </Button>
      )}
      {meeting && minimized && (
        <Button variant="outlined" onClick={() => setMinimized(false)}>
          {t('consultation.video.returnToCall')}
        </Button>
      )}
    </Stack>
  );

  const errorAlerts = (
    <>
      {joinError && (
        <Alert severity="error" role="alert">
          {joinError}
        </Alert>
      )}
      {tokenErrorText && (
        <Alert severity="error" role="alert">
          {tokenErrorText}
        </Alert>
      )}
    </>
  );

  const controls = (
    <Stack sx={{ gap: 1.5 }}>
      {meeting && (
        <Alert severity="success">{t('consultation.video.callActive')}</Alert>
      )}
      {!meeting && status === 'InVideoCall' && (
        <Alert severity="info">{t('consultation.video.callLive')}</Alert>
      )}

      {actionButtons}
      {errorAlerts}
    </Stack>
  );

  return (
    <>
      {variant === 'card' ? (
        <Box sx={{ mb: 2.5 }}>
          <SectionCard title={t('consultation.video.title')}>{controls}</SectionCard>
        </Box>
      ) : (
        <>
          {actionButtons}
          {errorAlerts}
        </>
      )}

      <Dialog
        open={meeting !== null && !minimized}
        onClose={() => setMinimized(true)}
        fullWidth
        maxWidth="md"
        // Phones: the call takes the whole screen instead of a boxed dialog.
        fullScreen={isPhone}
        keepMounted
        aria-labelledby="video-call-title"
      >
        <DialogTitle
          id="video-call-title"
          sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 1 }}
        >
          <Typography component="span" sx={{ fontSize: 16, fontWeight: 600 }}>
            {t('consultation.video.title')}
          </Typography>
          <Tooltip title={t('consultation.video.minimize')}>
            <IconButton onClick={() => setMinimized(true)} aria-label={t('consultation.video.minimize')}>
              <Close aria-hidden />
            </IconButton>
          </Tooltip>
        </DialogTitle>
        <DialogContent dividers sx={{ px: { xs: 1, sm: 3 } }}>
          {meeting && (
            <JitsiMeetingFrame
              key={`${meeting.roomName}-${meeting.seq}`}
              domain={meeting.domain}
              roomName={meeting.roomName}
              jwt={meeting.jwt}
              language={language}
              onReadyToClose={leaveCall}
            />
          )}
        </DialogContent>
        <DialogActions sx={{ px: { xs: 2, sm: 3 }, pb: 2 }}>
          <Button
            fullWidth={isPhone}
            variant="contained"
            color="error"
            startIcon={<CallEnd />}
            disabled={end.isPending}
            onClick={leaveCall}
          >
            {end.isPending ? t('consultation.video.ending') : t('consultation.video.end')}
          </Button>
        </DialogActions>
      </Dialog>
    </>
  );
}
