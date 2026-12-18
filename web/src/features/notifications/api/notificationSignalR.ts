import { HubConnectionBuilder, LogLevel, type HubConnection } from '@microsoft/signalr';
import { useAuthStore } from '@/app/store/authStore';
import { env } from '@/shared/config/env';
import type { NotificationResponse } from './notificationsApi';

/**
 * Live half of notifications — a singleton service, ONE connection for
 * the whole console session (contrast with the consultation chat, which
 * keeps one connection per room).
 *
 * - Hub: `/hubs/notifications` (the `/hubs` proxy in vite.config.ts,
 *   with `ws: true`, forwards it to the backend in dev; when
 *   `VITE_SIGNALR_HUB_URL` is set, its origin is reused — the value
 *   names the consultation hub, so only the origin is taken). The token
 *   goes as `?access_token=` via `accessTokenFactory` — never as an
 *   Authorization header.
 * - The server auto-joins the connection to the per-user group
 *   `user:{userId}` on connect (`NotificationHub.OnConnectedAsync`) —
 *   there is no JoinRoom call to make, and no room to leave.
 * - Server event: `ReceiveNotification` with a `NotificationResponse`.
 *   The service carries NO list state: listeners refetch through React
 *   Query (the page + the bell badge), so a live event can never
 *   desync the list, and a reconnect replays nothing.
 * - Lifecycle: `subscribe()` starts the connection on first use;
 *   `stop()` disconnects (AppShell calls it when the shell unmounts —
 *   i.e. on logout). A start failure is reported through the
 *   `connection` event, never thrown from `subscribe`.
 */

export type NotificationConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'failed' | 'disconnected';

export type NotificationEvent =
  | { type: 'notification'; notification: NotificationResponse }
  | { type: 'connection'; status: NotificationConnectionStatus; error?: string };

function hubUrl(): string {
  // The consultation hub URL (when configured) names the same backend
  // origin — only the origin is reused, the path is always this hub's.
  if (env.signalRHubUrl) return `${new URL(env.signalRHubUrl).origin}/hubs/notifications`;
  const apiUrl = new URL(env.apiBaseUrl, window.location.origin);
  return `${apiUrl.origin}/hubs/notifications`;
}

class NotificationSignalRService {
  private connection: HubConnection | null = null;
  private readonly listeners = new Set<(event: NotificationEvent) => void>();
  private startPromise: Promise<void> | null = null;
  private disposed = false;

  private emit(event: NotificationEvent) {
    for (const listener of this.listeners) listener(event);
  }

  private createConnection(): HubConnection {
    const connection = new HubConnectionBuilder()
      .withUrl(hubUrl(), {
        accessTokenFactory: () => useAuthStore.getState().accessToken ?? '',
      })
      .withAutomaticReconnect()
      .configureLogging(LogLevel.Warning)
      .build();

    connection.on('ReceiveNotification', (dto: NotificationResponse) => {
      this.emit({ type: 'notification', notification: dto });
    });
    connection.onreconnecting((error) => {
      this.emit({ type: 'connection', status: 'reconnecting', error: error?.message });
    });
    connection.onreconnected(() => {
      // The server re-joins the per-user group on the new connection
      // itself (OnConnectedAsync) — nothing to re-join here.
      this.emit({ type: 'connection', status: 'connected' });
    });
    connection.onclose((error) => {
      this.emit({
        type: 'connection',
        status: this.disposed ? 'disconnected' : 'failed',
        error: error?.message,
      });
    });

    return connection;
  }

  /** Idempotent start — concurrent callers share the one attempt. */
  start(): Promise<void> {
    if (this.connection) return this.startPromise ?? Promise.resolve();
    this.disposed = false;
    this.connection = this.createConnection();
    this.emit({ type: 'connection', status: 'connecting' });
    this.startPromise = this.connection
      .start()
      .then(() => this.emit({ type: 'connection', status: 'connected' }))
      .catch((error: unknown) => {
        this.emit({
          type: 'connection',
          status: 'failed',
          error: error instanceof Error ? error.message : 'SignalR connection failed.',
        });
        throw error;
      });
    return this.startPromise;
  }

  /**
   * Subscribe to live notifications. Starts the connection on first
   * subscribe; the connection stays up while at least one listener is
   * subscribed, and stops when the last one leaves.
   */
  subscribe(listener: (event: NotificationEvent) => void): () => void {
    this.listeners.add(listener);
    void this.start().catch((error: unknown) => {
      console.error('Unable to connect to the notifications SignalR hub.', error);
    });

    return () => {
      this.listeners.delete(listener);
      if (this.listeners.size === 0) void this.stop();
    };
  }

  async stop(): Promise<void> {
    const connection = this.connection;
    this.connection = null;
    this.startPromise = null;
    this.disposed = true;
    if (!connection) return;
    try {
      await connection.stop();
    } catch (error) {
      console.error('Unable to stop the notifications SignalR connection cleanly.', error);
    }
  }
}

export const notificationSignalR = new NotificationSignalRService();
