using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Erp.Api;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.Payouts;
using Erp.Modules.Core.Services.Security;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Pagination;
using Erp.SharedKernel.Printing;
using Erp.SharedKernel.Responses;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Erp.Tests.Integration;

// Task 12: consultant account status (DD-09), commission, append-only ledger, weekly payouts and statements. Each payout
// test runs the weekly job itself on its own future weeks (the background job is off in tests), so the runs never collide.
[Collection("IntegrationTests")]
public class ConsultantCommissionAndPayoutTests
{
    private const string Admin = "/api/v1/admin";
    private const string Me = "/api/v1/consultants/me";

    private readonly ErpTestWebApplicationFactory _factory;

    public ConsultantCommissionAndPayoutTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AccountStatus_ReplacesTheSubscription_GatesNewWork_AndIsAuditedAndNotified()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();

        // Provisioning requires a commission rate (no default rate)
        var suffix = Guid.NewGuid().ToString("N")[..10];
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/consultants", Provision(suffix, null), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/consultants", Provision(suffix, 100.5m), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var (profile, consultant) = await ProvisionAsync(s, sa, 12.5m, suffix);
        Assert.Equal("Active", profile.AccountStatus);
        Assert.Equal("Active", profile.SubscriptionStatus);
        Assert.Null(profile.SubscriptionExpiresAtUtc);

        var history = await ReadAsync<ConsultantPayoutEndpoints.CommissionRateHistoryResponse>(await sa.GetAsync($"{Admin}/consultants/{profile.Id}/commission"));
        Assert.Equal(12.5m, history.CurrentPercent);
        Assert.Equal(profile.UserId, history.ConsultantUserId);
        Assert.Single(history.Rates);
        Assert.True(await AuditExistsAsync(AuditActionType.ChangeCommissionRate, history.Rates[0].Id.ToString()));

        // The public listing is its own shape (V-19): no account, tenant, license or subscription fields
        var listing = await patient.Client.GetStringAsync("/api/v1/consultations/consultants?pageNumber=1&pageSize=100&specialization=Nutrition");
        Assert.Contains(profile.Id.ToString(), listing);
        foreach (var hidden in new[] { "userId", "tenantId", "licenseDocumentUrl", "syndicateLicenseNumber", "subscriptionStatus", "accountStatus", profile.UserId.ToString() })
            Assert.DoesNotContain(hidden, listing, StringComparison.OrdinalIgnoreCase);

