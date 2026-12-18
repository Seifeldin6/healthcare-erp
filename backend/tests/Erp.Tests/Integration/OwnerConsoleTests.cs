using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Endpoints;
using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.OwnerConsole;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Exports;
using Erp.SharedKernel.Pagination;
using Erp.Tests.Fixtures;
using Erp.Tests.Helpers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Erp.Tests.Integration;

[Collection("IntegrationTests")]
public class OwnerConsoleTests
{
    private const string Console = "/api/v1/admin/console";

    private readonly ErpTestWebApplicationFactory _factory;

    public OwnerConsoleTests(ErpTestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Subscribers_ListTenantsAndConsultants_WithStatusModulesExpiryPaymentActivity_FiltersAndSecurity()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var (name, suffix) = await TenantNameAsync(tenant.TenantId);

        // A payment for one month of HospitalBookings extends the legacy 30-day end by a month
        var price = await sa.PostAsJsonAsync("/api/v1/admin/billing/module-prices",
            new BillingEndpoints.SetModulePriceRequest(ModuleNames.HospitalBookings, BillingPeriod.Monthly, 2500m, "Console test price"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, price.StatusCode);
        var receivedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
        var payment = await sa.PostAsJsonAsync($"/api/v1/admin/tenants/{tenant.TenantId}/subscription/payments",
            new BillingEndpoints.RecordSubscriptionPaymentRequest(2500m, SubscriptionPaymentMethod.BankTransfer, receivedAt,
                [new BillingEndpoints.SubscriptionPaymentLineRequest(ModuleNames.HospitalBookings, BillingPeriod.Monthly)]), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, payment.StatusCode);

        var page = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?type=Tenant&search={suffix}");
        var row = Assert.Single(page.Items);
        Assert.Equal(tenant.TenantId, row.Id);
        Assert.Equal(name, row.Name);
        Assert.Equal("Tenant", row.Type);
        Assert.Equal(nameof(SubscriptionStatus.Active), row.Status);
        Assert.Equal("Enterprise", row.Plan);
        Assert.Equal(nameof(TenantType.Hospital), row.TenantType);
        var module = Assert.Single(row.Modules!);
        Assert.Equal(ModuleNames.HospitalBookings, module.Module);
        Assert.Equal(nameof(SubscriptionModuleState.Active), module.State);
        Assert.True(row.ExpiresAtUtc > DateTimeOffset.UtcNow.AddDays(55));
        Assert.Equal(2500m, row.LastPaymentAmount);
        Assert.Equal(receivedAt.ToUnixTimeSeconds(), row.LastPaymentAtUtc!.Value.ToUnixTimeSeconds());
        Assert.NotNull(row.LastActivityAtUtc);
        Assert.Equal(0, row.DaysSinceLastActivity);
        Assert.False(row.Health!.AtRisk);
        Assert.Empty(row.Health.Flags);

        // Filters: every one of them keeps or drops the tenant as expected
        await AssertTenantListedAsync(sa, $"search={suffix}&status=Active&module=HospitalBookings&plan=enterprise&expiringWithinDays=90&overdue=false&atRisk=false", tenant.TenantId, true);
        await AssertTenantListedAsync(sa, $"search={suffix}&status=Expired", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&module=Consultations", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&plan=Basic", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&expiringWithinDays=30", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&overdue=true", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&inactiveDays=1", tenant.TenantId, false);
        await AssertTenantListedAsync(sa, $"search={suffix}&atRisk=true", tenant.TenantId, false);

        // Search also matches the tenant's business contacts; wildcard characters are literal
        var contactEmail = $"owner.{suffix}@clinic-owner.example";
        var contact = await sa.PostAsJsonAsync($"{Console}/tenants/{tenant.TenantId}/contacts",
            new OwnerConsoleEndpoints.TenantContactRequest("Owner Contact", "Owner", "+201000000001", contactEmail, true), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, contact.StatusCode);
        await AssertTenantListedAsync(sa, $"search={Uri.EscapeDataString(contactEmail.ToUpperInvariant())}", tenant.TenantId, true);
        Assert.Empty((await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?search={suffix}%25")).Items);
        var withContact = Assert.Single((await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?search={suffix}")).Items);
        Assert.Equal(contactEmail, withContact.ContactEmail);

        // Sorting and paging stay in the database; both tenants appear in a name-sorted page set
        var sorted = await AllTenantRowsAsync(sa, "sort=-createdAt");
        Assert.True(sorted.FindIndex(r => r.Id == other.TenantId) < sorted.FindIndex(r => r.Id == tenant.TenantId));
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?sort=bogus"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Clinic"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Consultant&module=Consultations"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Consultant&sort=name"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?pageSize=101"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // Consultants appear with their current state (subscription guard until task 12) and their affiliation
        var consultantName = $"Console Consultant {suffix}";
        var provisioned = await sa.PostAsJsonAsync("/api/v1/admin/consultants",
            new AdminConsultantEndpoints.ProvisionConsultantRequest(
                $"console.consultant.{suffix}@erp.local", ScenarioHelper.RandomPhone(), "Password123!", consultantName, $"LIC-{suffix}",
                ConsultationSpecialization.Cardiology, 300m, SubscriptionStatus.Active, DateTimeOffset.UtcNow.AddDays(10), TenantId: tenant.TenantId, CommissionPercent: 15m),
            TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, provisioned.StatusCode);
        var consultants = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?type=Consultant&search={Uri.EscapeDataString(consultantName)}");
        var consultant = Assert.Single(consultants.Items);
        Assert.Equal("Consultant", consultant.Type);
        Assert.Equal(consultantName, consultant.Name);
        Assert.Equal(nameof(SubscriptionStatus.Active), consultant.Status);
        Assert.Equal(nameof(ConsultationSpecialization.Cardiology), consultant.Specialization);
        Assert.Equal(nameof(VerificationStatus.Approved), consultant.VerificationStatus);
        Assert.Equal(tenant.TenantId, consultant.AffiliatedTenantId);
        Assert.Equal(name, consultant.AffiliatedTenantName);
        Assert.Equal(0, consultant.ConsultationsCompletedLast30Days);
        Assert.Null(consultant.LastActivityAtUtc);
        Assert.Null(consultant.Modules);
        Assert.Null(consultant.ExpiresAtUtc);
        Assert.Equal(15m, consultant.CommissionPercent);
        Assert.Contains((await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa,
            $"{Console}/subscribers?type=Consultant&search={Uri.EscapeDataString(consultantName)}&status=Active&sort=-createdAt")).Items, r => r.Id == consultant.Id);
        // Consultants have no subscription: expiry filters and sorts, and subscription statuses, are refused for them
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Consultant&expiringWithinDays=30"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Consultant&sort=expiry"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers?type=Consultant&status=Expired"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Empty((await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa,
            $"{Console}/subscribers?type=Consultant&search={Uri.EscapeDataString(consultantName)}&inactiveDays=1")).Items);
        Assert.Empty((await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa,
            $"{Console}/subscribers?type=Consultant&search={Uri.EscapeDataString(consultantName)}&status=Suspended")).Items);

        // Pharmacies are listed only once they exist
        var pharmacies = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?type=Pharmacy");
        Assert.Equal(0, pharmacies.TotalCount);

        var summary = await GetOkAsync<OwnerConsoleEndpoints.ConsoleSummaryResponse>(sa, $"{Console}/summary");
        Assert.True(summary.Tenants.Active >= 2);
        Assert.Equal(summary.Tenants.Total, summary.Tenants.Active + summary.Tenants.Pending + summary.Tenants.Suspended + summary.Tenants.Expired);
        Assert.True(summary.Consultants.Total >= 1);
        Assert.Equal(0, summary.Pharmacies.Total);
        Assert.True(summary.Revenue.ThisMonth >= 2500m || receivedAt.Month != DateTimeOffset.UtcNow.Month);

        // Only the platform owner reads the console: tenant staff, consultants and patients are refused
        var patient = await s.RegisterPatientAsync();
        var consultantClient = await s.LoginAsync($"console.consultant.{suffix}@erp.local");
        foreach (var client in new[] { tenant.TenantAdmin.Client, tenant.Doctor.Client, tenant.Reception.Client, consultantClient, patient.Client })
        {
            foreach (var path in new[]
                     {
                         "summary", "subscribers", "subscribers/export?format=csv", $"tenants/{tenant.TenantId}",
                         $"subscribers/Tenant/{tenant.TenantId}/notes", "reports/churn?from=2026-01-01T00:00:00Z&to=2026-02-01T00:00:00Z"
                     })
                await ScenarioHelper.AssertErrorAsync(await client.GetAsync($"{Console}/{path}"), HttpStatusCode.Forbidden, "FORBIDDEN");

            await ScenarioHelper.AssertErrorAsync(await client.PostAsJsonAsync($"{Console}/subscribers/Tenant/{tenant.TenantId}/notes",
                new OwnerConsoleEndpoints.AddSubscriberNoteRequest("Mine"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
            await ScenarioHelper.AssertErrorAsync(await client.PostAsJsonAsync($"{Console}/tenants/{tenant.TenantId}/contacts",
                new OwnerConsoleEndpoints.TenantContactRequest("Mine"), TestAuthHelper.JsonOptions), HttpStatusCode.Forbidden, "FORBIDDEN");
        }

        // Sign-in stamps the account's last activity
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        Assert.NotNull(await db.Users.AsNoTracking().Where(u => u.Id == tenant.Doctor.UserId).Select(u => u.LastSignInAtUtc).SingleAsync());
    }

    [Fact]
    public async Task TenantDetail_ContactsAndAppendOnlyNotes_AreAuditedAndTenantScoped()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var saUser = await TestAuthHelper.LoginAsync(s.Root, "superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var other = await s.ProvisionTenantAsync();
        var contactsPath = $"{Console}/tenants/{tenant.TenantId}/contacts";

        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/tenants/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Console}/tenants/{Guid.NewGuid()}/contacts",
            new OwnerConsoleEndpoints.TenantContactRequest("Nobody"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "TENANT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(contactsPath,
            new OwnerConsoleEndpoints.TenantContactRequest("Bad", Email: "not-an-email"), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(contactsPath,
            new OwnerConsoleEndpoints.TenantContactRequest(" "), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        // One primary contact per tenant: a new primary replaces the old one
        var first = await CreateContactAsync(sa, contactsPath, new OwnerConsoleEndpoints.TenantContactRequest("Hospital Owner", "Owner", "+201011111111", "owner@hospital.example", true, "Signed the contract"));
        var second = await CreateContactAsync(sa, contactsPath, new OwnerConsoleEndpoints.TenantContactRequest("Finance Manager", "Accountant", null, "finance@hospital.example", true));
        var update = await sa.PutAsJsonAsync($"{contactsPath}/{first.Id}",
            new OwnerConsoleEndpoints.TenantContactRequest("Hospital Owner", "Chairman", "+201011111112", "owner@hospital.example", false, "Title changed"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal("Chairman", (await update.Content.ReadFromJsonAsync<OwnerConsoleEndpoints.TenantContactResponse>(TestAuthHelper.JsonOptions))!.Title);

        // Another tenant's path never reaches this tenant's contact
        await ScenarioHelper.AssertErrorAsync(await sa.PutAsJsonAsync($"{Console}/tenants/{other.TenantId}/contacts/{first.Id}",
            new OwnerConsoleEndpoints.TenantContactRequest("Hijack"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "CONTACT_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.DeleteAsync($"{Console}/tenants/{other.TenantId}/contacts/{first.Id}"), HttpStatusCode.NotFound, "CONTACT_NOT_FOUND");

        var temporary = await CreateContactAsync(sa, contactsPath, new OwnerConsoleEndpoints.TenantContactRequest("Temporary Contact"));
        Assert.Equal(HttpStatusCode.NoContent, (await sa.DeleteAsync($"{contactsPath}/{temporary.Id}?reason=Left%20the%20company")).StatusCode);
        await ScenarioHelper.AssertErrorAsync(await sa.DeleteAsync($"{contactsPath}/{temporary.Id}"), HttpStatusCode.NotFound, "CONTACT_NOT_FOUND");

        // Notes: append-only, SuperAdmin only, for existing subscribers
        var notesPath = $"{Console}/subscribers/Tenant/{tenant.TenantId}/notes";
        var note = await sa.PostAsJsonAsync(notesPath, new OwnerConsoleEndpoints.AddSubscriberNoteRequest("Called about the yearly renewal; will pay next week."), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, note.StatusCode);
        var created = (await note.Content.ReadFromJsonAsync<OwnerConsoleEndpoints.SubscriberNoteResponse>(TestAuthHelper.JsonOptions))!;
        Assert.Equal(saUser.UserId, created.AuthorUserId);
        Assert.False(string.IsNullOrEmpty(created.AuthorName));
        var correction = await sa.PostAsJsonAsync($"{Console}/subscribers/tenant/{tenant.TenantId}/notes",
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest("Correction: will pay next month."), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, correction.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync(notesPath,
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest(new string('x', SubscriberNote.MaxBodyLength + 1)), TestAuthHelper.JsonOptions), HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Console}/subscribers/Tenant/{Guid.NewGuid()}/notes",
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest("Ghost"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "SUBSCRIBER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Console}/subscribers/Pharmacy/{tenant.TenantId}/notes",
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest("No pharmacies yet"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "SUBSCRIBER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.PostAsJsonAsync($"{Console}/subscribers/Consultant/{tenant.Doctor.UserId}/notes",
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest("A doctor is not a consultant subscriber"), TestAuthHelper.JsonOptions), HttpStatusCode.NotFound, "SUBSCRIBER_NOT_FOUND");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers/Unknown/{tenant.TenantId}/notes"), HttpStatusCode.NotFound, "SUBSCRIBER_NOT_FOUND");

        var notes = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberNoteResponse>>(sa, $"{notesPath}?pageSize=10");
        Assert.Equal(2, notes.TotalCount);
        Assert.StartsWith("Correction", notes.Items[0].Body);
        Assert.Equal(0, (await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberNoteResponse>>(sa, $"{Console}/subscribers/Tenant/{other.TenantId}/notes")).TotalCount);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var updateError = await Assert.ThrowsAnyAsync<Exception>(() =>
                db.SubscriberNotes.Where(n => n.Id == created.Id).ExecuteUpdateAsync(setters => setters.SetProperty(n => n.Body, "Rewritten")));
            Assert.Contains("append-only", updateError.Message);
            var deleteError = await Assert.ThrowsAnyAsync<Exception>(() => db.SubscriberNotes.Where(n => n.Id == created.Id).ExecuteDeleteAsync());
            Assert.Contains("append-only", deleteError.Message);

            var actions = await db.AuditLogs.AsNoTracking()
                .Where(a => a.TenantId == tenant.TenantId && a.UserId == saUser.UserId)
                .Select(a => a.ActionType)
                .ToListAsync();
            Assert.Equal(3, actions.Count(a => a == AuditActionType.CreateTenantContact));
            Assert.Contains(AuditActionType.UpdateTenantContact, actions);
            Assert.Contains(AuditActionType.DeleteTenantContact, actions);
            Assert.Equal(2, actions.Count(a => a == AuditActionType.AddSubscriberNote));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.EntityId == temporary.Id.ToString() && a.ActionType == AuditActionType.DeleteTenantContact && a.Reason == "Left the company"));
        }

        // The detail page: profile, contacts, branches, staff counts, subscription, payments, 12 months of usage, notes
        var detail = await GetOkAsync<OwnerConsoleEndpoints.TenantConsoleDetailResponse>(sa, $"{Console}/tenants/{tenant.TenantId}");
        Assert.Equal(tenant.TenantId, detail.Profile.Id);
        Assert.Equal(nameof(SubscriptionStatus.Active), detail.Profile.Status);
        Assert.Equal(2, detail.Contacts.Count);
        Assert.Equal(second.Id, Assert.Single(detail.Contacts, c => c.IsPrimary).Id);
        var branch = Assert.Single(detail.Branches);
        Assert.Equal(tenant.CenterId, branch.Id);
        Assert.True(branch.IsActive);
        Assert.Equal(1, detail.StaffCounts.Single(c => c.Role == nameof(UserRole.TenantAdmin)).Active);
        Assert.Equal(2, detail.StaffCounts.Single(c => c.Role == nameof(UserRole.Doctor)).Active);
        Assert.Equal(1, detail.StaffCounts.Single(c => c.Role == nameof(UserRole.Nurse)).Active);
        Assert.Equal(1, detail.StaffCounts.Single(c => c.Role == nameof(UserRole.Reception)).Active);
        Assert.DoesNotContain(detail.StaffCounts, c => c.Role == nameof(UserRole.Patient));
        Assert.Equal(ModuleNames.HospitalBookings, Assert.Single(detail.Subscription.Modules).Module);
        Assert.Equal(0, detail.Payments.TotalCount);
        Assert.Equal(12, detail.Usage.Count);
        Assert.Equal(DateTimeOffset.UtcNow.ToString("yyyy-MM"), detail.Usage[^1].Month);
        Assert.Equal(2, detail.NotesTotal);
        Assert.Equal(2, detail.Notes.Count);

        // A deactivated staff account is counted as inactive
        var deactivate = await sa.PatchAsJsonAsync($"/api/v1/admin/users/{tenant.SecondDoctor.UserId}/status",
            new AdminEndpoints.UpdateAccountStatusRequest(false, "Left"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var afterDeactivation = await GetOkAsync<OwnerConsoleEndpoints.TenantConsoleDetailResponse>(sa, $"{Console}/tenants/{tenant.TenantId}");
        var doctors = afterDeactivation.StaffCounts.Single(c => c.Role == nameof(UserRole.Doctor));
        Assert.Equal((1, 1), (doctors.Active, doctors.Inactive));
    }

    [Fact]
    public async Task UsageSnapshot_FeedsMonthlyUsage_AndHealthFlagsInactiveOverdueAndDroppingTenants()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var busy = await s.ProvisionTenantAsync();
        var dropping = await s.ProvisionTenantAsync();
        var overdue = await s.ProvisionTenantAsync();
        var quiet = await s.ProvisionTenantAsync();
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(busy.TenantAdmin.Client, busy, busy.Doctor.UserId, 1);
        await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        using (var scope = _factory.Services.CreateScope())
        {
            var runner = scope.ServiceProvider.GetRequiredService<TenantUsageSnapshotRunner>();
            await runner.RunOnceAsync(now, CancellationToken.None);
            Assert.True(await runner.SnapshotDayAsync(today.AddDays(-1), now, CancellationToken.None));
            Assert.Equal(0, await runner.RunOnceAsync(now, CancellationToken.None));
            Assert.True(await runner.SnapshotDayAsync(today, now, CancellationToken.None));

            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            Assert.True(await db.TenantUsageDaily.AnyAsync(u => u.TenantId == quiet.TenantId && u.UsageDate == today.AddDays(-1)));
            var busyToday = await db.TenantUsageDaily.AsNoTracking().SingleAsync(u => u.TenantId == busy.TenantId && u.UsageDate == today);
            Assert.Equal(1, busyToday.BookingsCreated);
            Assert.Equal(5, busyToday.SignIns);
            Assert.Equal(5, busyToday.ActiveStaffUsers);
            Assert.Equal(0, busyToday.VisitsCompleted);

            // Usage fell from 100 in the previous 30 days to 10 in the last 30 days (-90 %)
            await db.TenantUsageDaily.Where(u => u.TenantId == dropping.TenantId).ExecuteDeleteAsync();
            for (var d = 36; d <= 45; d++)
                db.TenantUsageDaily.Add(TenantUsageDaily.Create(dropping.TenantId, today.AddDays(-d), 2, 10, 0, 0, 0, 0, now));
            db.TenantUsageDaily.Add(TenantUsageDaily.Create(dropping.TenantId, today.AddDays(-5), 1, 10, 0, 0, 0, 0, now));
            await db.SaveChangesAsync();

            // Nobody of the quiet tenant signed in for 30 days
            var monthAgo = now.AddDays(-30);
            await db.Users.Where(u => u.TenantId == quiet.TenantId).ExecuteUpdateAsync(setters => setters.SetProperty(u => u.LastSignInAtUtc, monthAgo));
        }

        // The overdue tenant's module ended 40 days ago (deprecated adapter: Expired with an end date)
        var expire = await sa.PatchAsJsonAsync($"/api/v1/admin/tenants/{overdue.TenantId}/subscription",
            new AdminEndpoints.UpdateTenantSubscriptionRequest(SubscriptionStatus.Expired, null, now.AddDays(-40), "Not renewed"), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.OK, expire.StatusCode);

        var detail = await GetOkAsync<OwnerConsoleEndpoints.TenantConsoleDetailResponse>(sa, $"{Console}/tenants/{busy.TenantId}");
        var month = detail.Usage[^1];
        Assert.Equal(1, month.BookingsCreated);
        Assert.Equal(5, month.SignIns);
        Assert.Equal(5, month.PeakActiveStaffUsers);
        Assert.True(month.DaysRecorded >= 1);
        Assert.False(detail.Health.AtRisk);

        var droppingRow = await SingleTenantRowAsync(sa, dropping.TenantId);
        Assert.True(droppingRow.Health!.AtRisk);
        Assert.Contains(HealthFlags.UsageDropping, droppingRow.Health.Flags);
        Assert.DoesNotContain(HealthFlags.Inactive, droppingRow.Health.Flags);
        Assert.DoesNotContain(HealthFlags.Overdue, droppingRow.Health.Flags);
        Assert.Equal(-90.0m, droppingRow.Health.UsageTrendPercent);
        Assert.Equal((10, 100), (droppingRow.Health.UsageLast30Days, droppingRow.Health.UsagePrevious30Days));

        var overdueRow = await SingleTenantRowAsync(sa, overdue.TenantId);
        Assert.Equal(nameof(SubscriptionStatus.Expired), overdueRow.Status);
        Assert.Contains(HealthFlags.Overdue, overdueRow.Health!.Flags);
        Assert.Equal(1, overdueRow.Health.OverdueModules);
        Assert.True(overdueRow.Health.AtRisk);

        var quietRow = await SingleTenantRowAsync(sa, quiet.TenantId);
        Assert.Contains(HealthFlags.Inactive, quietRow.Health!.Flags);
        Assert.Equal(30, quietRow.DaysSinceLastActivity);
        Assert.True(quietRow.Health.AtRisk);

        var busyRow = await SingleTenantRowAsync(sa, busy.TenantId);
        Assert.False(busyRow.Health!.AtRisk);
        Assert.Contains(HealthFlags.RenewalDue, busyRow.Health.Flags);

        // The SQL filters agree with the flags
        var atRisk = await AllTenantRowsAsync(sa, "atRisk=true");
        Assert.Contains(atRisk, r => r.Id == dropping.TenantId);
        Assert.Contains(atRisk, r => r.Id == overdue.TenantId);
        Assert.Contains(atRisk, r => r.Id == quiet.TenantId);
        Assert.DoesNotContain(atRisk, r => r.Id == busy.TenantId);
        Assert.Contains(await AllTenantRowsAsync(sa, "atRisk=false"), r => r.Id == busy.TenantId);
        Assert.Contains(await AllTenantRowsAsync(sa, "overdue=true"), r => r.Id == overdue.TenantId);
        var inactive = await AllTenantRowsAsync(sa, "inactiveDays=20");
        Assert.Contains(inactive, r => r.Id == quiet.TenantId);
        Assert.DoesNotContain(inactive, r => r.Id == busy.TenantId);
        Assert.Contains(await AllTenantRowsAsync(sa, "status=Expired"), r => r.Id == overdue.TenantId);

        var summary = await GetOkAsync<OwnerConsoleEndpoints.ConsoleSummaryResponse>(sa, $"{Console}/summary");
        Assert.True(summary.Tenants.AtRisk >= 3);
        Assert.True(summary.Tenants.WithOverdueModules >= 1);
        Assert.True(summary.Tenants.Inactive >= 1);
    }

    [Fact]
    public async Task ChurnReport_CountsLogoAndRevenueChurnPerMonth_AndExports()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var churned = await s.ProvisionTenantAsync();
        var retained = await s.ProvisionTenantAsync();

        // Both subscribed since mid-2018 (far from every other test's dates); one stopped paying in March 2019
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var activated = new DateTimeOffset(2018, 6, 1, 0, 0, 0, TimeSpan.Zero);
            var churnedSubscription = await db.TenantSubscriptions.Where(x => x.TenantId == churned.TenantId).Select(x => x.Id).SingleAsync();
            var retainedSubscription = await db.TenantSubscriptions.Where(x => x.TenantId == retained.TenantId).Select(x => x.Id).SingleAsync();
            var paidThrough = new DateTimeOffset(2019, 3, 8, 0, 0, 0, TimeSpan.Zero);
            await db.TenantSubscriptionModules.Where(m => m.TenantSubscriptionId == churnedSubscription).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.ActivatedAtUtc, activated)
                .SetProperty(m => m.PaidThroughUtc, paidThrough)
                .SetProperty(m => m.ManualPaidThroughUtc, paidThrough)
                .SetProperty(m => m.IsLegacyOpenEnded, false)
                .SetProperty(m => m.State, SubscriptionModuleState.Expired)
                .SetProperty(m => m.AgreedPrice, 300m)
                .SetProperty(m => m.BillingPeriod, BillingPeriod.Monthly));
            var future = DateTimeOffset.UtcNow.AddDays(200);
            await db.TenantSubscriptionModules.Where(m => m.TenantSubscriptionId == retainedSubscription).ExecuteUpdateAsync(setters => setters
                .SetProperty(m => m.ActivatedAtUtc, activated)
                .SetProperty(m => m.PaidThroughUtc, future)
                .SetProperty(m => m.ManualPaidThroughUtc, future)
                .SetProperty(m => m.IsLegacyOpenEnded, false)
                .SetProperty(m => m.State, SubscriptionModuleState.Active)
                .SetProperty(m => m.AgreedPrice, 1200m)
                .SetProperty(m => m.BillingPeriod, BillingPeriod.Yearly));
        }

        var report = await GetOkAsync<OwnerConsoleEndpoints.ChurnReportResponse>(sa, $"{Console}/reports/churn?from=2019-01-01T00:00:00Z&to=2019-05-01T00:00:00Z");
        Assert.Equal(new[] { "2019-01", "2019-02", "2019-03", "2019-04" }, report.Months.Select(m => m.Month).ToArray());
        Assert.Equal(30, report.ChurnAfterDays);
        Assert.All(report.Months, m => Assert.True(m.IsFinal));

        var january = report.Months[0];
        Assert.Equal((2, 0), (january.SubscribedAtStart, january.Churned));
        Assert.Equal(400m, january.MonthlyIncomeAtStart);

        // The module ended on 8 March, read-only after the 7-day grace period: churned in March
        var march = report.Months[2];
        Assert.Equal((2, 1), (march.SubscribedAtStart, march.Churned));
        Assert.Equal(50.0m, march.LogoChurnRatePercent);
        Assert.Equal(300m, march.ChurnedMonthlyIncome);
        Assert.Equal(75.0m, march.RevenueChurnRatePercent);

        var april = report.Months[3];
        Assert.Equal((1, 0), (april.SubscribedAtStart, april.Churned));
        Assert.Equal(0m, april.LogoChurnRatePercent);
        Assert.Equal(1, report.TotalChurned);
        Assert.Equal(300m, report.TotalChurnedMonthlyIncome);

        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/reports/churn"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/reports/churn?from=2019-05-01T00:00:00Z&to=2019-01-01T00:00:00Z"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/reports/churn?from=2018-01-01T00:00:00Z&to=2019-06-01T00:00:00Z"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");

        var csv = await sa.GetAsync($"{Console}/reports/churn/export?format=csv&from=2019-01-01T00:00:00Z&to=2019-05-01T00:00:00Z");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        var lines = (await csv.Content.ReadAsStringAsync()).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(5, lines.Length);
        Assert.StartsWith("Month,SubscribedAtStart,Churned", lines[0]);
        var marchCells = lines[3].Split(',');
        Assert.Equal(new[] { "2019-03", "2", "1" }, marchCells[..3]);
        Assert.Equal(50m, decimal.Parse(marchCells[3], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(300m, decimal.Parse(marchCells[5], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(75m, decimal.Parse(marchCells[6], System.Globalization.CultureInfo.InvariantCulture));
        var xlsx = await sa.GetAsync($"{Console}/reports/churn/export?format=xlsx&from=2019-01-01T00:00:00Z&to=2019-05-01T00:00:00Z");
        Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
        Assert.Contains("2019-03", XlsxText(await xlsx.Content.ReadAsByteArrayAsync()));
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/reports/churn/export?format=pdf&from=2019-01-01T00:00:00Z&to=2019-05-01T00:00:00Z"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        var summary = await GetOkAsync<OwnerConsoleEndpoints.ConsoleSummaryResponse>(sa, $"{Console}/summary");
        Assert.Equal(DateTimeOffset.UtcNow.AddMonths(-1).ToString("yyyy-MM"), summary.PreviousMonthChurn.Month);
    }

    [Fact]
    public async Task SubscriberExports_AreCsvAndXlsx_Audited_AndRefusedAboveTheRowLimit()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var saUser = await TestAuthHelper.LoginAsync(s.Root, "superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        await s.ProvisionTenantAsync();
        var (name, suffix) = await TenantNameAsync(tenant.TenantId);

        // A contact name that a spreadsheet would run as a formula is neutralized in CSV and stored as text in XLSX
        var contact = await sa.PostAsJsonAsync($"{Console}/tenants/{tenant.TenantId}/contacts",
            new OwnerConsoleEndpoints.TenantContactRequest("=HYPERLINK(\"http://evil.example\",\"x\")", IsPrimary: true), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, contact.StatusCode);

        var csvResponse = await sa.GetAsync($"{Console}/subscribers/export?search={suffix}");
        Assert.Equal(HttpStatusCode.OK, csvResponse.StatusCode);
        Assert.Equal("text/csv", csvResponse.Content.Headers.ContentType!.MediaType);
        var disposition = csvResponse.Content.Headers.ContentDisposition!;
        Assert.EndsWith(".csv", (disposition.FileNameStar ?? disposition.FileName)!.Trim('"'), StringComparison.Ordinal);
        var csv = Encoding.UTF8.GetString(await csvResponse.Content.ReadAsByteArrayAsync());
        Assert.StartsWith("﻿Type,Id,Name,Status", csv);
        Assert.Contains(name, csv);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil.example\"\",\"\"x\"\")\"", csv);
        Assert.Equal(2, csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);

        var xlsxResponse = await sa.GetAsync($"{Console}/subscribers/export?format=xlsx&search={suffix}");
        Assert.Equal(HttpStatusCode.OK, xlsxResponse.StatusCode);
        Assert.Equal(TabularFormats.ContentType(TabularFormat.Xlsx), xlsxResponse.Content.Headers.ContentType!.MediaType);
        var bytes = await xlsxResponse.Content.ReadAsByteArrayAsync();
        var sheet = XlsxText(bytes);
        Assert.Contains(name, sheet);
        Assert.Contains("=HYPERLINK", sheet);
        Assert.DoesNotContain("<f>", sheet);

        var consultants = await sa.GetAsync($"{Console}/subscribers/export?type=Consultant&format=xlsx");
        Assert.Equal(HttpStatusCode.OK, consultants.StatusCode);
        await ScenarioHelper.AssertErrorAsync(await sa.GetAsync($"{Console}/subscribers/export?format=pdf"), HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var exports = await db.AuditLogs.AsNoTracking()
                .Where(a => a.UserId == saUser.UserId && a.ActionType == AuditActionType.ExportConsoleData && a.EntityId == "subscribers")
                .Select(a => a.NewValuesJson!)
                .ToListAsync();
            Assert.Contains(exports, j => j.Contains(suffix) && j.Contains("\"Xlsx\""));
            Assert.Contains(exports, j => j.Contains(suffix) && j.Contains("\"Csv\""));
        }

        // Above Console:MaxExportRows the export is refused instead of truncated
        var limited = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.Configure<OwnerConsoleOptions>(o => o.MaxExportRows = 1)));
        var limitedClient = TestAuthHelper.CreateAuthenticatedClient(limited, (await TestAuthHelper.LoginAsync(limited.CreateClient(), "superadmin@erp.local")).AccessToken);
        await ScenarioHelper.AssertErrorAsync(await limitedClient.GetAsync($"{Console}/subscribers/export"), HttpStatusCode.BadRequest, "EXPORT_TOO_LARGE");
        Assert.Equal(HttpStatusCode.OK, (await limitedClient.GetAsync($"{Console}/subscribers/export?search={suffix}")).StatusCode);
    }

    [Fact]
    public async Task ConsoleResponsesAndExports_NeverContainPatientPersonalOrClinicalData()
    {
        var s = new ScenarioHelper(_factory);
        var sa = await s.LoginAsync("superadmin@erp.local");
        var tenant = await s.ProvisionTenantAsync();
        var (_, suffix) = await TenantNameAsync(tenant.TenantId);
        var patient = await s.RegisterPatientAsync();
        var slots = await ScenarioHelper.CreateSlotsAsync(tenant.TenantAdmin.Client, tenant, tenant.Doctor.UserId, 1);
        var booking = await ScenarioHelper.BookOnlineAsync(patient.Client, slots[0].Id);

        string patientName, patientEmail, patientPhone, nationalId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == patient.UserId);
            (patientName, patientEmail, patientPhone) = (user.FullName, user.Email, user.PhoneNumber);
            nationalId = await ScenarioHelper.NationalIdOfAsync(_factory.Services, patient.PatientId);
            var runner = scope.ServiceProvider.GetRequiredService<TenantUsageSnapshotRunner>();
            Assert.True(await runner.SnapshotDayAsync(DateOnly.FromDateTime(DateTime.UtcNow), DateTimeOffset.UtcNow, CancellationToken.None));
        }

        var note = await sa.PostAsJsonAsync($"{Console}/subscribers/Tenant/{tenant.TenantId}/notes",
            new OwnerConsoleEndpoints.AddSubscriberNoteRequest("Asked for a demo of the inpatient module."), TestAuthHelper.JsonOptions);
        Assert.Equal(HttpStatusCode.Created, note.StatusCode);

        var bodies = new List<string>();
        foreach (var path in new[]
                 {
                     "summary", $"subscribers?search={suffix}", "subscribers?pageSize=100", "subscribers?type=Consultant&pageSize=100",
                     $"tenants/{tenant.TenantId}", $"subscribers/Tenant/{tenant.TenantId}/notes",
                     "reports/churn?from=2026-01-01T00:00:00Z&to=2026-12-31T00:00:00Z"
                 })
        {
            var response = await sa.GetAsync($"{Console}/{path}");
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(response.IsSuccessStatusCode, $"{path}: {text}");
            bodies.Add(text);
        }

        foreach (var path in new[] { "subscribers/export", "subscribers/export?type=Consultant", "reports/churn/export?from=2026-01-01T00:00:00Z&to=2026-12-31T00:00:00Z" })
        {
            var csv = await sa.GetAsync($"{Console}/{path}");
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
            bodies.Add(await csv.Content.ReadAsStringAsync());
            var xlsx = await sa.GetAsync($"{Console}/{path}{(path.Contains('?') ? "&" : "?")}format=xlsx");
            Assert.Equal(HttpStatusCode.OK, xlsx.StatusCode);
            bodies.Add(XlsxText(await xlsx.Content.ReadAsByteArrayAsync()));
        }

        // The tenant's own usage shows the booking as a count only
        Assert.Contains(bodies, b => b.Contains("\"bookingsCreated\":1"));
        foreach (var body in bodies)
        {
            foreach (var secret in new[] { patientName, patientEmail, patientPhone, patientPhone.TrimStart('+'), nationalId, patient.PatientId.ToString(), patient.UserId.ToString(), booking.Id.ToString() })
                Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void ConsoleContracts_HaveNoPatientOrClinicalFields()
    {
        var forbidden = new[] { "Patient", "NationalId", "Diagnos", "Prescription", "Complaint", "Symptom", "DateOfBirth", "BloodType", "Allerg", "Clinical", "Vital" };
        var roots = typeof(OwnerConsoleEndpoints).GetNestedTypes(BindingFlags.Public)
            .Where(t => t.Name.EndsWith("Response", StringComparison.Ordinal) || t.Name.EndsWith("Row", StringComparison.Ordinal))
            .ToList();
        Assert.Contains(typeof(OwnerConsoleEndpoints.TenantConsoleDetailResponse), roots);
        Assert.Contains(typeof(OwnerConsoleEndpoints.SubscriberRow), roots);

        var seen = new HashSet<Type>();
        var queue = new Queue<Type>(roots);
        while (queue.Count > 0)
        {
            var type = queue.Dequeue();
            if (!seen.Add(type))
                continue;

            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                Assert.DoesNotContain(forbidden, f => property.Name.Contains(f, StringComparison.OrdinalIgnoreCase));
                foreach (var candidate in new[] { property.PropertyType }.Concat(property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments() : []))
                {
                    var inner = Nullable.GetUnderlyingType(candidate) ?? candidate;
                    if (inner.Namespace?.StartsWith("Erp.", StringComparison.Ordinal) == true && !inner.IsEnum)
                        queue.Enqueue(inner);
                    if (inner.IsGenericType)
                    {
                        foreach (var argument in inner.GetGenericArguments().Where(a => a.Namespace?.StartsWith("Erp.", StringComparison.Ordinal) == true))
                            queue.Enqueue(argument);
                    }
                }
            }
        }

        Assert.Contains(typeof(BillingEndpoints.SubscriptionPaymentResponse), seen);
        Assert.Contains(typeof(TenantHealth), seen);
    }

    [Fact]
    public async Task TabularExporter_EscapesFormulas_QuotesCsv_AndWritesAValidWorkbook()
    {
        var exporter = new TabularExporter();
        var table = new TabularTable(
            "Report: [Q1]/2026 with a very long name that is cut",
            ["Text", "Number", "Negative", "Flag", "When", "Day", "Empty"],
            [
                ["=1+1", 12.5m, -5, true, new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.FromHours(2)), new DateOnly(2026, 3, 1), null],
                ["+cmd", 0, -1.25m, false, null, null, null],
                ["-2", 1L, 0, null, null, null, null],
                ["@SUM(A1)", null, null, null, null, null, null],
                ["\tTabbed", null, null, null, null, null, null],
                ["Comma, \"quoted\"\nline", null, null, null, null, null, null],
                ["Arabic مستشفى \u0001control", null, null, null, null, null, null]
            ]);

        using var csvStream = new MemoryStream();
        await exporter.WriteCsvAsync(table, csvStream);
        var csvBytes = csvStream.ToArray();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csvBytes[..3]);
        var lines = Encoding.UTF8.GetString(csvBytes[3..]).Split("\r\n");
        Assert.Equal("Text,Number,Negative,Flag,When,Day,Empty", lines[0]);
        Assert.Equal("'=1+1,12.5,-5,true,2026-03-01T08:00:00Z,2026-03-01,", lines[1]);
        Assert.Equal("'+cmd,0,-1.25,false,,,", lines[2]);
        Assert.Equal("'-2,1,0,,,,", lines[3]);
        Assert.Equal("'@SUM(A1),,,,,,", lines[4]);
        Assert.Equal("'\tTabbed,,,,,,", lines[5]);
        Assert.Equal("\"Comma, \"\"quoted\"\"", lines[6].Split('\n')[0]);

        using var xlsxStream = new MemoryStream();
        await exporter.WriteXlsxAsync(table, xlsxStream);
        using var zip = new ZipArchive(new MemoryStream(xlsxStream.ToArray()), ZipArchiveMode.Read);
        foreach (var part in new[] { "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/worksheets/sheet1.xml" })
            Assert.NotNull(zip.GetEntry(part));

        XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        var workbook = XDocument.Load(zip.GetEntry("xl/workbook.xml")!.Open());
        var sheetName = workbook.Descendants(ns + "sheet").Single().Attribute("name")!.Value;
        Assert.True(sheetName.Length <= 31);
        Assert.DoesNotContain(sheetName, c => c is '[' or ']' or ':' or '/');

        var sheet = XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var rows = sheet.Descendants(ns + "row").ToList();
        Assert.Equal(8, rows.Count);
        Assert.All(rows[0].Elements(ns + "c"), c => Assert.Equal("1", c.Attribute("s")!.Value));
        var a2 = rows[1].Elements(ns + "c").First();
        Assert.Equal("A2", a2.Attribute("r")!.Value);
        Assert.Equal("inlineStr", a2.Attribute("t")!.Value);
        Assert.Equal("=1+1", a2.Value);
        Assert.Empty(sheet.Descendants(ns + "f"));
        var b2 = rows[1].Elements(ns + "c").ElementAt(1);
        Assert.Null(b2.Attribute("t"));
        Assert.Equal("12.5", b2.Value);
        Assert.Equal("b", rows[1].Elements(ns + "c").ElementAt(3).Attribute("t")!.Value);
        Assert.Equal(6, rows[1].Elements(ns + "c").Count());
        Assert.Equal("Arabic مستشفى control", rows[7].Elements(ns + "c").Single().Value);
    }

    private static async Task<OwnerConsoleEndpoints.TenantContactResponse> CreateContactAsync(HttpClient sa, string path, OwnerConsoleEndpoints.TenantContactRequest request)
    {
        var response = await sa.PostAsJsonAsync(path, request, TestAuthHelper.JsonOptions);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OwnerConsoleEndpoints.TenantContactResponse>(TestAuthHelper.JsonOptions))!;
    }

