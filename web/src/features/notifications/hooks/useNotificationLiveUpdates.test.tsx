import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import type { NotificationResponse } from '../api/notificationsApi';
import { notificationSignalR, type NotificationEvent } from '../api/notificationSignalR';
import { useNotificationLiveUpdates } from './useNotificationLiveUpdates';
import { useNotifications } from './useNotifications';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

vi.mock('../api/notificationSignalR', () => ({
  notificationSignalR: { subscribe: vi.fn(() => () => undefined) },
}));

const mockApiFetch = vi.mocked(apiFetch);
const mockSubscribe = vi.mocked(notificationSignalR.subscribe);

function notification(overrides: Partial<NotificationResponse> = {}): NotificationResponse {
  return {
    id: 'n1',
    recipientUserId: 'u1',
    type: 'ConsultationConfirmed',
    title: 'Consultation confirmed',
    message: 'Your consultation was confirmed.',
    metadataJson: null,
    isRead: false,
    readAtUtc: null,
    createdAtUtc: '2026-12-09T08:00:00Z',
    ...overrides,
  };
}

/**
 * The live flow, end to end at the hook level: the page's list query is
 * rendered, the hub delivers a `ReceiveNotification`, the hook
 * invalidates the queries, the list refetches — and the new item shows.
 */
function Probe() {
  useNotificationLiveUpdates();
  const list = useNotifications({});
  return (
    <div>
      {(list.data?.items ?? []).map((n) => (
        <div key={n.id}>{n.title}</div>
      ))}
    </div>
  );
}

describe('useNotificationLiveUpdates', () => {
  it('refetches the list when a live notification arrives', async () => {
    const first = [notification({ id: 'n1' })];
    const second = [
      notification({ id: 'n1' }),
      notification({ id: 'n2', title: 'Payment confirmed', type: 'PaymentConfirmed' }),
    ];
    let calls = 0;
    mockApiFetch.mockImplementation(async () => {
      calls += 1;
      return {
        items: calls === 1 ? first : second,
        pageNumber: 1,
        pageSize: 20,
        totalPages: 1,
        totalCount: calls === 1 ? 1 : 2,
      };
    });

    renderWithProviders(<Probe />);
    expect(await screen.findByText('Consultation confirmed')).toBeTruthy();
    expect(screen.queryByText('Payment confirmed')).toBeNull();

    // The hub delivers a notification for the second item.
    expect(mockSubscribe).toHaveBeenCalledTimes(1);
    const listener = mockSubscribe.mock.calls[0]![0]!;
    const event: NotificationEvent = {
      type: 'notification',
      notification: notification({ id: 'n2', title: 'Payment confirmed', type: 'PaymentConfirmed' }),
    };
    listener(event);

    expect(await screen.findByText('Payment confirmed')).toBeTruthy();
  });
});
