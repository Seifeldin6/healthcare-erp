import { afterEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import i18n from '@/shared/i18n';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { payoutSelfLocale } from '@/shared/i18n/locales/modules/payoutSelf';
import type { PrintableDocument } from '@/features/front-desk/api/printApi';
import type { PagedResult } from '../api/consultationApi';
import {
  earningsApi,
  type EarningsResponse,
  type PayoutAccountResponse,
  type StatementResponse,
} from '../api/earningsApi';
import { EarningsPage } from './EarningsPage';

vi.mock('@/features/reports/api/reportsApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/features/reports/api/reportsApi')>()),
  saveBlob: vi.fn(),
}));
const { saveBlob } = await import('@/features/reports/api/reportsApi');

// The coordinator registers the payoutSelf namespace in en.ts / ar.ts; merging it here keeps the test independent of that.
i18n.addResourceBundle('ar', 'translation', { payoutSelf: payoutSelfLocale.ar }, true, false);
i18n.addResourceBundle('en', 'translation', { payoutSelf: payoutSelfLocale.en }, true, false);

const ar = payoutSelfLocale.ar;

function page<T>(items: T[]): PagedResult<T> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: items.length ? 1 : 0 };
}

const earnings: EarningsResponse = {
  currency: 'EGP',
  pendingAmount: 150,
  availableAmount: 500,
  onPayoutHold: false,
  commissionPercent: 15,
  minimumPayoutAmount: 100,
  nextPayoutRunAtUtc: '2026-12-17T08:00:00Z',
  entries: page([
    {
      id: 'e1', entryType: 'Earning', amount: 200, commissionPercent: 15, consultationId: 'c1', paymentId: 'p1', payoutId: null,
      state: 'Available', availableAtUtc: '2026-12-05T00:00:00Z', createdAtUtc: '2026-12-01T10:00:00Z', reason: null,
    },
    {
      id: 'e2', entryType: 'Commission', amount: -30, commissionPercent: 15, consultationId: 'c1', paymentId: 'p1', payoutId: null,
      state: 'Available', availableAtUtc: '2026-12-05T00:00:00Z', createdAtUtc: '2026-12-01T10:00:00Z', reason: null,
    },
  ]),
};

const statement: StatementResponse = {
  id: 'aaaaaaaa-0000-0000-0000-000000000001',
  weekStartUtc: '2026-11-30T22:00:00Z',
  weekEndUtc: '2026-12-07T22:00:00Z',
  consultationsPaid: 3,
  gross: 600,
  commission: 90,
  refunds: 0,
  adjustments: 0,
  net: 510,
  currency: 'EGP',
  payoutId: 'po1',
  payoutAmount: 510,
  payoutStatus: 'Paid',
};

const account: PayoutAccountResponse = {
  method: 'BankAccount',
  holderName: 'Sara Ali',
  bankName: 'National Bank',
  maskedSuffix: '4321',
  changedAtUtc: '2026-11-01T10:00:00Z',
  usableFromUtc: '2026-11-03T10:00:00Z',
};

const doc: PrintableDocument = {
  documentType: 'ConsultantStatement',
  documentNumber: 'ST-20261201-AAAAAAAA',
  title: 'Weekly earnings statement',
  issuedAtUtc: '2026-12-08T00:00:00Z',
  organizationName: 'Platform',
  organizationAddress: null,
  organizationPhone: null,
  sections: [{ heading: 'Summary', fields: [{ label: 'Net', value: '510.00 EGP' }] }],
  footerText: null,
  thermalColumns: 48,
  thermalLines: [],
  letterhead: null,
};

function mockAll(overrides: { earnings?: Partial<EarningsResponse>; account?: PayoutAccountResponse | null } = {}) {
  vi.spyOn(earningsApi, 'getEarnings').mockResolvedValue({ ...earnings, ...overrides.earnings });
  vi.spyOn(earningsApi, 'getStatements').mockResolvedValue(page([statement]));
  vi.spyOn(earningsApi, 'getPayoutAccount').mockResolvedValue(overrides.account === undefined ? account : overrides.account);
}

afterEach(() => vi.restoreAllMocks());

