using Erp.Modules.Core.Entities;
using Erp.Modules.Core.Enums;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Enums;
using Erp.SharedKernel.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Erp.Modules.Core.Data;

public static class CoreDbSeeder
{
    public static readonly Guid DefaultTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid DefaultSuperAdminUserId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    public static readonly Guid DefaultPharmacistUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid DefaultPatientUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid DefaultPatientId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid DefaultAdminUserId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    public static readonly Guid DefaultReceptionUserId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    public static readonly Guid DefaultHospitalDoctorUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");
    public static readonly Guid DefaultConsultantUserId = Guid.Parse("12121212-1212-1212-1212-121212121212");

    private const int DemoGraceDays = 7;
    public const decimal DemoCommissionPercent = 10m;

    public static Task SeedAsync(
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        PatientIdentityProtector identity,
        CancellationToken ct = default)
        => SeedAsync(db, passwordHasher, identity, null, null, ct);

    public static async Task SeedAsync(
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        PatientIdentityProtector identity,
        IConfiguration? configuration,
        bool? isDevelopment,
        CancellationToken ct = default)
    {
        var devMode = isDevelopment ??
            string.Equals(
                Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"),
                "Development",
                StringComparison.OrdinalIgnoreCase);

        var superAdminEmail = Environment.GetEnvironmentVariable("SUPERADMIN_EMAIL")
            ?? configuration?["SUPERADMIN_EMAIL"];
        var superAdminPassword = Environment.GetEnvironmentVariable("SUPERADMIN_PASSWORD")
            ?? configuration?["SUPERADMIN_PASSWORD"];

        if (string.IsNullOrWhiteSpace(superAdminEmail) && devMode)
            superAdminEmail = "superadmin@erp.local";

        if (string.IsNullOrWhiteSpace(superAdminPassword) && devMode)
            superAdminPassword = "Password123!";

        await SeedSuperAdminAsync(db, passwordHasher, superAdminEmail, superAdminPassword, ct);

        var now = DateTimeOffset.UtcNow;
        if (!await db.Tenants.AnyAsync(t => t.Id == DefaultTenantId, ct))
        {
            db.Tenants.Add(Tenant.Create(DefaultTenantId, name: "GreenLife Healthcare", tenantType: TenantType.Hospital));
            await db.SaveChangesAsync(ct);
        }

        // The demo tenant has every built module for a year; a later run re-activates it only when nothing is usable.
        var subscription = await db.TenantSubscriptions.Include(s => s.Modules).FirstOrDefaultAsync(s => s.TenantId == DefaultTenantId, ct);
        if (subscription is null)
        {
            subscription = TenantSubscription.Create(DefaultTenantId, TenantPlan.EnterprisePlanId, now);
            db.TenantSubscriptions.Add(subscription);
        }

        var usable = subscription.Modules.Count > 0 &&
                     subscription.Modules.All(m => m.AccessAt(now, DemoGraceDays) == ModuleAccess.Enabled) &&
                     subscription.FindModule(ModuleNames.Consultations) is not null &&
                     subscription.FindModule(ModuleNames.HospitalBookings) is not null;
        if (!usable)
        {
            subscription.AddPendingModule(ModuleNames.Consultations, now);
            subscription.AddPendingModule(ModuleNames.HospitalBookings, now);
            subscription.ApplyLegacyStatus(SubscriptionStatus.Active, now.AddYears(1), now, DemoGraceDays);
            await db.SaveChangesAsync(ct);
        }

        await EnsureStaffUserAsync(
            db, passwordHasher, DefaultPharmacistUserId, DefaultTenantId,
            "pharmacist@erp.local", "+201000000001", "Dr. Sarah Ahmed, PharmD", UserRole.Pharmacist, ct);

        await EnsureStaffUserAsync(
            db, passwordHasher, DefaultConsultantUserId, DefaultTenantId,
            "consultant@erp.local", "+201000000007", "Dr. Laila Farouk", UserRole.Consultant, ct);

        await EnsureStaffUserAsync(
            db, passwordHasher, DefaultAdminUserId, DefaultTenantId,
            "admin@erp.local", "+201000000004", "Hospital Operations Admin", UserRole.TenantAdmin, ct);

        await EnsureStaffUserAsync(
            db, passwordHasher, DefaultReceptionUserId, DefaultTenantId,
            "reception@erp.local", "+201000000005", "Front Desk Reception", UserRole.Reception, ct);

        await EnsureStaffUserAsync(
            db, passwordHasher, DefaultHospitalDoctorUserId, DefaultTenantId,
            "doctor@erp.local", "+201000000006", "Dr. Tarek Mansour, MD", UserRole.Doctor, ct);

        // Demo accounts that can hold a consultant profile get a commission rate, so their consultations can be paid
        // (there is no default rate; real consultants get theirs from the platform owner).
        foreach (var consultantUserId in new[] { DefaultConsultantUserId, DefaultPharmacistUserId, DefaultHospitalDoctorUserId })
        {
            if (!await db.ConsultantCommissionRates.AnyAsync(r => r.ConsultantUserId == consultantUserId, ct))
                db.ConsultantCommissionRates.Add(ConsultantCommissionRate.Create(consultantUserId, DemoCommissionPercent, now, null, "Development seed", now));
        }

        await db.SaveChangesAsync(ct);

        if (!await db.Users.AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail("patient@erp.local"), ct))
        {
            var passwordHash = passwordHasher.Hash("Password123!");
            var patientUser = User.Create(
                DefaultPatientUserId,
                tenantId: null,
                email: "patient@erp.local",
                phoneNumber: "+201000000002",
                passwordHash: passwordHash,
                fullName: "Ahmed Mahmoud",
                role: UserRole.Patient);

            var patient = Patient.Create(
                DefaultPatientId,
                patientUser.Id,
                dateOfBirth: new DateOnly(1990, 1, 1),
                gender: Gender.Male,
                bloodType: BloodType.APositive,
                weightKg: 75.5m,
                heightCm: 178.0m,
                emergencyContactName: "Mona Mahmoud",
                emergencyContactPhone: "+201000000003");
            patient.SetNationalId(identity.ProtectNationalId("29001011234567"));

            var clinicalSummary = PatientClinicalSummary.Create(patient.Id);
            clinicalSummary.Update(
                allergiesJson: "[\"Penicillin\", \"Sulfa Drugs\", \"Peanuts\"]",
                chronicConditionsJson: "[\"Mild Hypertension\", \"Seasonal Rhinitis\"]",
                activeMedicationsJson: "[\"Amlodipine 5mg daily\", \"Cetirizine 10mg PRN\"]",
                activeHerbalPrescriptionsJson: "[]",
                majorSurgeriesJson: "[\"Appendectomy (2018)\"]");

            db.Users.Add(patientUser);
            db.Patients.Add(patient);
            db.PatientClinicalSummaries.Add(clinicalSummary);
            await db.SaveChangesAsync(ct);
        }
    }

    // Runs in every environment when SUPERADMIN_EMAIL and SUPERADMIN_PASSWORD are set, and only while no SuperAdmin exists.
    public static async Task SeedSuperAdminAsync(
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        string? superAdminEmail,
        string? superAdminPassword,
        CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(superAdminEmail) &&
            !string.IsNullOrWhiteSpace(superAdminPassword) &&
            !await db.Users.AnyAsync(u => u.Role == UserRole.SuperAdmin && !u.IsDeleted, ct))
        {
            var emailNormalized = superAdminEmail.Trim();
            if (!await db.Users.AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(emailNormalized), ct))
            {
                var superAdmin = User.Create(
                    DefaultSuperAdminUserId,
                    tenantId: null,
                    email: emailNormalized,
                    phoneNumber: "+201000000000",
                    passwordHash: passwordHasher.Hash(superAdminPassword),
                    fullName: "Platform Super Administrator",
                    role: UserRole.SuperAdmin);

                db.Users.Add(superAdmin);
                await db.SaveChangesAsync(ct);
            }
        }
    }

    private static async Task EnsureStaffUserAsync(
        CoreDbContext db,
        IPasswordHasher passwordHasher,
        Guid userId,
        Guid tenantId,
        string email,
        string phone,
        string fullName,
        UserRole role,
        CancellationToken ct)
    {
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == User.NormalizeEmail(email), ct))
            return;

        var passwordHash = passwordHasher.Hash("Password123!");
        var user = User.Create(userId, tenantId, email, phone, passwordHash, fullName, role);
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
    }
}
