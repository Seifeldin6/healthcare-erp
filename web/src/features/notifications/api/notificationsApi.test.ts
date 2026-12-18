import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { notificationsApi, resolveNotificationQuery } from './notificationsApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

describe('resolveNotificationQuery', () => {
  it('defaults to page 1, pageSize 20, all notifications', () => {
    expect(resolveNotificationQuery()).toEqual({ pageNumber: 1, pageSize: 20, unreadOnly: false });
  });

  it('clamps pageSize to 1–50 and pageNumber to >= 1', () => {
    expect(resolveNotificationQuery({ pageNumber: 0, pageSize: 500 })).toEqual({
      pageNumber: 1,
      pageSize: 50,
      unreadOnly: false,
    });
  });
});

describe('notificationsApi', () => {
  it('lists newest-first with the unreadOnly filter', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], pageNumber: 1, pageSize: 20, totalPages: 0, totalCount: 0 });
    await notificationsApi.listNotifications({ unreadOnly: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications', {
      query: { pageNumber: 1, pageSize: 20, unreadOnly: true },
    });
  });

  it('reads the unread count', async () => {
    mockApiFetch.mockResolvedValueOnce({ unreadCount: 3 });
    await expect(notificationsApi.getUnreadCount()).resolves.toEqual({ unreadCount: 3 });
    expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/unread-count');
  });

  it('marks one notification read with PATCH', async () => {
    mockApiFetch.mockResolvedValueOnce({ id: 'n1', isRead: true });
    await notificationsApi.markRead('n1');
    expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/n1/read', { method: 'PATCH' });
  });

  it('marks all read with PATCH /read-all', async () => {
    mockApiFetch.mockResolvedValueOnce({ updatedCount: 2 });
    await expect(notificationsApi.markAllRead()).resolves.toEqual({ updatedCount: 2 });
    expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/read-all', { method: 'PATCH' });
  });

  it('deletes one notification with DELETE', async () => {
    mockApiFetch.mockResolvedValueOnce({ id: 'n1', deleted: true });
    await expect(notificationsApi.deleteNotification('n1')).resolves.toEqual({ id: 'n1', deleted: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/core/notifications/n1', { method: 'DELETE' });
  });
});