describe('EarningsPage (GET /consultants/me/earnings + /statements)', () => {
  it('shows the balances, ledger and statements exactly as the server returns them', async () => {
    mockAll();
    renderWithProviders(<EarningsPage />);

    expect(await screen.findByText('الأرباح')).toBeTruthy();
    expect(await screen.findByText('500 ج.م.')).toBeTruthy(); // available
    expect(screen.getByText('150 ج.م.')).toBeTruthy(); // pending
    expect(screen.getByText('15%')).toBeTruthy();
    expect(screen.getByText('-30 ج.م.')).toBeTruthy(); // commission ledger entry, not re-derived
    expect(screen.getByText('ربح')).toBeTruthy();
    expect(await screen.findByText('مدفوع · 510 ج.م.')).toBeTruthy();
    expect(screen.queryByText('الصرف موقوف لحسابك. تواصل مع مدير المنصة.')).toBeNull();
  });

  it('warns when payouts are on hold for the consultant', async () => {
    mockAll({ earnings: { onPayoutHold: true } });
    renderWithProviders(<EarningsPage />);
    expect(await screen.findByText('الصرف موقوف لحسابك. تواصل مع مدير المنصة.')).toBeTruthy();
  });

  it('shows the empty states when there are no ledger entries or statements', async () => {
    mockAll({ earnings: { entries: page([]) } });
    vi.spyOn(earningsApi, 'getStatements').mockResolvedValue(page([]));
    renderWithProviders(<EarningsPage />);
    expect(await screen.findByText('لا توجد حركات بعد')).toBeTruthy();
    expect(await screen.findByText('لا توجد كشوف أسبوعية بعد')).toBeTruthy();
  });
});

describe('EarningsPage — payout account (GET/PUT /consultants/me/payout-account)', () => {
  it('shows only the masked suffix of the saved account', async () => {
    mockAll();
    renderWithProviders(<EarningsPage />);

    expect(await screen.findByText('•••• 4321')).toBeTruthy();
    expect(screen.getByText('Sara Ali')).toBeTruthy();
    expect(screen.getByText('National Bank')).toBeTruthy();
    expect(screen.getByText(ar.account.methods.BankAccount)).toBeTruthy();
    expect(screen.getByRole('button', { name: ar.account.change })).toBeTruthy();
  });

  it('warns while a changed account is still inside the security hold (usableFromUtc in the future)', async () => {
    const future = new Date(Date.now() + 24 * 3600 * 1000).toISOString();
    mockAll({ account: { ...account, usableFromUtc: future } });
    renderWithProviders(<EarningsPage />);
    expect(await screen.findByText(/حفاظًا على أمانك/)).toBeTruthy();
  });

  it('invites the consultant to add an account when none is set (404 PAYOUT_ACCOUNT_NOT_FOUND → null)', async () => {
    mockAll({ account: null });
    renderWithProviders(<EarningsPage />);
    expect(await screen.findByText(ar.account.none)).toBeTruthy();
    expect(screen.getByRole('button', { name: ar.account.add })).toBeTruthy();
  });

  it('blocks an incomplete bank account on the client (validator rules) and never calls PUT', async () => {
    mockAll({ account: null });
    const put = vi.spyOn(earningsApi, 'setPayoutAccount');
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.account.add }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.holderName) }), 'Sara Ali');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.accountNumberBank.replace(/[()]/g, '\\$&')) }), '12a#5');
    await user.click(within(dialog).getByRole('button', { name: ar.account.save }));

    expect(within(dialog).getByText(ar.account.errors.required)).toBeTruthy(); // bank name required for a bank account
    expect(within(dialog).getByText(ar.account.errors.length)).toBeTruthy(); // 5 characters < 6
    expect(put).not.toHaveBeenCalled();
  });

  it('saves a new bank account and toasts only after the server confirmed', async () => {
    mockAll({ account: null });
    let resolve!: (v: PayoutAccountResponse) => void;
    const put = vi.spyOn(earningsApi, 'setPayoutAccount').mockReturnValue(new Promise((r) => { resolve = r; }));
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.account.add }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.holderName) }), 'Sara Ali');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.bankName) }), 'National Bank');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.accountNumberBank.replace(/[()]/g, '\\$&')) }), 'EG38 0019 0005');
    await user.click(within(dialog).getByRole('button', { name: ar.account.save }));

    expect(put).toHaveBeenCalledWith({ method: 'BankAccount', holderName: 'Sara Ali', bankName: 'National Bank', accountNumber: 'EG38 0019 0005' });
    expect(screen.queryByText(ar.account.saved)).toBeNull();
    resolve(account);
    expect(await screen.findByText(ar.account.saved)).toBeTruthy();
  });

  it('does not toast success when the server rejects the account', async () => {
    mockAll({ account: null });
    vi.spyOn(earningsApi, 'setPayoutAccount').mockRejectedValue(
      new ApiError(400, 'Validation failed', { code: 'VALIDATION_ERROR', message: 'Validation failed', errors: { accountNumber: ['Account number must be 6 to 64 characters.'] } }),
    );
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.account.add }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('combobox'));
    await user.click(await screen.findByRole('option', { name: ar.account.methods.MobileWallet }));
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.holderName) }), 'Sara Ali');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.accountNumberWallet) }), '+201001234567');
    await user.click(within(dialog).getByRole('button', { name: ar.account.save }));

    expect(await within(dialog).findByText('Account number must be 6 to 64 characters.')).toBeTruthy();
    expect(screen.queryByText(ar.account.saved)).toBeNull();

    // The server's message described the number that was sent; it goes away once the number is edited.
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.accountNumberWallet) }), '8');
    expect(within(dialog).queryByText('Account number must be 6 to 64 characters.')).toBeNull();
  });

  it('rejects a mobile wallet number that is not 7–15 digits', async () => {
    mockAll({ account: null });
    const put = vi.spyOn(earningsApi, 'setPayoutAccount');
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.account.add }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('combobox'));
    await user.click(await screen.findByRole('option', { name: ar.account.methods.MobileWallet }));
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.holderName) }), 'Sara Ali');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(ar.account.accountNumberWallet) }), 'ABC-12345');
    await user.click(within(dialog).getByRole('button', { name: ar.account.save }));

    expect(within(dialog).getByText(ar.account.errors.wallet)).toBeTruthy();
    expect(put).not.toHaveBeenCalled();
  });
});

