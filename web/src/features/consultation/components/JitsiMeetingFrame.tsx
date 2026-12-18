import { useCallback, useEffect, useRef, useState, type ComponentProps } from 'react';
import { Alert, Box, CircularProgress, Stack, Typography } from '@mui/material';
import { tokens } from '@/shared/theme/theme';
import { JitsiMeeting } from '@jitsi/react-sdk';
import { useTranslation } from 'react-i18next';
import { env } from '@/shared/config/env';

type JitsiApi = Parameters<NonNullable<ComponentProps<typeof JitsiMeeting>['onApiReady']>>[0];
type MeetingError = 'load' | 'meeting' | 'media';

/** Phone: viewport minus the full-screen dialog's title, actions and status line. */
const FRAME_HEIGHT = { xs: 'calc(100dvh - 230px)', sm: 'min(65vh, 620px)' };
const FRAME_MIN_HEIGHT = { xs: 320, sm: 420 };

interface JitsiMeetingFrameProps {
  /** Bare host parsed out of the backend's serverUrl — never hardcoded. */
  domain: string;
  roomName: string;
  /** The caller's own Jitsi JWT from start-video / video-token. */
  jwt?: string;
  language: string;
  onJoined?: () => void;
  /** The user left the meeting from inside Jitsi (hang-up / close). */
  onReadyToClose: () => void;
}

/**
 * The Jitsi meeting iframe — adapted from the old project's
 * `JitsiMeetingFrame` (same SDK, same event wiring; the old file was
 * read as reference only — no mock/demo mode exists in v2).
 *
 * - The domain / room / token all come from the backend's video
 *   responses; nothing here knows a Jitsi server of its own.
 * - `prejoinConfig` stays enabled so the user picks camera/mic before
 *   joining; audio and video start muted.
 * - `useStunTurn` comes from `env.jitsiUseStunTurn` (see the inline
 *   comment at the flag): off for the local stack, which has no TURN
 *   server, and on for a public deployment.
 * - The iframe is disposed on unmount, and a 30s load timeout shows a
 *   "load" error instead of spinning forever.
 * - The frame never calls the backend itself — starting / ending the
 *   session is the panel's job (start-video / end-video).
 */
export function JitsiMeetingFrame({
  domain,
  roomName,
  jwt,
  language,
  onJoined,
  onReadyToClose,
}: JitsiMeetingFrameProps) {
  const { t } = useTranslation();
  const [phase, setPhase] = useState<'loading' | 'ready' | 'joined'>('loading');
  const [peerPresent, setPeerPresent] = useState(false);
  const [error, setError] = useState<MeetingError | null>(null);
  const apiRef = useRef<JitsiApi | null>(null);
  const loadTimeoutRef = useRef<number | null>(null);
  const closeRef = useRef(onReadyToClose);
  const joinedRef = useRef(onJoined);

  useEffect(() => {
    closeRef.current = onReadyToClose;
  }, [onReadyToClose]);

  useEffect(() => {
    joinedRef.current = onJoined;
  }, [onJoined]);

  useEffect(() => {
    loadTimeoutRef.current = window.setTimeout(() => setError('load'), 30_000);
    return () => {
      if (loadTimeoutRef.current !== null) window.clearTimeout(loadTimeoutRef.current);
      apiRef.current?.dispose();
      apiRef.current = null;
    };
  }, []);

  const onApiReady = useCallback((api: JitsiApi) => {
    if (loadTimeoutRef.current !== null) window.clearTimeout(loadTimeoutRef.current);
    loadTimeoutRef.current = null;
    apiRef.current = api;
    setError(null);
    setPhase('ready');

    api.on('videoConferenceJoined', () => {
      setPhase('joined');
      joinedRef.current?.();
    });
    api.on('participantJoined', () => setPeerPresent(true));
    api.on('participantLeft', () => setPeerPresent(api.getNumberOfParticipants() > 1));
    api.on('cameraError', () => setError('media'));
    api.on('micError', () => setError('media'));
    api.on('errorOccurred', () => setError('meeting'));
    api.on('videoConferenceLeft', () => closeRef.current());
  }, []);

  const onIFrameReady = useCallback((container: HTMLDivElement) => {
    const iframe = container.querySelector('iframe');
    iframe?.setAttribute('allow', 'camera; microphone; fullscreen; display-capture');
    if (iframe) {
      iframe.style.width = '100%';
      iframe.style.border = '0';
    }
  }, []);

  return (
    <Stack sx={{ gap: 1.5 }}>
      <Box
        sx={{
          border: '1px solid',
          borderColor: 'surface.frame',
          borderRadius: tokens.radius,
          minHeight: FRAME_MIN_HEIGHT,
          overflow: 'hidden',
          position: 'relative',
          // Height lives here (not inline on the iframe) so it can follow
          // the breakpoint: on a phone the dialog is full-screen and the
          // call takes the whole viewport minus the title/actions bars.
          '& iframe': { display: 'block', height: FRAME_HEIGHT, minHeight: FRAME_MIN_HEIGHT },
        }}
      >
        <JitsiMeeting
          domain={domain}
          roomName={roomName}
          jwt={jwt}
          lang={language}
          configOverwrite={{
            prejoinConfig: { enabled: true },
            startWithAudioMuted: true,
            startWithVideoMuted: true,
            disableDeepLinking: true,
            // The local self-hosted stack has no TURN server, so the client
            // must NOT ask Prosody for STUN/TURN credentials (XEP-0215): with
            // true, Prosody answers service-unavailable and the join dies at
            // that step (observed 2026-12-03). On localhost host candidates
            // are enough. A public deployment has a real TURN server + Prosody
            // external_services and needs true — so this comes from env
            // (VITE_JITSI_USE_STUN_TURN; default off in dev, on in builds)
            // instead of being hard-coded off for production too.
            useStunTurn: env.jitsiUseStunTurn,
          }}
          getIFrameRef={onIFrameReady}
          onApiReady={onApiReady}
          onReadyToClose={() => closeRef.current()}
          spinner={() => (
            <Box sx={{ minHeight: FRAME_MIN_HEIGHT, display: 'grid', placeItems: 'center' }}>
              <CircularProgress aria-label={t('consultation.video.jitsi.loading')} />
            </Box>
          )}
        />
      </Box>

      <Typography variant="body2" role="status" aria-live="polite">
        {phase === 'joined'
          ? t('consultation.video.jitsi.joined')
          : t(`consultation.video.jitsi.${phase}`)}
      </Typography>
      {peerPresent && (
        <Alert severity="info">{t('consultation.video.jitsi.unverifiedParticipant')}</Alert>
      )}
      {error && (
        <Alert severity="error" role="alert">
          {t(`consultation.video.jitsi.errors.${error}`)}
        </Alert>
      )}
    </Stack>
  );
}