    private async Task<(string Name, string Suffix)> TenantNameAsync(Guid tenantId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
        var name = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId).Select(t => t.Name).SingleAsync();
        return (name, name.Split(' ').Last());
    }

    private async Task<OwnerConsoleEndpoints.SubscriberRow> SingleTenantRowAsync(HttpClient sa, Guid tenantId)
    {
        var (_, suffix) = await TenantNameAsync(tenantId);
        var page = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?search={suffix}");
        return Assert.Single(page.Items, r => r.Id == tenantId);
    }

    private static async Task AssertTenantListedAsync(HttpClient sa, string query, Guid tenantId, bool expected)
    {
        var page = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?{query}");
        Assert.True(page.Items.Any(r => r.Id == tenantId) == expected, $"{query}: expected the tenant {(expected ? "listed" : "not listed")}");
    }

    private static async Task<List<OwnerConsoleEndpoints.SubscriberRow>> AllTenantRowsAsync(HttpClient sa, string query)
    {
        var rows = new List<OwnerConsoleEndpoints.SubscriberRow>();
        for (var page = 1; ; page++)
        {
            var result = await GetOkAsync<PagedResult<OwnerConsoleEndpoints.SubscriberRow>>(sa, $"{Console}/subscribers?{query}&pageNumber={page}&pageSize=100");
            rows.AddRange(result.Items);
            if (!result.HasNextPage)
                return rows;
        }
    }

    private static async Task<T> GetOkAsync<T>(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {text}");
        return JsonSerializer.Deserialize<T>(text, TestAuthHelper.JsonOptions)!;
    }

    private static string XlsxText(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var builder = new StringBuilder();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            builder.Append(reader.ReadToEnd());
        }

        return builder.ToString();
    }
}
