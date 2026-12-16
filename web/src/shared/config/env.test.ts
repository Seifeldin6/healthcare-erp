import { afterEach, describe, expect, it, vi } from 'vitest';

afterEach(() => {
  vi.unstubAllEnvs();
  vi.resetModules();
});

const loadEnv = async () => (await import('./env')).env;

describe('env.jitsiUseStunTurn', () => {
  it('is off in dev when not set (local Jitsi stack has no TURN server)', async () => {
    vi.stubEnv('DEV', true);
    vi.stubEnv('VITE_JITSI_USE_STUN_TURN', '');
    expect((await loadEnv()).jitsiUseStunTurn).toBe(false);
  });

  it('is on in a production build when not set', async () => {
    vi.stubEnv('DEV', false);
    vi.stubEnv('VITE_JITSI_USE_STUN_TURN', '');
    expect((await loadEnv()).jitsiUseStunTurn).toBe(true);
  });

  it('an explicit value always wins', async () => {
    vi.stubEnv('DEV', true);
    vi.stubEnv('VITE_JITSI_USE_STUN_TURN', 'true');
    expect((await loadEnv()).jitsiUseStunTurn).toBe(true);

    vi.resetModules();
    vi.stubEnv('DEV', false);
    vi.stubEnv('VITE_JITSI_USE_STUN_TURN', 'False');
    expect((await loadEnv()).jitsiUseStunTurn).toBe(false);
  });
});
