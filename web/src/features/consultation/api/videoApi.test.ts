import { describe, expect, it, vi, beforeEach } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  getJitsiDomain,
  videoApi,
  videoSessionUsable,
} from './videoApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('videoApi', () => {
  it('startVideo POSTs with no body and returns the pharmacist token response', async () => {
    const response = {
      videoSessionId: 'vs1',
      consultationId: 'c1',
      provider: 'Jitsi',
      serverUrl: 'https://meet.example.com',
      roomName: 'room-1',
      joinUrl: 'https://meet.example.com/room-1',
      token: 'jwt-token',
      status: 'Active',
      startedAtUtc: '2026-11-30T12:00:00Z',
      expiresAtUtc: '2026-11-30T12:15:00Z',
    };
    mockApiFetch.mockResolvedValue(response);
    await expect(videoApi.startVideo('c1')).resolves.toEqual(response);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/start-video', {
      method: 'POST',
      idempotencyKey: false,
    });
  });

  it('getVideoToken POSTs with no body', async () => {
    mockApiFetch.mockResolvedValue({ token: 'rejoin-jwt' });
    await videoApi.getVideoToken('c1');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/join-video', {
      method: 'POST',
      idempotencyKey: false,
    });
  });

  it('endVideo POSTs with no body', async () => {
    mockApiFetch.mockResolvedValue({ consultationId: 'c1', status: 'ActiveChat' });
    await videoApi.endVideo('c1');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/end-video', {
      method: 'POST',
    });
  });
});

describe('getJitsiDomain', () => {
  it('returns the host of an https serverUrl (port included when present)', () => {
    expect(getJitsiDomain('https://meet.example.com:8443')).toBe('meet.example.com:8443');
    expect(getJitsiDomain('http://localhost:3000')).toBe('localhost:3000');
  });

  it('throws instead of falling back to any public server', () => {
    expect(() => getJitsiDomain(null)).toThrow('no Jitsi server URL');
    expect(() => getJitsiDomain('')).toThrow('no Jitsi server URL');
    expect(() => getJitsiDomain('ftp://meet.example.com')).toThrow('unsupported Jitsi server URL');
    expect(() => getJitsiDomain('meet.jit.si')).toThrow();
  });
});

describe('videoSessionUsable', () => {
  it('is usable only with a token and a future expiry', () => {
    const future = new Date(Date.now() + 600_000).toISOString();
    const past = new Date(Date.now() - 1000).toISOString();
    expect(videoSessionUsable('jwt', future)).toBe(true);
    expect(videoSessionUsable(null, future)).toBe(false);
    expect(videoSessionUsable('', future)).toBe(false);
    expect(videoSessionUsable('jwt', past)).toBe(false);
    expect(videoSessionUsable('jwt', null)).toBe(false);
    expect(videoSessionUsable('jwt', 'not-a-date')).toBe(false);
  });
});
