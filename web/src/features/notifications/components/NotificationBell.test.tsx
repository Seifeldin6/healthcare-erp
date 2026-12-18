import { describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import { NotificationBell } from './NotificationBell';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

describe('NotificationBell', () => {
  it('shows the unread count and navigates to the notifications page', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValueOnce({ unreadCount: 3 });
    renderWithProviders(
      <Routes>
        <Route path="*" element={<NotificationBell />} />
        <Route path="/app/notifications" element={<div>notifications page</div>} />
      </Routes>,
      { route: '/app' },
    );
    expect(await screen.findByText('3')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'الإشعارات، 3 غير مقروءة' }));
    expect(await screen.findByText('notifications page')).toBeTruthy();
  });

  it('hides the badge when there is nothing unread', async () => {
    mockApiFetch.mockResolvedValueOnce({ unreadCount: 0 });
    renderWithProviders(<NotificationBell />);
    await screen.findByRole('button', { name: 'الإشعارات' });
    expect(document.querySelector('.MuiBadge-invisible')).not.toBeNull();
  });
});