describe('EarningsPage — statement print (GET /consultants/me/statements/{id}/print[.pdf])', () => {
  it('opens the on-screen print preview of a statement', async () => {
    mockAll();
    const load = vi.spyOn(earningsApi, 'statementDocument').mockResolvedValue(doc);
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.statements.print }));
    expect((await screen.findAllByText('Weekly earnings statement')).length).toBeGreaterThanOrEqual(1);
    expect(load).toHaveBeenCalledWith(statement.id, 48);
  });

  it('downloads the server-rendered PDF of a statement', async () => {
    mockAll();
    const blob = new Blob(['%PDF'], { type: 'application/pdf' });
    const pdf = vi.spyOn(earningsApi, 'statementPdf').mockResolvedValue(blob);
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.statements.downloadPdf }));
    // Named after the week's first day in the device zone (the day the table shows), not the UTC date of the boundary.
    const start = new Date(statement.weekStartUtc);
    const day = `${start.getFullYear()}-${String(start.getMonth() + 1).padStart(2, '0')}-${String(start.getDate()).padStart(2, '0')}`;
    await waitFor(() => expect(vi.mocked(saveBlob)).toHaveBeenCalledWith(blob, `statement-${day}.pdf`));
    expect(pdf).toHaveBeenCalledWith(statement.id);
  });

  it('reports STATEMENT_NOT_FOUND from the PDF download', async () => {
    mockAll();
    vi.mocked(saveBlob).mockClear();
    vi.spyOn(earningsApi, 'statementPdf').mockRejectedValue(new ApiError(404, 'not found', { code: 'STATEMENT_NOT_FOUND' }));
    const user = userEvent.setup();
    renderWithProviders(<EarningsPage />);

    await user.click(await screen.findByRole('button', { name: ar.statements.downloadPdf }));
    expect(await screen.findByText(ar.errors.STATEMENT_NOT_FOUND)).toBeTruthy();
    expect(vi.mocked(saveBlob)).not.toHaveBeenCalled();
  });
});