        // Suspension: audited, notified, and every way to take new work is refused; the consultant's own routes say
        // CONSULTANT_SUSPENDED, the patient gets the generic CONSULTANT_UNAVAILABLE (owner decision, task 15b)
        await ScenarioHelper.AssertErrorAsync(await sa.PatchAsJsonAsync($"{Admin}/consultants/{profile.Id}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Suspended, ""), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var suspended = await ReadAsync<ConsultantEndpoints.ConsultantResponse>(await sa.PatchAsJsonAsync($"{Admin}/consultants/{profile.Id}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Suspended, "Complaint under review"), TestAuthHelper.JsonOptions));
        Assert.Equal("Suspended", suspended.AccountStatus);
        Assert.Equal("Complaint under review", suspended.StatusReason);
        Assert.True(await AuditExistsAsync(AuditActionType.UpdateConsultantStatus, profile.Id.ToString()));
        Assert.Contains(await NotificationsAsync(consultant), n => n.Type == "CONSULTANT_STATUS_UPDATED" && n.MetadataJson!.Contains("Suspended"));

        await ScenarioHelper.AssertErrorAsync(await patient.Client.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(profile.Id, "Question", true), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "CONSULTANT_UNAVAILABLE");
        var start = ScenarioHelper.FutureStart();
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsJsonAsync("/api/v1/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(start, start.AddHours(1), 30), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "CONSULTANT_SUSPENDED");
        await ScenarioHelper.AssertErrorAsync(await consultant.PutAsJsonAsync("/api/v1/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(true), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "CONSULTANT_SUSPENDED");
        Assert.DoesNotContain(profile.Id.ToString(), await patient.Client.GetStringAsync("/api/v1/consultations/consultants?pageNumber=1&pageSize=100&specialization=Nutrition"));

        // Admin filters: accountStatus, and the deprecated subscriptionStatus mapped onto it
        Assert.Contains(profile.Id.ToString(), await sa.GetStringAsync($"{Admin}/consultants?accountStatus=Suspended&specialization=Nutrition&pageNumber=1&pageSize=100"));
        Assert.Contains(profile.Id.ToString(), await sa.GetStringAsync($"{Admin}/consultants?subscriptionStatus=Expired&specialization=Nutrition&pageNumber=1&pageSize=100"));
        Assert.DoesNotContain(profile.Id.ToString(), await sa.GetStringAsync($"{Admin}/consultants?subscriptionStatus=Pending&specialization=Nutrition&pageNumber=1&pageSize=100"));
        Assert.DoesNotContain(profile.Id.ToString(), await sa.GetStringAsync($"{Admin}/consultants?accountStatus=Active&specialization=Nutrition&pageNumber=1&pageSize=100"));

        // The owner console shows the account status and the commission rate
        var row = Assert.Single((await ReadAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(await sa.GetAsync(
            $"{Admin}/console/subscribers?type=Consultant&status=Suspended&search={Uri.EscapeDataString($"Payout Consultant {suffix}")}"))).Items);
        Assert.Equal("Suspended", row.Status);
        Assert.Equal(12.5m, row.CommissionPercent);
        Assert.Equal("Complaint under review", row.StatusReason);

        // Only the platform owner changes the status
        var tenant = await s.ProvisionTenantAsync();
        foreach (var client in new[] { tenant.TenantAdmin.Client, consultant, patient.Client })
        {
            await ScenarioHelper.AssertErrorAsync(await client.PatchAsJsonAsync($"{Admin}/consultants/{profile.Id}/status",
                new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Active, "Self service"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        await ScenarioHelper.AssertErrorAsync(await sa.PatchAsJsonAsync($"{Admin}/consultants/{Guid.NewGuid()}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Active, "Unknown"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "CONSULTANT_NOT_FOUND");

        // Reactivation reopens new work
        var active = await ReadAsync<ConsultantEndpoints.ConsultantResponse>(await sa.PatchAsJsonAsync($"{Admin}/consultants/{profile.Id}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Active, "Review closed"), TestAuthHelper.JsonOptions));
        Assert.Equal("Active", active.AccountStatus);
        Assert.Equal(HttpStatusCode.Created, (await patient.Client.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(profile.Id, "Question", true), TestAuthHelper.JsonOptions)).StatusCode);
    }

    [Fact]
    public async Task Checkout_RefusesWithoutARate_AndEachPaymentFreezesTheRateInEffect()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();
        var (profile, consultant) = await ProvisionAsync(s, sa, 20m);
        var (_, otherConsultant) = await ProvisionAsync(s, sa, 10m);

        // A consultant migrated without a rate: checkout is refused before any gateway call and no payment is recorded
        await WithCoreDbAsync(db => db.ConsultantCommissionRates.Where(r => r.ConsultantUserId == profile.UserId).ExecuteDeleteAsync());
        var first = await RequestAndAcceptAsync(patient.Client, consultant, profile.Id);
        await ScenarioHelper.AssertErrorAsync(await Checkout(patient.Client, first, 500m), HttpStatusCode.Conflict, "COMMISSION_RATE_NOT_SET");
        Assert.Equal(0, await WithCoreDbAsync(db => db.Payments.CountAsync(p => p.ReferenceEntityId == first)));

        // Rates are never retroactive and need a reason; only the platform owner sets them
        await ScenarioHelper.AssertErrorAsync(await SetRate(sa, profile.Id, 20m, DateTimeOffset.UtcNow.AddHours(-1)), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"{Admin}/consultants/{profile.Id}/commission",
            new ConsultantPayoutEndpoints.SetCommissionRateRequest(20m), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await SetRate(sa, Guid.NewGuid(), 20m), HttpStatusCode.NotFound, "CONSULTANT_NOT_FOUND");
        foreach (var client in new[] { consultant, patient.Client })
            await ScenarioHelper.AssertErrorAsync(await SetRate(client, profile.Id, 0m), HttpStatusCode.Forbidden, "FORBIDDEN");

        Assert.Equal(HttpStatusCode.OK, (await SetRate(sa, profile.Id, 20m)).StatusCode);
        var firstPayment = (await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patient.Client, first, 500m))).PaymentId;

        Assert.Equal(HttpStatusCode.OK, (await SetRate(sa, profile.Id, 30m)).StatusCode);
        var second = await RequestAndAcceptAsync(patient.Client, consultant, profile.Id);
        var secondPayment = (await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patient.Client, second, 500m))).PaymentId;

        // A future rate does not apply yet
        var future = await ReadAsync<ConsultantPayoutEndpoints.CommissionRateHistoryResponse>(await SetRate(sa, profile.Id, 5m, DateTimeOffset.UtcNow.AddDays(30)));
        Assert.Equal(30m, future.CurrentPercent);
        Assert.Equal([5m, 30m, 20m], future.Rates.Select(r => r.Percent).ToList());

        var entries = await WithCoreDbAsync(db => db.ConsultantLedgerEntries.AsNoTracking().Where(e => e.ConsultantUserId == profile.UserId).ToListAsync());
        Assert.Equal(4, entries.Count);
        Assert.All(entries, e => Assert.Equal(LedgerEntryState.Pending, e.State));
        Assert.All(entries, e => Assert.Null(e.AvailableAtUtc));
        Assert.Equal(500m, entries.Single(e => e.PaymentId == firstPayment && e.EntryType == LedgerEntryType.Earning).Amount);
        Assert.Equal(-100m, entries.Single(e => e.PaymentId == firstPayment && e.EntryType == LedgerEntryType.Commission).Amount);
        Assert.All(entries.Where(e => e.PaymentId == firstPayment), e => Assert.Equal(20m, e.CommissionPercent));
        Assert.Equal(-150m, entries.Single(e => e.PaymentId == secondPayment && e.EntryType == LedgerEntryType.Commission).Amount);
        Assert.All(entries.Where(e => e.PaymentId == secondPayment), e => Assert.Equal(30m, e.CommissionPercent));

        // The consultant reads only their own earnings, net of commission
        var earnings = await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"));
        Assert.Equal(750m, earnings.PendingAmount);
        Assert.Equal(0m, earnings.AvailableAmount);
        Assert.Equal(30m, earnings.CommissionPercent);
        Assert.Equal(4, earnings.Entries.TotalCount);
        var otherEarnings = await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await otherConsultant.GetAsync($"{Me}/earnings"));
        Assert.Equal(0, otherEarnings.Entries.TotalCount);
        foreach (var client in new[] { sa, patient.Client })
            await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"{Me}/earnings"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // The platform owner's commission report by consultant
        var report = await ReadAsync<ConsultantPayoutEndpoints.CommissionReportResponse>(await sa.GetAsync(
            $"{Admin}/reports/commission?groupBy=consultant&pageSize=100&from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"))}&to={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}"));
        var reportRow = Assert.Single(report.Rows.Items, r => r.Key == profile.UserId.ToString());
        Assert.Equal(250m, reportRow.Commission);
        Assert.Equal(1000m, reportRow.Gross);
        Assert.Equal(2, reportRow.ConsultationsPaid);
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Admin}/reports/commission?groupBy=tenant&from=2026-01-01T00:00:00Z&to=2026-02-01T00:00:00Z"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await consultant.GetAsync($"{Admin}/reports/commission?from=2026-01-01T00:00:00Z&to=2026-02-01T00:00:00Z"), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Earnings_AreReleasedAfterTheHold_RefundsReverse_StatementsAndWeeklyPayoutsNetEverything()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();
        var (profile, consultant) = await ProvisionAsync(s, sa, 10m);
        var (_, otherConsultant) = await ProvisionAsync(s, sa, 10m);
        var options = PayoutOptionsOf(_factory.Services);

        // Consultation 1 is completed: its earning waits HoldDays from completion
        var completed = await RequestAndAcceptAsync(patient.Client, consultant, profile.Id);
        await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patient.Client, completed, 500m));
        await CompleteAsync(consultant, completed);
        var completedAt = await WithConsultationsDbAsync(db => db.Consultations.Where(c => c.Id == completed).Select(c => c.CompletedAtUtc!.Value).SingleAsync());
        var completedEntries = await WithCoreDbAsync(db => db.ConsultantLedgerEntries.AsNoTracking().Where(e => e.ConsultationId == completed).ToListAsync());
        Assert.Equal(2, completedEntries.Count);
        Assert.All(completedEntries, e => Assert.Equal(completedAt.AddDays(options.HoldDays), e.AvailableAtUtc));

        // Consultation 2 is cancelled before the consultant starts and refunded by the consultant: both entries reverse
        var refunded = await RequestAndAcceptAsync(patient.Client, consultant, profile.Id);
        var refundedPayment = (await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patient.Client, refunded, 500m))).PaymentId;
        Assert.Equal(HttpStatusCode.OK, (await patient.Client.PostAsJsonAsync($"/api/v1/consultations/{refunded}/cancel",
            new ConsultationEndpoints.CancelConsultationRequest("No longer needed"), TestAuthHelper.JsonOptions)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"/api/v1/consultations/payments/{refundedPayment}/approve-refund",
            new RefundEndpoints.ApproveRefundRequest("Patient cancelled"), TestAuthHelper.JsonOptions)).StatusCode);
        var refundedEntries = await WithCoreDbAsync(db => db.ConsultantLedgerEntries.AsNoTracking().Where(e => e.PaymentId == refundedPayment).ToListAsync());
        Assert.Equal(4, refundedEntries.Count);
        Assert.Equal(0m, refundedEntries.Sum(e => e.Amount));
        Assert.Equal(-500m, refundedEntries.Single(e => e.EntryType == LedgerEntryType.RefundReversal).Amount);
        Assert.Equal(50m, refundedEntries.Single(e => e.EntryType == LedgerEntryType.CommissionReversal).Amount);

        // The ledger is append-only in the database
        var anyEntry = completedEntries[0].Id;
        await Assert.ThrowsAsync<PostgresException>(() => WithCoreDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE core.consultant_ledger_entries SET \"Amount\" = 1 WHERE \"Id\" = {anyEntry}")));
        await Assert.ThrowsAsync<PostgresException>(() => WithCoreDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM core.consultant_ledger_entries WHERE \"Id\" = {anyEntry}")));

        // The payout account is stored encrypted and shown masked
        var accountNumber = $"EG{Random.Shared.NextInt64(100000000000, 999999999999)}";
        var account = await SetAccountAsync(consultant, "Payout Holder", accountNumber);
        Assert.Equal(accountNumber[^4..], account.MaskedSuffix);
        var accountJson = await consultant.GetStringAsync($"{Me}/payout-account");
        Assert.DoesNotContain(accountNumber, accountJson);
        var stored = await WithCoreDbAsync(db => db.ConsultantPayoutAccounts.AsNoTracking().SingleAsync(a => a.ConsultantUserId == profile.UserId));
        Assert.DoesNotContain(accountNumber, Encoding.UTF8.GetString(stored.EncryptedDetails));
        Assert.DoesNotContain(accountNumber, (await WithCoreDbAsync(db => db.AuditLogs.AsNoTracking().SingleAsync(a => a.EntityId == stored.Id.ToString()))).NewValuesJson);
        Assert.Contains(await NotificationsAsync(consultant), n => n.Type == "PAYOUT_ACCOUNT_CHANGED");
        await ScenarioHelper.AssertErrorAsync(await otherConsultant.GetAsync($"{Me}/payout-account"), HttpStatusCode.NotFound, "PAYOUT_ACCOUNT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await consultant.PutAsJsonAsync($"{Me}/payout-account",
            new ConsultantPayoutEndpoints.SetPayoutAccountRequest(PayoutMethod.BankAccount, "Holder", "12"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // The weekly run whose week contains today writes the statement (gross, commission and refund of both)
        var statementRun = PeriodContaining(DateTimeOffset.UtcNow, options);
        await RunAsync(_factory.Services, statementRun.RunAtUtc.AddHours(2));
        var statement = Assert.Single((await ReadAsync<PagedResult<ConsultantPayoutEndpoints.StatementResponse>>(await consultant.GetAsync($"{Me}/statements"))).Items);
        Assert.Equal(statementRun.WeekStartUtc, statement.WeekStartUtc);
        Assert.Equal(2, statement.ConsultationsPaid);
        Assert.Equal(1000m, statement.Gross);
        Assert.Equal(50m, statement.Commission);
        Assert.Equal(500m, statement.Refunds);
        Assert.Equal(450m, statement.Net);

        var document = await ReadAsync<PrintableDocument>(await consultant.GetAsync($"{Me}/statements/{statement.Id}/print?columns=48"));
        Assert.Equal("ConsultantStatement", document.DocumentType);
        var documentText = string.Join("\n", document.ThermalLines.Select(l => l.Text)) + string.Join("\n", document.Sections.SelectMany(x => x.Fields).Select(f => f.Label + f.Value));
        Assert.Contains(completed.ToString("N"), documentText);
        Assert.DoesNotContain("Batch3 Patient", documentText);
        var pdf = await consultant.GetAsync($"{Me}/statements/{statement.Id}/print.pdf");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        await ScenarioHelper.AssertErrorAsync(await otherConsultant.GetAsync($"{Me}/statements/{statement.Id}/print"), HttpStatusCode.NotFound, "STATEMENT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Me}/statements/{statement.Id}/print"), HttpStatusCode.Forbidden, "FORBIDDEN");

        // One week later the hold and the account change hold are over: the available 450 is paid once
        var nextRun = PayoutSchedule.Next(statementRun.RunAtUtc.AddHours(2), options);
        await RunAsync(_factory.Services, nextRun.RunAtUtc.AddHours(2));
        var payout = Assert.Single(await PayoutsOfAsync(profile.UserId));
        Assert.Equal(PayoutStatus.Paid, payout.Status);
        Assert.Equal(450m, payout.Amount);
        Assert.Equal(accountNumber[^4..], payout.AccountMaskedSuffix);
        Assert.StartsWith("mock_payout_", payout.GatewayPayoutId);
        var afterPayout = await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"));
        Assert.Equal(0m, afterPayout.AvailableAmount);
        Assert.Contains(await NotificationsAsync(consultant), n => n.Type == "PAYOUT_PAID");
        Assert.True(statement.PayoutId is null || statement.PayoutId == payout.Id);

        // Running the same week again never pays twice
        Assert.True((await RunAsync(_factory.Services, nextRun.RunAtUtc.AddHours(3))).AlreadyCompleted);
        Assert.Single(await PayoutsOfAsync(profile.UserId));

        // A negative adjustment after the payout is netted from the next payout
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/consultants/{profile.Id}/ledger-adjustments",
            new ConsultantPayoutEndpoints.LedgerAdjustmentRequest(0m, "Nothing"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        var adjustment = await ReadAsync<ConsultantPayoutEndpoints.LedgerEntryResponse>(await sa.PostAsJsonAsync($"{Admin}/consultants/{profile.Id}/ledger-adjustments",
            new ConsultantPayoutEndpoints.LedgerAdjustmentRequest(-60m, "Chargeback fee"), TestAuthHelper.JsonOptions), HttpStatusCode.Created);
        Assert.True(await AuditExistsAsync(AuditActionType.AddLedgerAdjustment, adjustment.Id.ToString()));
        Assert.Equal(-60m, (await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"))).AvailableAmount);

        var third = await RequestAndAcceptAsync(patient.Client, consultant, profile.Id);
        await ReadAsync<PaymentEndpoints.PaymentCheckoutResponse>(await Checkout(patient.Client, third, 500m));
        await CompleteAsync(consultant, third);
        var laterRun = PayoutSchedule.Next(nextRun.RunAtUtc.AddHours(2), options);
        await RunAsync(_factory.Services, laterRun.RunAtUtc.AddHours(2));
        var payouts = await PayoutsOfAsync(profile.UserId);
        Assert.Equal(2, payouts.Count);
        Assert.Equal(390m, payouts.Single(p => p.Id != payout.Id).Amount);

        // The platform owner sees payouts, balances and statuses, never patient data
        var adminPayouts = await sa.GetStringAsync($"{Admin}/payouts?consultantUserId={profile.UserId}&status=Paid");
        Assert.Contains(payout.Id.ToString(), adminPayouts);
        var balances = await sa.GetStringAsync($"{Admin}/reports/consultant-balances?pageSize=100");
        var payoutsReport = await ReadAsync<ConsultantPayoutEndpoints.PayoutsReportResponse>(await sa.GetAsync(
            $"{Admin}/reports/payouts?from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"))}&to={Uri.EscapeDataString(laterRun.RunAtUtc.AddDays(1).ToString("O"))}"));
        Assert.True(payoutsReport.ByStatus.Single(r => r.Status == "Paid").Count >= 2);
        var patientName = await WithCoreDbAsync(db => db.Users.Where(u => u.Id == patient.UserId).Select(u => u.FullName).SingleAsync());
        foreach (var body in new[] { adminPayouts, balances, await sa.GetStringAsync($"{Admin}/consultants/{profile.Id}/commission") })
        {
            Assert.DoesNotContain(patientName, body);
            Assert.DoesNotContain(patient.PatientId.ToString(), body);
            Assert.DoesNotContain(completed.ToString(), body);
        }
    }

    [Fact]
    public async Task FailedPayouts_ReturnToTheBalance_UnknownOutcomesWaitForReview_AndResolutionIsAudited()
    {
        var gateway = new ScriptedPayoutGateway();
        await using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IPayoutGateway>(gateway)));
        var s = new ScenarioHelper(factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var (profile, consultant) = await ProvisionAsync(s, sa, 10m);
        var options = PayoutOptionsOf(factory.Services);
        var holder = $"Scripted {Guid.NewGuid():N}";
        await SetAccountAsync(consultant, holder, $"{Random.Shared.NextInt64(1000000000, 9999999999)}");
        await AdjustAsync(sa, profile.Id, 300m);

        // Declined: the payout fails, the money returns to the balance and the consultant is told
        gateway.Script(holder, ScriptedOutcome.Decline);
        var week1 = WeeksAhead(10, options);
        await RunAsync(factory.Services, week1);
        var failed = Assert.Single(await PayoutsOfAsync(profile.UserId));
        Assert.Equal(PayoutStatus.Failed, failed.Status);
        Assert.Equal("INSUFFICIENT_DETAILS", failed.FailureCode);
        Assert.Equal(300m, (await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"))).AvailableAmount);
        Assert.Contains(await NotificationsAsync(consultant), n => n.Type == "PAYOUT_FAILED");
        Assert.Contains(failed.Id.ToString(), await sa.GetStringAsync($"{Admin}/payouts?status=Failed&consultantUserId={profile.UserId}"));

        // Unknown outcome: the payout waits for review with the balance still claimed (nobody is paid twice)
        gateway.Script(holder, ScriptedOutcome.Throw);
        await RunAsync(factory.Services, week1.AddDays(7));
        var review = (await PayoutsOfAsync(profile.UserId)).Single(p => p.Id != failed.Id);
        Assert.Equal(PayoutStatus.RequiresManualReview, review.Status);
        Assert.Equal(0m, (await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"))).AvailableAmount);

        var resolvePath = $"{Admin}/payouts/{review.Id}/resolve";
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsJsonAsync(resolvePath,
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Paid, null, "Self"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(resolvePath,
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Failed, null, ""), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var resolved = await ReadAsync<ConsultantPayoutEndpoints.PayoutResponse>(await sa.PostAsJsonAsync(resolvePath,
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Failed, null, "Gateway shows no transfer"), TestAuthHelper.JsonOptions));
        Assert.Equal("Failed", resolved.Status);
        Assert.Equal(300m, (await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"))).AvailableAmount);
        Assert.True(await AuditExistsAsync(AuditActionType.ResolvePayout, review.Id.ToString()));
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(resolvePath,
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Paid, null, "Again"), TestAuthHelper.JsonOptions), HttpStatusCode.Conflict, "PAYOUT_NOT_RESOLVABLE");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/payouts/{Guid.NewGuid()}/resolve",
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Paid, null, "Unknown"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "PAYOUT_NOT_FOUND");

        // A review resolved as paid keeps the balance claimed
        await RunAsync(factory.Services, week1.AddDays(14));
        var secondReview = (await PayoutsOfAsync(profile.UserId)).Single(p => p.Status == PayoutStatus.RequiresManualReview);
        var paid = await ReadAsync<ConsultantPayoutEndpoints.PayoutResponse>(await sa.PostAsJsonAsync($"{Admin}/payouts/{secondReview.Id}/resolve",
            new ConsultantPayoutEndpoints.ResolvePayoutRequest(ConsultantPayoutEndpoints.PayoutResolution.Paid, "GW-REF-778", "Confirmed in the gateway dashboard"), TestAuthHelper.JsonOptions));
        Assert.Equal("Paid", paid.Status);
        Assert.Equal("GW-REF-778", paid.GatewayPayoutId);
        Assert.Equal(0m, (await ReadAsync<ConsultantPayoutEndpoints.EarningsResponse>(await consultant.GetAsync($"{Me}/earnings"))).AvailableAmount);
        Assert.Equal(1, await WithCoreDbAsync(db => db.ConsultantLedgerEntries.CountAsync(e => e.ConsultantUserId == profile.UserId && e.EntryType == LedgerEntryType.Payout && e.PayoutId == secondReview.Id)));
    }

    [Fact]
    public async Task ConcurrentWeeklyRuns_PayEachConsultantOnce()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var options = PayoutOptionsOf(_factory.Services);
        var consultants = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var (profile, client) = await ProvisionAsync(s, sa, 10m);
            await SetAccountAsync(client, $"Concurrent {i}", $"{Random.Shared.NextInt64(1000000000, 9999999999)}");
            await AdjustAsync(sa, profile.Id, 200m + i);
            consultants.Add(profile.UserId);
        }

        var runAt = WeeksAhead(20, options);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => RunAsync(_factory.Services, runAt))));

        foreach (var (userId, index) in consultants.Select((u, i) => (u, i)))
        {
            var payout = Assert.Single(await PayoutsOfAsync(userId));
            Assert.Equal(PayoutStatus.Paid, payout.Status);
            Assert.Equal(200m + index, payout.Amount);
            Assert.Equal(1, await WithCoreDbAsync(db => db.ConsultantLedgerEntries.CountAsync(e => e.ConsultantUserId == userId && e.EntryType == LedgerEntryType.Payout)));
        }

        // The database itself refuses a second payout for the same consultant and week
        var period = PayoutSchedule.Latest(runAt, options);
        await Assert.ThrowsAsync<DbUpdateException>(() => WithCoreDbAsync(async db =>
        {
            db.ConsultantPayouts.Add(ConsultantPayout.Claim(consultants[0], period.WeekStartUtc, period.WeekEndUtc, 1m, "EGP", PayoutMethod.BankAccount, "0000", DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        }));
    }

    [Fact]
    public async Task FailedClaim_NeverStopsTheOthers_AndLeavesTheWeekOpenUntilItIsClaimed()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var options = PayoutOptionsOf(_factory.Services);
        var (failing, failingClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(failingClient, "Failing Claim", $"{Random.Shared.NextInt64(1000000000, 9999999999)}");
        await AdjustAsync(sa, failing.Id, 250m);
        var (healthy, healthyClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(healthyClient, "Healthy Claim", $"{Random.Shared.NextInt64(1000000000, 9999999999)}");
        await AdjustAsync(sa, healthy.Id, 260m);

        var runAt = WeeksAhead(45, options);
        var week = PayoutSchedule.Latest(runAt, options).WeekStartUtc;
        var trigger = $"erp_test_fail_{Guid.NewGuid():N}";
        await ExecuteAsync(_factory.ConnectionString, $"""
            CREATE FUNCTION public.{trigger}() RETURNS trigger LANGUAGE plpgsql AS $f$
            BEGIN
                IF NEW."ConsultantUserId" = '{failing.UserId}'::uuid THEN
                    RAISE EXCEPTION 'forced test failure';
                END IF;
                RETURN NEW;
            END
            $f$;
            CREATE TRIGGER {trigger} BEFORE INSERT ON core.consultant_payouts FOR EACH ROW EXECUTE FUNCTION public.{trigger}();
            """);
        try
        {
            var first = await RunAsync(_factory.Services, runAt);
            Assert.False(first.AlreadyCompleted);
            Assert.Empty(await PayoutsOfAsync(failing.UserId));
            Assert.Equal(PayoutStatus.Paid, Assert.Single(await PayoutsOfAsync(healthy.UserId)).Status);
            Assert.False(await WithCoreDbAsync(db => db.ConsultantPayoutRuns.AnyAsync(r => r.PeriodStartUtc == week)));
        }
        finally
        {
            await ExecuteAsync(_factory.ConnectionString, $"DROP TRIGGER IF EXISTS {trigger} ON core.consultant_payouts; DROP FUNCTION IF EXISTS public.{trigger}();");
        }

        // The next pass of the same week claims the consultant whose claim failed, pays nobody twice and completes the run
        var second = await RunAsync(_factory.Services, runAt.AddMinutes(30));
        Assert.False(second.AlreadyCompleted);
        Assert.Equal(250m, Assert.Single(await PayoutsOfAsync(failing.UserId), p => p.Status == PayoutStatus.Paid).Amount);
        Assert.Single(await PayoutsOfAsync(healthy.UserId));
        Assert.True(await WithCoreDbAsync(db => db.ConsultantPayoutRuns.AnyAsync(r => r.PeriodStartUtc == week)));
        Assert.True((await RunAsync(_factory.Services, runAt.AddHours(1))).AlreadyCompleted);
    }

    [Fact]
    public async Task Payouts_SkipSmallBalances_PayoutHolds_AndFreshAccounts_ButPaySuspendedConsultants()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var options = PayoutOptionsOf(_factory.Services);
        var runAt = WeeksAhead(30, options);

        var (small, smallClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(smallClient, "Small", "1234567890");
        await AdjustAsync(sa, small.Id, options.MinimumAmount - 1m);

        var (held, heldClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(heldClient, "Held", "1234567891");
        await AdjustAsync(sa, held.Id, 500m);
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Admin}/consultants/{held.Id}/payout-hold",
            new ConsultantPayoutEndpoints.PayoutHoldRequest(""), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var hold = await ReadAsync<ConsultantPayoutEndpoints.PayoutHoldResponse>(await sa.PostAsJsonAsync($"{Admin}/consultants/{held.Id}/payout-hold",
            new ConsultantPayoutEndpoints.PayoutHoldRequest("Identity check"), TestAuthHelper.JsonOptions));
        Assert.True(hold.OnHold);
        Assert.True((await ReadAsync<ConsultantPayoutEndpoints.PayoutHoldResponse>(await sa.PostAsJsonAsync($"{Admin}/consultants/{held.Id}/payout-hold",
            new ConsultantPayoutEndpoints.PayoutHoldRequest("Again"), TestAuthHelper.JsonOptions))).OnHold);
        Assert.Equal(1, await WithCoreDbAsync(db => db.ConsultantPayoutHolds.CountAsync(h => h.ConsultantUserId == held.UserId)));
        await ScenarioHelper.AssertErrorAsync(await heldClient.PostAsJsonAsync($"{Admin}/consultants/{held.Id}/payout-hold",
            new ConsultantPayoutEndpoints.PayoutHoldRequest("Self"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");

        var (fresh, freshClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(freshClient, "Fresh", "1234567892");
        await AdjustAsync(sa, fresh.Id, 500m);
        // The account was changed one hour before the run: the change hold applies
        await WithCoreDbAsync(db => db.ConsultantPayoutAccounts.Where(a => a.ConsultantUserId == fresh.UserId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.ChangedAtUtc, runAt.AddHours(-1))));

        var (suspended, suspendedClient) = await ProvisionAsync(s, sa, 10m);
        await SetAccountAsync(suspendedClient, "Suspended", "1234567893");
        await AdjustAsync(sa, suspended.Id, 500m);
        Assert.Equal(HttpStatusCode.OK, (await sa.PatchAsJsonAsync($"{Admin}/consultants/{suspended.Id}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Suspended, "Inactive account"), TestAuthHelper.JsonOptions)).StatusCode);

        var (noAccount, _) = await ProvisionAsync(s, sa, 10m);
        await AdjustAsync(sa, noAccount.Id, 500m);

        await RunAsync(_factory.Services, runAt);
        Assert.Empty(await PayoutsOfAsync(small.UserId));
        Assert.Empty(await PayoutsOfAsync(held.UserId));
        Assert.Empty(await PayoutsOfAsync(fresh.UserId));
        Assert.Empty(await PayoutsOfAsync(noAccount.UserId));
        Assert.Equal(PayoutStatus.Paid, Assert.Single(await PayoutsOfAsync(suspended.UserId)).Status);

        // Releasing the hold (reason required, audited) lets the next week pay
        await ScenarioHelper.AssertErrorAsync(await sa.DeleteAsync($"{Admin}/consultants/{held.Id}/payout-hold"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.False((await ReadAsync<ConsultantPayoutEndpoints.PayoutHoldResponse>(await sa.DeleteAsync($"{Admin}/consultants/{held.Id}/payout-hold?reason=Checked"))).OnHold);
        Assert.True(await AuditExistsAsync(AuditActionType.PlacePayoutHold, null, held.Id.ToString()));
        Assert.True(await AuditExistsAsync(AuditActionType.ReleasePayoutHold, null, held.Id.ToString()));
        await RunAsync(_factory.Services, runAt.AddDays(7));
        Assert.Equal(500m, Assert.Single(await PayoutsOfAsync(held.UserId)).Amount);
        Assert.Equal(500m, Assert.Single(await PayoutsOfAsync(fresh.UserId)).Amount);
        Assert.Empty(await PayoutsOfAsync(small.UserId));

        var balances = await ReadAsync<PagedResult<ConsultantPayoutEndpoints.ConsultantBalanceRow>>(await sa.GetAsync($"{Admin}/reports/consultant-balances?pageSize=100"));
        Assert.Contains(balances.Items, b => b.ConsultantUserId == small.UserId && b.AvailableAmount == options.MinimumAmount - 1m && b.HasPayoutAccount && b.CommissionPercent == 10m);
    }

    [Fact]
    public async Task SuspendedConsultant_LooksExactlyLikeAnUnavailableOneToPatients_WhileTheConsultantSeesTheSuspension()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var patient = await s.RegisterPatientAsync();
        var otherPatient = await s.RegisterPatientAsync();
        var (profile, consultant) = await ProvisionAsync(s, sa, 10m);
        var start = ScenarioHelper.FutureStart();
        var slots = await ReadAsync<List<ConsultantEndpoints.AvailabilitySlotResponse>>(await consultant.PostAsJsonAsync("/api/v1/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(start, start.AddHours(1), 30), TestAuthHelper.JsonOptions), HttpStatusCode.Created);
        var slotsPath = $"/api/v1/consultations/consultants/{profile.Id}/slots?pageNumber=1&pageSize=20";
        Assert.Equal(2, (await ReadAsync<PagedResult<ConsultantEndpoints.AvailabilitySlotResponse>>(await patient.Client.GetAsync(slotsPath))).TotalCount);

        // The answer of a consultant who is simply unavailable
        Assert.Equal(HttpStatusCode.OK, (await consultant.PutAsJsonAsync("/api/v1/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(false), TestAuthHelper.JsonOptions)).StatusCode);
        var unavailable = await patient.Client.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(profile.Id, "Question", true), TestAuthHelper.JsonOptions);
        var unavailableError = await ReadAsync<ErrorResponse>(unavailable, HttpStatusCode.BadRequest);
        Assert.Equal("CONSULTANT_UNAVAILABLE", unavailableError.Code);
        Assert.Equal(0, (await ReadAsync<PagedResult<ConsultantEndpoints.AvailabilitySlotResponse>>(await patient.Client.GetAsync(slotsPath))).TotalCount);
        Assert.Equal(HttpStatusCode.OK, (await consultant.PutAsJsonAsync("/api/v1/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(true), TestAuthHelper.JsonOptions)).StatusCode);

        await ReadAsync<ConsultantEndpoints.ConsultantResponse>(await sa.PatchAsJsonAsync($"{Admin}/consultants/{profile.Id}/status",
            new AdminConsultantEndpoints.UpdateConsultantStatusRequest(ConsultantAccountStatus.Suspended, "Complaint under review"), TestAuthHelper.JsonOptions));

        // Direct requests, slot bookings and the slot calendar look the same as for an unavailable consultant
        foreach (var request in new[]
                 {
                     new ConsultationEndpoints.CreateConsultationRequest(profile.Id, "Question", true),
                     new ConsultationEndpoints.CreateConsultationRequest(profile.Id, "Slot question", true, AvailabilitySlotId: slots[0].Id)
                 })
        {
            var response = await patient.Client.PostAsJsonAsync("/api/v1/consultations", request, TestAuthHelper.JsonOptions);
            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("suspend", body, StringComparison.OrdinalIgnoreCase);
            var error = System.Text.Json.JsonSerializer.Deserialize<ErrorResponse>(body, TestAuthHelper.JsonOptions)!;
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(unavailableError.Code, error.Code);
            Assert.Equal(unavailableError.Message, error.Message);
        }

        foreach (var client in new[] { patient.Client, otherPatient.Client })
        {
            var calendar = await client.GetAsync(slotsPath);
            Assert.Equal(HttpStatusCode.OK, calendar.StatusCode);
            Assert.DoesNotContain("suspend", await calendar.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, (await ReadAsync<PagedResult<ConsultantEndpoints.AvailabilitySlotResponse>>(calendar)).TotalCount);
        }

        // The consultant still sees their own calendar and the real reason on their own routes
        Assert.Equal(2, (await ReadAsync<PagedResult<ConsultantEndpoints.AvailabilitySlotResponse>>(await consultant.GetAsync(slotsPath))).TotalCount);
        await ScenarioHelper.AssertErrorAsync(await consultant.PutAsJsonAsync("/api/v1/consultations/consultants/me/availability",
            new ConsultantEndpoints.UpdateAvailabilityRequest(true), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "CONSULTANT_SUSPENDED");
        await ScenarioHelper.AssertErrorAsync(await consultant.PostAsJsonAsync("/api/v1/consultations/consultants/me/slots",
            new ConsultantEndpoints.CreateSlotsRequest(start.AddHours(2), start.AddHours(3), 30), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "CONSULTANT_SUSPENDED");
        await ScenarioHelper.AssertErrorAsync(await patient.Client.GetAsync($"/api/v1/consultations/consultants/{Guid.NewGuid()}/slots?pageNumber=1&pageSize=20"),
            HttpStatusCode.NotFound, "CONSULTANT_NOT_FOUND");
    }

    [Fact]
    public async Task Startup_RefusesPayoutsWithoutAProvider_AndAMissingOrWeakFieldKey()
    {
        foreach (var (settings, expected) in new (Dictionary<string, string?> Settings, string Expected)[]
                 {
                     (new() { ["Payouts:Enabled"] = "true" }, "IPayoutGateway"),
                     (new() { ["Encryption:FieldKey"] = "" }, "Encryption:FieldKey"),
                     (new() { ["Encryption:FieldKey"] = Convert.ToBase64String(new byte[32]) }, "not a random key"),
                     (new() { ["Encryption:FieldKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)) }, "32-byte"),
                     (new() { ["Payouts:TimeZone"] = "Mars/Olympus" }, "Mars/Olympus")
                 })
        {
            await using var production = _factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
            });
            var ex = Assert.ThrowsAny<Exception>(() => production.CreateClient());
            Assert.Contains(expected, Flatten(ex), StringComparison.OrdinalIgnoreCase);
        }

        // Outside Development payouts are off by default and the job never pretends to pay
        await using var quiet = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        quiet.CreateClient();
        var result = await RunAsync(quiet.Services, WeeksAhead(40, PayoutOptionsOf(quiet.Services)));
        Assert.False(result.PayoutsEnabled);
        Assert.Equal(0, result.PayoutsCreated);
    }

    [Fact]
    public void FieldEncryptor_RoundTrips_DetectsTampering_AndReadsRetiredKeys()
    {
        var oldKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var newKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var before = new FieldEncryptor(Config(new() { ["Encryption:FieldKey"] = oldKey, ["Encryption:FieldKeyId"] = "k1" }));
        var value = before.Encrypt("EG380019000500000000263180002");
        Assert.Equal("k1", value.KeyId);
        Assert.NotEqual(value.Ciphertext, before.Encrypt("EG380019000500000000263180002").Ciphertext);
        Assert.Equal("EG380019000500000000263180002", before.Decrypt(value));

        var tampered = value.Ciphertext.ToArray();
        tampered[^1] ^= 0x01;
        Assert.ThrowsAny<CryptographicException>(() => before.Decrypt(new EncryptedValue(tampered, "k1")));

        var rotated = new FieldEncryptor(Config(new() { ["Encryption:FieldKey"] = newKey, ["Encryption:FieldKeyId"] = "k2", ["Encryption:RetiredFieldKeys:k1"] = oldKey }));
        Assert.Equal("EG380019000500000000263180002", rotated.Decrypt(value));
        Assert.Equal("k2", rotated.Encrypt("x").KeyId);
        Assert.ThrowsAny<CryptographicException>(() => new FieldEncryptor(Config(new() { ["Encryption:FieldKey"] = newKey })).Decrypt(new EncryptedValue(value.Ciphertext, "k9")));

        var development = Config(new());
        FieldEncryptor.ResolveKey(development, isDevelopment: true);
        Assert.Equal(32, Convert.FromBase64String(development["Encryption:FieldKey"]!).Length);
        Assert.Throws<InvalidOperationException>(() => FieldEncryptor.ResolveKey(Config(new()), isDevelopment: false));
    }

    [Fact]
    public void PayoutSchedule_RunsSundayAtSixCairoTime_ForTheWeekThatEnded()
    {
        var options = new PayoutOptions();
        // Wednesday 2026-12-16 12:00 UTC: the latest run was Sunday 2026-12-13 06:00 Cairo (04:00 UTC, winter time)
        var latest = PayoutSchedule.Latest(new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero), options);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero), latest.RunAtUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 22, 0, 0, TimeSpan.Zero), latest.WeekStartUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 12, 22, 0, 0, TimeSpan.Zero), latest.WeekEndUtc);

        // Sunday 05:00 Cairo is before the run: the previous Sunday's run is still the latest
        var early = PayoutSchedule.Latest(new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero), options);
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 4, 0, 0, TimeSpan.Zero), early.RunAtUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 13, 4, 0, 0, TimeSpan.Zero), PayoutSchedule.Next(early.RunAtUtc, options).RunAtUtc);

        // Summer time (UTC+3): 06:00 Cairo is 03:00 UTC
        Assert.Equal(new DateTimeOffset(2026, 7, 5, 3, 0, 0, TimeSpan.Zero), PayoutSchedule.Latest(new DateTimeOffset(2026, 7, 6, 0, 0, 0, TimeSpan.Zero), options).RunAtUtc);
    }

    [Fact]
    public async Task ConsultantAccountMigration_MapsSubscriptionsToAccountStatus_AndDropsTheOldColumns()
    {
        const string migrationBefore = "20261211230015_ConsoleUsageIndexes";
        var server = new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = "postgres", Pooling = false };
        var databaseName = $"HealthcareErp_test_migration_{Guid.NewGuid():N}";
        await ExecuteAsync(server.ConnectionString, $"CREATE DATABASE \"{databaseName}\" TEMPLATE template0");
        try
        {
            var target = new NpgsqlConnectionStringBuilder(_factory.ConnectionString) { Database = databaseName, Pooling = false };
            var options = new DbContextOptionsBuilder<ConsultationsDbContext>()
                .UseNpgsql(target.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "consultations"))
                .Options;
            await using (var db = new ConsultationsDbContext(options))
                await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(migrationBefore);

            var rows = new (Guid Id, string Verification, string Subscription, string Expiry, string Expected, string? Reason)[]
            {
                (Guid.NewGuid(), "PendingReview", "Active", "now() + interval '10 days'", "Active", null),
                (Guid.NewGuid(), "PendingReview", "Active", "now() - interval '1 day'", "Suspended", "Legacy subscription expired; review"),
                (Guid.NewGuid(), "PendingReview", "Pending", "NULL", "Active", null),
                (Guid.NewGuid(), "PendingReview", "Suspended", "NULL", "Suspended", "Legacy subscription suspended; review"),
                (Guid.NewGuid(), "Rejected", "Expired", "now() - interval '5 days'", "Suspended", "Legacy subscription expired; review"),
                (Guid.NewGuid(), "Approved", "Expired", "now() - interval '5 days'", "Active", null),
                (Guid.NewGuid(), "Approved", "Suspended", "NULL", "Active", null)
            };
            var values = string.Join(",\n", rows.Select((r, i) =>
                $"('{r.Id}', '{Guid.NewGuid()}', NULL, 'LIC-MIG-{i}-{r.Id:N}', '{r.Verification}', 'Nutrition', '{r.Subscription}', {r.Expiry}, 100, true, false, now(), now())"));
            await ExecuteAsync(target.ConnectionString, $"""
                INSERT INTO consultations.consultant_profiles ("Id", "UserId", "TenantId", "SyndicateLicenseNumber", "VerificationStatus", "Specialization", "SubscriptionStatus", "SubscriptionExpiresAtUtc", "ConsultationFee", "IsAvailableForRequests", "IsDeleted", "CreatedAt", "UpdatedAt")
                VALUES {values};
                """);

            await using (var db = new ConsultationsDbContext(options))
            {
                await db.Database.MigrateAsync();
                var migrated = await db.ConsultantProfiles.AsNoTracking().ToDictionaryAsync(p => p.Id);
                foreach (var row in rows)
                {
                    Assert.Equal(row.Expected, migrated[row.Id].AccountStatus.ToString());
                    Assert.Equal(row.Reason, migrated[row.Id].StatusReason);
                    Assert.NotNull(migrated[row.Id].StatusChangedAtUtc);
                }
            }

            await using var connection = new NpgsqlConnection(target.ConnectionString);
            await connection.OpenAsync();
            await using var columns = new NpgsqlCommand(
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'consultations' AND table_name = 'consultant_profiles' AND column_name IN ('SubscriptionStatus', 'SubscriptionExpiresAtUtc')",
                connection);
            Assert.Equal(0L, (long)(await columns.ExecuteScalarAsync())!);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecuteAsync(server.ConnectionString, $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)");
        }
    }

    private static AdminConsultantEndpoints.ProvisionConsultantRequest Provision(string suffix, decimal? commission)
        => new(
            $"payout.consultant.{suffix}@erp.local",
            ScenarioHelper.RandomPhone(),
            "Password123!",
            $"Payout Consultant {suffix}",
            $"LIC-PAY-{suffix}",
            ConsultationSpecialization.Nutrition,
            500m,
            Reason: "Payout tests",
            CommissionPercent: commission);

    private static async Task<(ConsultantEndpoints.ConsultantResponse Profile, HttpClient Client)> ProvisionAsync(ScenarioHelper s, HttpClient sa, decimal commission, string? suffix = null)
    {
        suffix ??= Guid.NewGuid().ToString("N")[..10];
        var profile = await ReadAsync<ConsultantEndpoints.ConsultantResponse>(
            await sa.PostAsJsonAsync($"{Admin}/consultants", Provision(suffix, commission), TestAuthHelper.JsonOptions), HttpStatusCode.Created);
        return (profile, await s.LoginAsync($"payout.consultant.{suffix}@erp.local"));
    }

    private static Task<HttpResponseMessage> SetRate(HttpClient client, Guid profileId, decimal percent, DateTimeOffset? from = null)
        => client.PutAsJsonAsync($"{Admin}/consultants/{profileId}/commission", new ConsultantPayoutEndpoints.SetCommissionRateRequest(percent, from, "Agreed rate"), TestAuthHelper.JsonOptions);

    private static async Task AdjustAsync(HttpClient sa, Guid profileId, decimal amount)
        => await ReadAsync<ConsultantPayoutEndpoints.LedgerEntryResponse>(await sa.PostAsJsonAsync($"{Admin}/consultants/{profileId}/ledger-adjustments",
            new ConsultantPayoutEndpoints.LedgerAdjustmentRequest(amount, "Opening balance"), TestAuthHelper.JsonOptions), HttpStatusCode.Created);

    private static async Task<ConsultantPayoutEndpoints.PayoutAccountResponse> SetAccountAsync(HttpClient consultant, string holder, string number)
        => await ReadAsync<ConsultantPayoutEndpoints.PayoutAccountResponse>(await consultant.PutAsJsonAsync($"{Me}/payout-account",
            new ConsultantPayoutEndpoints.SetPayoutAccountRequest(PayoutMethod.BankAccount, holder, number, "National Bank"), TestAuthHelper.JsonOptions));

    private static async Task<Guid> RequestAndAcceptAsync(HttpClient patient, HttpClient consultant, Guid profileId)
    {
        var consultation = await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await patient.PostAsJsonAsync("/api/v1/consultations",
            new ConsultationEndpoints.CreateConsultationRequest(profileId, "Diet question", true), TestAuthHelper.JsonOptions), HttpStatusCode.Created);
        await ReadAsync<ConsultationEndpoints.ConsultationResponse>(await consultant.PostAsJsonAsync($"/api/v1/consultations/{consultation.Id}/accept",
            new ConsultationEndpoints.AcceptConsultationRequest(), TestAuthHelper.JsonOptions));
        return consultation.Id;
    }

    private static Task<HttpResponseMessage> Checkout(HttpClient patient, Guid consultationId, decimal amount)
        => patient.PostAsJsonAsync("/api/v1/core/payments/checkout", new PaymentEndpoints.PaymentCheckoutRequest(consultationId, amount), TestAuthHelper.JsonOptions);

    private static async Task CompleteAsync(HttpClient consultant, Guid consultationId)
        => Assert.Equal(HttpStatusCode.OK, (await consultant.PostAsJsonAsync($"/api/v1/consultations/{consultationId}/prescriptions",
            new ConsultationEndpoints.IssuePrescriptionRequest("Diet plan", [new ConsultationEndpoints.CreatePrescriptionItemRequest("Medication", null, "Vitamin D 1000 IU", "1 capsule", "Daily", "30 days")]),
            TestAuthHelper.JsonOptions)).StatusCode);

    private static async Task<IReadOnlyList<NotificationEndpoints.NotificationResponse>> NotificationsAsync(HttpClient client)
        => (await client.GetFromJsonAsync<PagedResult<NotificationEndpoints.NotificationResponse>>("/api/v1/core/notifications?pageNumber=1&pageSize=100", TestAuthHelper.JsonOptions))!.Items;

    private static PayoutOptions PayoutOptionsOf(IServiceProvider services) => services.GetRequiredService<IOptions<PayoutOptions>>().Value;

    // The weekly run k weeks after the next real one, two hours after its scheduled time; each test uses its own weeks.
    private static DateTimeOffset WeeksAhead(int weeks, PayoutOptions options)
        => PayoutSchedule.Next(DateTimeOffset.UtcNow, options).RunAtUtc.AddDays(7 * weeks).AddHours(2);

    private static PayoutPeriod PeriodContaining(DateTimeOffset moment, PayoutOptions options)
    {
        var next = PayoutSchedule.Next(moment, options);
        return moment < next.WeekEndUtc ? next : PayoutSchedule.Next(next.RunAtUtc.AddHours(2), options);
    }

    private static async Task<PayoutRunResult> RunAsync(IServiceProvider services, DateTimeOffset now)
    {
        using var scope = services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ConsultantPayoutRunner>().RunAsync(now, CancellationToken.None);
    }

    private Task<List<ConsultantPayout>> PayoutsOfAsync(Guid consultantUserId)
        => WithCoreDbAsync(db => db.ConsultantPayouts.AsNoTracking().Where(p => p.ConsultantUserId == consultantUserId).OrderBy(p => p.CreatedAt).ToListAsync());

    private async Task<bool> AuditExistsAsync(AuditActionType action, string? entityId, string? newValuesContains = null)
    {
        var rows = await WithCoreDbAsync(db => db.AuditLogs.AsNoTracking()
            .Where(a => a.ActionType == action && (entityId == null || a.EntityId == entityId))
            .Select(a => a.NewValuesJson)
            .ToListAsync());
        return rows.Any(json => newValuesContains == null || (json ?? string.Empty).Contains(newValuesContains, StringComparison.Ordinal));
    }

    private async Task<T> WithCoreDbAsync<T>(Func<CoreDbContext, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<CoreDbContext>());
    }

    private async Task<T> WithConsultationsDbAsync<T>(Func<ConsultationsDbContext, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>());
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {(int)expected}, got {(int)response.StatusCode}: {body}");
        return System.Text.Json.JsonSerializer.Deserialize<T>(body, TestAuthHelper.JsonOptions)!;
    }

    private static IConfiguration Config(Dictionary<string, string?> values) => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static string Flatten(Exception ex)
    {
        var messages = new List<string>();
        for (var current = ex; current is not null; current = current.InnerException)
            messages.Add(current.Message);
        if (ex is AggregateException aggregate)
            messages.AddRange(aggregate.Flatten().InnerExceptions.Select(e => e.Message));
        return string.Join(" | ", messages);
    }

    private static async Task ExecuteAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private enum ScriptedOutcome
    {
        Decline,
        Throw
    }

    // Declines or fails (unknown outcome) the payouts of chosen account holders; every other payout succeeds.
    private sealed class ScriptedPayoutGateway : IPayoutGateway
    {
        private readonly ConcurrentDictionary<string, ScriptedOutcome> _outcomes = new();

        public string ProviderName => "ScriptedPayoutGateway";

        public void Script(string holderName, ScriptedOutcome outcome) => _outcomes[holderName] = outcome;

        public Task<PayoutResult> CreatePayoutAsync(PayoutRequest request, CancellationToken ct = default)
            => _outcomes.TryGetValue(request.HolderName, out var outcome)
                ? outcome == ScriptedOutcome.Decline
                    ? Task.FromResult(new PayoutResult(PayoutOutcome.Declined, null, "insufficient_details"))
                    : throw new TimeoutException("The payout provider did not answer.")
                : Task.FromResult(new PayoutResult(PayoutOutcome.Paid, $"scripted_{request.IdempotencyKey}", null));
    }
}
