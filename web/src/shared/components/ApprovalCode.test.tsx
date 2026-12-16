import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { I18nextProvider } from 'react-i18next';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { ApiError } from '@/shared/api/errors';
import { refundCodesLocale } from '@/shared/i18n/locales/modules/refundCodes';
import { IssueApprovalCodeDialog, formatCountdown, normalizeApprovalCode } from './ApprovalCode';

function renderDialog(issue: () => Promise<{ code: string; expiresAtUtc: string }>) {
  return render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={new QueryClient({ defaultOptions: { mutations: { retry: false } } })}>
        <ToastProvider>
          <IssueApprovalCodeDialog body="body" issue={issue} onClose={() => undefined} />
        </ToastProvider>
      </QueryClientProvider>
    </I18nextProvider>,
  );
}

afterEach(() => vi.useRealTimers());

describe('approval code helpers', () => {
  it('keeps only 6 digits and formats m:ss', () => {
    expect(normalizeApprovalCode(' 12-34 5678')).toBe('123456');
    expect(formatCountdown(299)).toBe('4:59');
    expect(formatCountdown(5)).toBe('0:05');
  });
});

describe('IssueApprovalCodeDialog', () => {
  it('shows the code with a ticking countdown, then the expired state with a re-issue action', async () => {
    const user = userEvent.setup();
    const issue = vi.fn().mockResolvedValue({ code: '654321', expiresAtUtc: new Date(Date.now() + 3000).toISOString() });
    renderDialog(issue);
    await user.click(screen.getByRole('button', { name: refundCodesLocale.ar.issue.confirm }));
    expect((await screen.findByTestId('approval-code-value')).textContent).toBe('654321');
    expect(screen.getByTestId('approval-code-countdown').textContent).toMatch(/0:0[1-3]/);

    await act(async () => {
      await new Promise((r) => setTimeout(r, 3300));
    });
    expect(screen.getByText(refundCodesLocale.ar.issue.expired)).toBeTruthy();
    expect(screen.getByRole('button', { name: refundCodesLocale.ar.issue.again })).toBeTruthy();
  });

  it('explains APPROVAL_CODE_NOT_ENABLED and disables issuing', async () => {
    const user = userEvent.setup();
    const issue = vi.fn().mockRejectedValue(new ApiError(409, 'x', { code: 'APPROVAL_CODE_NOT_ENABLED' }));
    renderDialog(issue);
    await user.click(screen.getByRole('button', { name: refundCodesLocale.ar.issue.confirm }));
    expect(await screen.findByText(refundCodesLocale.ar.errors.APPROVAL_CODE_NOT_ENABLED)).toBeTruthy();
    expect((screen.getByRole('button', { name: refundCodesLocale.ar.issue.confirm }) as HTMLButtonElement).disabled).toBe(true);
  });
});
