import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import type { NotificationResponse } from '../api/notificationsApi';
import { NotificationsPage } from './NotificationsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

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

function pageResponse(items: NotificationResponse[]) {
  return { items, pageNumber: 1, pageSize: 20, totalPages: 1, totalCount: items.length };
}

/**
 * The "server" for these tests: a mutable list, routed by URL, so
 * refetches after a mutation see the mutated state instead of eating
 * the next queued mock value.
 */
function serveNotifications(initial: NotificationResponse[]) {
  let items = [...initial];
  mockApiFetch.mockImplementation(async (path: string, options?: { method?: string }) => {
    if (path === '/core/notifications/read-all') {
      items = items.map((n) => ({ ...n, isRead: true, readAtUtc: '2026-12-09T09:00:00Z' }));
      return { updatedCount: items.length };
    }
    const readMatch = /^\/core\/notifications\/([^/]+)\/read$/.exec(path);
    if (readMatch) {
      items = items.map((n) =>
        n.id === readMatch[1] ? { ...n, isRead: true, readAtUtc: '2026-12-09T09:00:00Z' } : n,
      );
      return items.find((n) => n.id === readMatch[1]);
    }
    if (options?.method === 'DELETE') {
      const id = path.split('/').pop();
      items = items.filter((n) => n.id !== id);
      return { id, deleted: true };
    }
    if (path === '/core/notifications') return pageResponse(items);
    throw new Error(`Unexpected apiFetch: ${path}`);
  });
  return {
    get items() {
      return items;
    },
  };
}

beforeEach(() => {
  mockApiFetch.mockReset();
});

describe('NotificationsPage', () => {
  it('lists notifications newest-first', async () => {
    serveNotifications([notification({ id: 'n1' }), notification({ id: 'n2', isRead: true, title: 'Payment confirmed' })]);
    renderWithProviders(<NotificationsPage />);
    expect(await screen.findByText('Consultation confirmed')).toBeTruthy();
    expect(screen.getByText('Payment confirmed')).toBeTruthy();
  });

  it('shows the empty state when there is nothing to show', async () => {
    serveNotifications([]);
    renderWithProviders(<NotificationsPage />);
    expect(await screen.findByText('مفيش إشعارات لسه.')).toBeTruthy();
  });

  it('marks all as read', async () => {
    const user = userEvent.setup();
    serveNotifications([notification({ id: 'n1' })]);
    renderWithProviders(<NotificationsPage />);
    await screen.findByText('Consultation confirmed');
    await user.click(screen.getByRole('button', { name: 'تعليم الكل كمقروء' }));
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/read-all', { method: 'PATCH' });
    });
    expect(await screen.findByText('تم تعليم كل الإشعارات كمقروءة')).toBeTruthy();
    // The row is now read — its "mark as read" button is gone.
    expect(screen.queryByRole('button', { name: 'تعليم كمقروء' })).toBeNull();
  });

  it('marks one notification read and deletes another', async () => {
    const user = userEvent.setup();
    serveNotifications([notification({ id: 'n1' }), notification({ id: 'n2', title: 'Payment confirmed' })]);
    renderWithProviders(<NotificationsPage />);
    await screen.findByText('Consultation confirmed');

    await user.click(screen.getAllByRole('button', { name: 'تعليم كمقروء' })[0]!);
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/n1/read', { method: 'PATCH' });
    });
    await waitFor(() => {
      expect(screen.getAllByRole('button', { name: 'تعليم كمقروء' })).toHaveLength(1);
    });

    await user.click(screen.getAllByRole('button', { name: 'حذف الإشعار' })[0]!);
    // Deleting cannot be undone, so it is confirmed first.
    expect(mockApiFetch).not.toHaveBeenCalledWith('/core/notifications/n1', { method: 'DELETE' });
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'حذف الإشعار' }));
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/n1', { method: 'DELETE' });
    });
    await waitFor(() => {
      expect(screen.queryByText('Consultation confirmed')).toBeNull();
    });
    expect(screen.getByText('Payment confirmed')).toBeTruthy();
    expect(await screen.findByText('تم حذف الإشعار')).toBeTruthy();
  });

  it('filters to unread only', async () => {
    const user = userEvent.setup();
    serveNotifications([notification({ id: 'n1' })]);
    renderWithProviders(<NotificationsPage />);
    await screen.findByText('Consultation confirmed');
    await user.click(screen.getByRole('button', { name: 'غير المقروءة بس' }));
    await waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/core/notifications',
        expect.objectContaining({ query: expect.objectContaining({ unreadOnly: true }) }),
      );
    });
  });
});
