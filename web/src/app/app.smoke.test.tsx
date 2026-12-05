import { describe, expect, it } from 'vitest';
import { render, screen } from '@testing-library/react';
import App from '@/App';

/**
 * Step 1 smoke test: the app boots, renders the home page in Arabic by
 * default, shows the backend-connectivity status, and links to /login.
 * No backend is running in tests, so the status must report "unreachable"
 * (the app tells the truth instead of showing mock data).
 */
describe('App smoke', () => {
  it('renders the home page with backend status and a login link', async () => {
    render(<App />);
    expect(await screen.findByRole('heading', { name: 'Medical ERP' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'تسجيل الدخول' })).toBeTruthy();
    expect(await screen.findByText('الباك اند مش واصل. شغّله على localhost:5000 وبعدين حدّث الصفحة.')).toBeTruthy();
  });
});
