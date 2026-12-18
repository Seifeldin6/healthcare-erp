import { useEffect, type ReactNode } from 'react';
import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { I18nextProvider } from 'react-i18next';
import i18n from '@/shared/i18n';
import { JitsiMeetingFrame } from './JitsiMeetingFrame';

/**
 * Fake Jitsi SDK: renders a div, calls `onApiReady` with a controllable
 * fake api (unless `autoReady` is off), and lets the test fire the api
 * events. The real SDK would load an external script in the browser —
 * that never happens in jsdom, so the frame is driven through this fake.
 */
const jitsiFake = vi.hoisted(() => {
  const handlers = new Map<string, Array<() => void>>();
  const api = {
    on: vi.fn((event: string, handler: () => void) => {
      const list = handlers.get(event) ?? [];
      list.push(handler);
      handlers.set(event, list);
    }),
    dispose: vi.fn(),
    getNumberOfParticipants: vi.fn(() => 1),
  };
  return {
    api,
    autoReady: true,
    lastProps: null as null | { configOverwrite?: { useStunTurn?: boolean } },
    fire: (event: string) => {
      for (const h of handlers.get(event) ?? []) h();
    },
    reset: () => {
      handlers.clear();
      vi.clearAllMocks();
    },
  };
});

vi.mock('@jitsi/react-sdk', () => ({
  JitsiMeeting: (props: {
    onApiReady?: (api: unknown) => void;
    spinner?: () => ReactNode;
    configOverwrite?: { useStunTurn?: boolean };
  }) => {
    jitsiFake.lastProps = props;
    const { onApiReady, spinner } = props;
    useEffect(() => {
      if (jitsiFake.autoReady) onApiReady?.(jitsiFake.api);
      // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);
    return <div data-testid="jitsi-meeting">{spinner?.()}</div>;
  },
}));

function renderFrame(props: { domain?: string; roomName?: string; jwt?: string } = {}) {
  const onReadyToClose = vi.fn();
  const onJoined = vi.fn();
  const utils = render(
    <I18nextProvider i18n={i18n}>
      <JitsiMeetingFrame
        domain={props.domain ?? 'meet.example.com'}
        roomName={props.roomName ?? 'room-1'}
        jwt={props.jwt ?? 'jwt-token'}
        language="ar"
        onJoined={onJoined}
        onReadyToClose={onReadyToClose}
      />
    </I18nextProvider>,
  );
  return { ...utils, onReadyToClose, onJoined };
}

beforeEach(() => {
  vi.useRealTimers();
  jitsiFake.autoReady = true;
  jitsiFake.reset();
});

afterEach(() => {
  vi.useRealTimers();
});

describe('JitsiMeetingFrame', () => {
  it('renders the meeting and moves to ready once the API is ready', () => {
    renderFrame();
    expect(screen.getByTestId('jitsi-meeting')).toBeTruthy();
    expect(screen.getByText('الفيديو جاهز — في انتظار الانضمام.')).toBeTruthy();
  });

  it('does not ask Prosody for STUN/TURN credentials (local stack has no TURN server)', () => {
    renderFrame();
    expect(jitsiFake.lastProps?.configOverwrite?.useStunTurn).toBe(false);
  });

  it('joining the conference shows the joined state and calls onJoined', () => {
    const { onJoined } = renderFrame();
    act(() => {
      jitsiFake.fire('videoConferenceJoined');
    });
    expect(screen.getByText('أنت في المكالمة.')).toBeTruthy();
    expect(onJoined).toHaveBeenCalledTimes(1);
  });

  it('leaving the conference from inside Jitsi calls onReadyToClose', () => {
    const { onReadyToClose } = renderFrame();
    act(() => {
      jitsiFake.fire('videoConferenceLeft');
    });
    expect(onReadyToClose).toHaveBeenCalledTimes(1);
  });

  it('a camera error shows the media error', () => {
    renderFrame();
    act(() => {
      jitsiFake.fire('cameraError');
    });
    expect(
      screen.getByText('تعذّر الوصول للكاميرا أو الميكروفون — اسمح بالوصول من إعدادات المتصفح.'),
    ).toBeTruthy();
  });

  it('shows the load error when the API never becomes ready within 30s', () => {
    vi.useFakeTimers();
    jitsiFake.autoReady = false;
    renderFrame();
    expect(screen.queryByRole('alert')).toBeNull();
    act(() => {
      vi.advanceTimersByTime(30_000);
    });
    expect(screen.getByText('تعذّر تحميل الفيديو — تأكد من الاتصال وحاول مرة أخرى.')).toBeTruthy();
  });

  it('disposes the Jitsi API on unmount', () => {
    const { unmount } = renderFrame();
    unmount();
    expect(jitsiFake.api.dispose).toHaveBeenCalledTimes(1);
  });

  it('a second participant joining shows the unverified-participant note', () => {
    jitsiFake.api.getNumberOfParticipants.mockReturnValue(2);
    renderFrame();
    act(() => {
      jitsiFake.fire('participantJoined');
    });
    expect(screen.getByText(/طرف آخر انضم للمكالمة/)).toBeTruthy();
  });
});
