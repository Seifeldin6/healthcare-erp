using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Erp.Api.HealthChecks;
using Erp.Api.Middleware;
using Erp.Api.Observability;
using Erp.Api.Services;
using Erp.Api.Sync;
using Erp.Modules.Accounting;
using Erp.Modules.Accounting.Data;
using Erp.Modules.Consultations;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Hubs;
using Erp.Modules.Core;
using Erp.Modules.Core.Data;
using Erp.Modules.Core.Hubs;
using Erp.Modules.Core.Services;
using Erp.Modules.Core.Services.Billing;
using Erp.Modules.Core.Services.Notifications;
using Erp.Modules.Core.Services.PatientRegistry;
using Erp.Modules.HospitalBookings;
using Erp.Modules.HospitalBookings.Data;
using Erp.Modules.Inpatient;
using Erp.Modules.Inpatient.Data;
using Erp.SharedKernel.Billing;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Interfaces;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Payments;
using Erp.SharedKernel.Responses;
using Erp.SharedKernel.Sync;
using Erp.SharedKernel.Validation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(options =>
{
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

// Any origin is accepted only in Development; elsewhere only the configured allow-list (empty means none).
builder.Services.AddCors();
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
    .Configure<IConfiguration, IHostEnvironment>((options, configuration, environment) =>
    {
        var allowedOrigins = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .ToArray();

        options.AddDefaultPolicy(policy =>
        {
            if (environment.IsDevelopment())
                policy.SetIsOriginAllowed(_ => true);
            else
                policy.WithOrigins(allowedOrigins);

            // Web clients read these response headers (replay detection, document download names, retry timing).
            policy.AllowAnyHeader()
                .AllowAnyMethod()
                .WithExposedHeaders("Idempotent-Replayed", "Api-Version", "Location", "Content-Disposition", "Retry-After")
                .AllowCredentials();
        });
    });

// Forwarded headers are trusted only from the configured proxies, so clients cannot spoof their IP for rate limiting.
builder.Services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((options, configuration) =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in (configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).ToArray())
    {
        if (!IPAddress.TryParse(proxy, out var address))
            throw new InvalidOperationException($"ForwardedHeaders:KnownProxies contains an invalid IP address '{proxy}'.");
        options.KnownProxies.Add(address);
    }

    foreach (var network in (configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? []).Where(v => !string.IsNullOrWhiteSpace(v)).ToArray())
    {
        var parts = network.Split('/');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var prefix) || !int.TryParse(parts[1], out var prefixLength))
            throw new InvalidOperationException($"ForwardedHeaders:KnownNetworks contains an invalid CIDR range '{network}'.");
        options.KnownNetworks.Add(new Microsoft.AspNetCore.HttpOverrides.IPNetwork(prefix, prefixLength));
    }
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Healthcare ERP API", Version = "v1" });
    c.SchemaFilter<Erp.Api.OpenApi.ExampleSchemaFilter>();
    c.OperationFilter<Erp.Api.OpenApi.ApiOperationFilter>();
    c.DocumentFilter<Erp.Api.OpenApi.ApiVersionDocumentFilter>();
    c.TagActionsBy(api =>
    {
        var segments = (api.RelativePath ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);
        var name = segments.Length > 1 && segments[0] == "api" ? (segments[1] == "core" && segments.Length > 2 ? $"core-{segments[2]}" : segments[1]) : "other";
        return [name];
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme. Enter your token below."
    });

    c.AddSecurityRequirement(doc =>
    {
        var requirement = new OpenApiSecurityRequirement();
        requirement.Add(new OpenApiSecuritySchemeReference("Bearer", doc, null), new List<string>());
        return requirement;
    });
});


builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },

            // The security stamp and the user and tenant state are checked on every request, so deactivation,
            // deletion, role, tenant or password changes end existing access tokens before they expire.
            OnTokenValidated = async context =>
            {
                var principal = context.Principal;
                var userIdValue = principal?.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                var sessionIdValue = principal?.FindFirstValue(AuthClaims.SessionId) ?? principal?.FindFirstValue(ClaimTypes.Sid);
                Guid? sessionId = Guid.TryParse(sessionIdValue, out var parsedSessionId) ? parsedSessionId : null;
                var state = Guid.TryParse(userIdValue, out var userId)
                    ? await context.HttpContext.RequestServices.GetRequiredService<SessionValidator>()
                        .ValidateAsync(userId, principal?.FindFirstValue(AuthClaims.SecurityStamp), context.HttpContext.RequestAborted, sessionId)
                    : SessionState.Revoked;

                if (state != SessionState.Valid)
                {
                    context.HttpContext.Items[AuthFailureItemKey] = state;
                    context.Fail("Session is no longer valid.");
                }
            },

            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json";

                var failure = context.HttpContext.Items.TryGetValue(AuthFailureItemKey, out var item) ? item as SessionState? : null;
                var error = failure switch
                {
                    SessionState.TenantDeactivated => ErrorResponse.Unauthorized(
                        "Your organization's account has been deactivated. Please contact support.",
                        code: "TENANT_DEACTIVATED",
                        traceId: context.HttpContext.TraceIdentifier),
                    SessionState.Revoked => ErrorResponse.Unauthorized(
                        "Your session is no longer valid. Please sign in again.",
                        code: "SESSION_REVOKED",
                        traceId: context.HttpContext.TraceIdentifier),
                    _ => ErrorResponse.Unauthorized(
                        "Your session has expired. Please sign in again.",
                        code: "SESSION_EXPIRED",
                        traceId: context.HttpContext.TraceIdentifier)
                };

                await context.Response.WriteAsJsonAsync(
                    error,
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            },

            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json";

                var error = ErrorResponse.Forbidden(
                    "You do not have permission to perform this action.",
                    code: "FORBIDDEN",
                    traceId: context.HttpContext.TraceIdentifier);

                await context.Response.WriteAsJsonAsync(
                    error,
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            }
        };
    });

// Bound from the final configuration when the options are first used, after the key was validated below.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = configuration["Jwt:Issuer"],
            ValidAudience = configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.PatientOnly, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient));

    options.AddPolicy(Policies.PharmacistOnly, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Pharmacist));

    // Consultants and pharmacists: the platform's herb catalogue is theirs to extend.
    options.AddPolicy(Policies.ConsultantStaff, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Consultant, Roles.Pharmacist));

    options.AddPolicy(Policies.ClinicalStaff, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Consultant, Roles.Pharmacist, Roles.Doctor));

    options.AddPolicy(Policies.SuperAdmin, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin));

    options.AddPolicy(Policies.TenantAdmin, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin));

    options.AddPolicy(Policies.HospitalAdmin, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin, Roles.TenantAdmin));

    // Read variants may include SuperAdmin (governance reads); write variants never do.
    options.AddPolicy(Policies.HospitalStaffRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin, Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.HospitalBookingRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient, Roles.SuperAdmin, Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.HospitalAnalyticsRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin, Roles.TenantAdmin, Roles.Doctor));

    // Clinical history and visit print never include SuperAdmin, TenantAdmin or Reception.
    options.AddPolicy(Policies.HospitalClinicalRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.HospitalVisitPrint, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient, Roles.Doctor));

    options.AddPolicy(Policies.PatientSummaryRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Doctor, Roles.Nurse, Roles.Consultant, Roles.Pharmacist));

    options.AddPolicy(Policies.HospitalFrontDeskWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception));

    options.AddPolicy(Policies.HospitalBookingCancel, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient, Roles.TenantAdmin, Roles.Reception));

    options.AddPolicy(Policies.HospitalSlotWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor));

    options.AddPolicy(Policies.HospitalClinicalWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Doctor));

    // Offline staff devices sync tenant data; SuperAdmin has no offline workflow and never receives these feeds.
    options.AddPolicy(Policies.HospitalSyncRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    // Queue tickets and receipts carry the patient's name but no clinical data; SuperAdmin never receives them.
    options.AddPolicy(Policies.HospitalTicketRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient, Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.HospitalReceiptRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.Patient, Roles.TenantAdmin, Roles.Reception));

    // Reception is admitted here; the tenant's RefundApprovalMode decides in the handler whether it may approve.
    options.AddPolicy(Policies.TenantRefundApprove, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception));

    // Doctor and Nurse are admitted here; the handler also requires the per-user grant from the TenantAdmin.
    options.AddPolicy(Policies.RefundCodeIssuer, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Doctor, Roles.Nurse));

    // Front desk records a consent the patient signed on paper and reads only the consent status, never clinical data.
    options.AddPolicy(Policies.PatientConsentDesk, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception));

    // The handler also requires a Doctor to be the booking's own doctor.
    options.AddPolicy(Policies.HospitalCareTeamWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor));

    // The reporting engine; each report also lists the roles (and their scope) that may run it.
    options.AddPolicy(Policies.ReportsRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin, Roles.TenantAdmin, Roles.Reception, Roles.Doctor));

    // Patient registry search, letterhead, queue calls and the queue display: tenant staff only, never SuperAdmin.
    options.AddPolicy(Policies.TenantStaff, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.CashDrawerRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.SuperAdmin, Roles.TenantAdmin, Roles.Reception));

    options.AddPolicy(Policies.BillingDeskRead, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception));

    // Inpatient: the clinical reason of a request is checked in the handler (doctors only).
    options.AddPolicy(Policies.InpatientAdmissionRequestWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor));

    options.AddPolicy(Policies.InpatientAdmissionWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Doctor, Roles.Nurse));

    options.AddPolicy(Policies.InpatientBedStatusWrite, policy =>
        policy.RequireAuthenticatedUser().RequireRole(Roles.TenantAdmin, Roles.Reception, Roles.Nurse));
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddSingleton<SessionValidationHubFilter>();
builder.Services.Configure<HubOptions>(options => options.AddFilter<SessionValidationHubFilter>());
// /health is liveness (the database); /health/ready adds Redis when it is the cache provider, and object storage, which
// only degrades readiness because file operations fail on their own while everything else keeps working.
var usesRedis = string.Equals(builder.Configuration["Cache:Provider"], "Redis", StringComparison.OrdinalIgnoreCase);
var healthChecks = builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: [HealthCheckTags.Live, HealthCheckTags.Ready], timeout: TimeSpan.FromSeconds(5))
    .AddCheck<StorageHealthCheck>("storage", failureStatus: HealthStatus.Degraded, tags: [HealthCheckTags.Ready], timeout: TimeSpan.FromSeconds(5));
if (usesRedis)
    healthChecks.AddCheck<RedisHealthCheck>("redis", tags: [HealthCheckTags.Ready], timeout: TimeSpan.FromSeconds(5));
builder.Services.AddErpTelemetry(builder.Configuration);
builder.Services.AddSingleton<TenantRequestLimiter>();
builder.Services.AddIntegrationEventDispatching(builder.Configuration);
builder.Services.Configure<SyncOptions>(builder.Configuration.GetSection(SyncOptions.SectionName));
builder.Services.AddRequestValidators(typeof(SyncFeedRequest).Assembly);
builder.Services.AddRequestValidators(typeof(SyncBatchEndpoints).Assembly);
builder.Services.AddSingleton<SubRequestPipeline>();
builder.Services.AddScoped<SubRequestExecutor>();

// Session revocation state and login lockout counters live in IDistributedCache: in-memory by default (one instance,
// development, tests), Redis when Cache:Provider is "Redis" so every API instance shares them. Resolved from the final
// configuration and checked right after Build().
builder.Services.AddSingleton<IDistributedCache>(sp => DistributedCacheFactory.Create(sp.GetRequiredService<IConfiguration>()));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth", httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var authPermitLimit = config.GetValue<int?>("RateLimiting:AuthPermitLimit") ?? 10;
        var authWindowSeconds = config.GetValue<int?>("RateLimiting:AuthWindowSeconds") ?? 60;

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = authPermitLimit,
                Window = TimeSpan.FromSeconds(authWindowSeconds),
                QueueLimit = 0
            });
    });

    // Patient search is limited per signed-in user, so one account cannot sweep the patient registry.
    options.AddPolicy(RateLimitPolicies.PatientSearch, httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int?>("RateLimiting:PatientSearchPermitLimit") ?? 30;
        var windowSeconds = config.GetValue<int?>("RateLimiting:PatientSearchWindowSeconds") ?? 60;
        var userKey = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                      ?? httpContext.User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                      ?? httpContext.Connection.RemoteIpAddress?.ToString()
                      ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"patient-search:{userKey}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(windowSeconds),
                QueueLimit = 0
            });
    });

    // Anonymous signed booking links (reminder confirm or cancel) are limited per client address.
    options.AddPolicy(RateLimitPolicies.BookingLinks, httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int?>("RateLimiting:BookingLinkPermitLimit") ?? 20;

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"booking-links:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(60),
                QueueLimit = 0
            });
    });

    // Waiting-room screens poll the anonymous display feed (authenticated by the device key in the handler); limited per
    // client address.
    options.AddPolicy(RateLimitPolicies.QueueDisplay, httpContext =>
    {
        var config = httpContext.RequestServices.GetRequiredService<IConfiguration>();
        var permitLimit = config.GetValue<int?>("RateLimiting:QueueDisplayPermitLimit") ?? 120;

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: $"queue-display:{httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"}",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromSeconds(60),
                QueueLimit = 0
            });
    });

    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json";

        var error = ErrorResponse.TooManyRequests(
            "Too many requests. Please try again later.",
            code: "TOO_MANY_REQUESTS",
            traceId: context.HttpContext.TraceIdentifier);

        await context.HttpContext.Response.WriteAsJsonAsync(
            error,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase },
            ct);
    };
});

var paymentOptions = builder.Configuration.GetSection("Payments").Get<PaymentOptions>() ?? new PaymentOptions();
if (string.IsNullOrWhiteSpace(paymentOptions.Currency) || paymentOptions.Currency.Trim().Length != 3)
    throw new InvalidOperationException("Payments:Currency must be a three-letter ISO currency code.");
builder.Services.AddSingleton(new PaymentOptions
{
    Currency = paymentOptions.Currency.Trim().ToUpperInvariant(),
    RefundingTimeoutMinutes = paymentOptions.RefundingTimeoutMinutes,
    RefundSweepIntervalSeconds = paymentOptions.RefundSweepIntervalSeconds,
    PendingChargeTimeoutMinutes = paymentOptions.PendingChargeTimeoutMinutes
});

builder.Services
    .AddCoreModule(builder.Configuration, builder.Environment)
    .AddConsultationsModule(builder.Configuration)
    .AddHospitalBookingsModule(builder.Configuration)
    .AddAccountingModule(builder.Configuration)
    .AddInpatientModule(builder.Configuration);

// With several API instances (Cache:Provider "Redis") SignalR messages go through the same Redis, so a notification or
// chat message reaches clients connected to any instance, and billing cache evictions reach every instance at once.
if (usesRedis && builder.Configuration["Cache:RedisConnection"] is { Length: > 0 } signalRRedisConnection)
{
    builder.Services.AddSignalR().AddStackExchangeRedis(signalRRedisConnection, options =>
        options.Configuration.ChannelPrefix = StackExchange.Redis.RedisChannel.Literal(builder.Configuration["Cache:RedisInstanceName"] ?? "healthcare-erp:"));
}

if (usesRedis)
{
    builder.Services.AddSingleton<RedisConnection>();
    builder.Services.AddSingleton<RedisBillingCacheEvictionBus>();
    builder.Services.Replace(ServiceDescriptor.Singleton<IBillingCacheEvictionBus>(sp => sp.GetRequiredService<RedisBillingCacheEvictionBus>()));
    builder.Services.AddHostedService(sp => sp.GetRequiredService<RedisBillingCacheEvictionBus>());
}

var app = builder.Build();

StartupSecrets.ApplyDatabasePassword(app.Configuration);
app.Services.GetRequiredService<IDistributedCache>();
StartupSecrets.ResolveJwtKey(app.Configuration, app.Environment.IsDevelopment());
StartupSecrets.ValidateVideoConfiguration(app.Configuration, app.Environment.IsDevelopment());
StartupSecrets.ValidateFileStorage(app.Configuration, app.Environment.IsDevelopment());
StartupSecrets.ValidateSuperAdminPassword(app.Configuration["SUPERADMIN_EMAIL"], app.Configuration["SUPERADMIN_PASSWORD"], app.Environment.IsDevelopment());
StartupSecrets.ResolveFieldEncryptionKey(app.Configuration, app.Environment.IsDevelopment());
StartupSecrets.ResolveLookupHashKey(app.Configuration, app.Environment.IsDevelopment());
StartupSecrets.ValidatePayouts(app.Services, app.Environment.IsDevelopment());
StartupSecrets.ValidateNotificationChannels(app.Configuration, app.Environment.IsDevelopment(), app.Logger);
if (string.IsNullOrWhiteSpace(app.Configuration["Jwt:Issuer"]) || string.IsNullOrWhiteSpace(app.Configuration["Jwt:Audience"]))
    throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");

app.UseForwardedHeaders();
app.UseApiVersioning();

// Every request collects the integration events it enqueues; endpoints flush them right after commit, and anything
// left is delivered here or by the background outbox dispatcher.
app.Use(async (context, next) =>
{
    using (IntegrationEventCollector.BeginScope())
    {
        await next(context);
        await context.RequestServices.GetRequiredService<IIntegrationEventDispatcher>().FlushPendingAsync(CancellationToken.None);
    }
});
app.UseHttpsRedirection();
app.UseCors();

// Sync batch operations re-enter the pipeline from this point, so each one gets the same error handling, routing,
// authentication, authorization and idempotency as a direct request.
app.Use(next =>
{
    app.Services.GetRequiredService<SubRequestPipeline>().Next = next;
    return next;
});

app.UseExceptionHandler();

app.UseStatusCodePages(async statusCodeContext =>
{
    var context = statusCodeContext.HttpContext;
    if (context.Request.Path.StartsWithSegments("/hubs"))
        return;

    var response = context.Response;
    if (response.HasStarted || response.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) == true)
        return;

    var traceId = context.TraceIdentifier;
    var statusCode = response.StatusCode;

    var error = statusCode switch
    {
        StatusCodes.Status400BadRequest => ErrorResponse.BadRequest("The submitted request is invalid.", code: "BAD_REQUEST", traceId: traceId),
        StatusCodes.Status401Unauthorized => ErrorResponse.Unauthorized("Your session has expired. Please sign in again.", code: "SESSION_EXPIRED", traceId: traceId),
        StatusCodes.Status403Forbidden => ErrorResponse.Forbidden("You do not have permission to perform this action.", code: "FORBIDDEN", traceId: traceId),
        StatusCodes.Status404NotFound => ErrorResponse.NotFound("The requested resource was not found.", code: "RESOURCE_NOT_FOUND", traceId: traceId),
        StatusCodes.Status405MethodNotAllowed => new ErrorResponse(false, StatusCodes.Status405MethodNotAllowed, "METHOD_NOT_ALLOWED", "The requested HTTP method is not allowed for this endpoint.", null, traceId),
        StatusCodes.Status415UnsupportedMediaType => new ErrorResponse(false, StatusCodes.Status415UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE", "The submitted media format is unsupported. Please use application/json.", null, traceId),
        StatusCodes.Status429TooManyRequests => ErrorResponse.TooManyRequests("Too many requests. Please try again later.", code: "TOO_MANY_REQUESTS", traceId: traceId),
        _ => new ErrorResponse(false, statusCode, "INTERNAL_ERROR", "Something went wrong on our end. Please try again later.", null, traceId)
    };

    response.ContentType = "application/json";
    await response.WriteAsJsonAsync(
        error,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
});

if (app.Environment.IsDevelopment())
{
    app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Healthcare ERP API v1");
        c.RoutePrefix = "swagger";
    });
}

// Migrations run at startup only when Database:MigrateOnStartup is true (default: Development only). The SuperAdmin
// bootstrap runs in every environment when SUPERADMIN_EMAIL and SUPERADMIN_PASSWORD are set; demo data is Development only.
var migrateOnStartup = app.Configuration.GetValue<bool?>("Database:MigrateOnStartup") ?? app.Environment.IsDevelopment();
using (var scope = app.Services.CreateScope())
{
    var coreDb = scope.ServiceProvider.GetRequiredService<CoreDbContext>();
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

    if (migrateOnStartup)
    {
        await coreDb.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<AccountingDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<InpatientDbContext>().Database.MigrateAsync();
    }

    if (app.Environment.IsDevelopment())
    {
        await CoreDbSeeder.SeedAsync(coreDb, passwordHasher, scope.ServiceProvider.GetRequiredService<PatientIdentityProtector>(), app.Configuration, isDevelopment: true);
        await ConsultationsDbSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<ConsultationsDbContext>());
        await HospitalBookingsDbSeeder.SeedAsync(scope.ServiceProvider.GetRequiredService<HospitalBookingsDbContext>());
    }
    else
    {
        await CoreDbSeeder.SeedSuperAdminAsync(coreDb, passwordHasher, app.Configuration["SUPERADMIN_EMAIL"], app.Configuration["SUPERADMIN_PASSWORD"]);
    }

    // Placeholder legal texts are seeded everywhere as drafts; only Development publishes them. A database that is not
    // reachable or not migrated yet is skipped (the health check reports it) and seeded at the next start.
    if (await coreDb.Database.CanConnectAsync() && !(await coreDb.Database.GetPendingMigrationsAsync()).Any())
    {
        var publishLegalPlaceholders = app.Environment.IsDevelopment() &&
                                       (app.Configuration.GetValue<bool?>("Legal:PublishPlaceholdersInDevelopment") ?? true);
        await LegalDocumentSeeder.SeedAsync(coreDb, publishLegalPlaceholders);
        await NotificationTemplateSeeder.SeedAsync(coreDb);
        if (!app.Environment.IsDevelopment() && await LegalDocumentSeeder.PublishedPlaceholderCountAsync(coreDb) is > 0 and var publishedPlaceholders)
        {
            if (!app.Configuration.GetValue<bool>("Legal:RetirePublishedPlaceholders"))
            {
                throw new InvalidOperationException(
                    $"{publishedPlaceholders} placeholder legal document version(s) are published. Outside Development only lawyer-drafted texts may be in force: start once with Legal:RetirePublishedPlaceholders=true to retire them, then publish the lawyer-drafted versions.");
            }

            var retired = await LegalDocumentSeeder.RetirePublishedPlaceholdersAsync(coreDb);
            app.Logger.LogWarning("Retired {Count} published placeholder legal document version(s) (Legal:RetirePublishedPlaceholders).", retired);
        }

        if (!app.Environment.IsDevelopment() &&
            await LegalDocumentSeeder.AudiencesWithoutPublishedDocumentsAsync(coreDb) is { Count: > 0 } unpublishedAudiences)
        {
            app.Logger.LogWarning(
                "No legal document is published for these audiences, so they accept nothing yet: {Audiences}. Publish lawyer-drafted texts through /api/v1/admin/legal.",
                string.Join(", ", unpublishedAudiences));
        }
    }
    else
    {
        app.Logger.LogWarning("Legal document placeholders were not seeded because the database is unreachable or has pending migrations.");
    }
}

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<TenantRateLimitMiddleware>();
app.UseModuleGate();
app.UseMiddleware<IdempotencyMiddleware>();

// Both answer only the overall status (Healthy, Degraded or Unhealthy), never which dependency failed or why.
app.MapHealthChecks("/health", new HealthCheckOptions { Predicate = check => check.Tags.Contains(HealthCheckTags.Live) }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(HealthCheckTags.Ready) }).AllowAnonymous();
// A connection is closed when its access token expires, not only when the client next invokes a method.
app.MapHub<ConsultationHub>("/hubs/consultation", options => options.CloseOnAuthenticationExpiration = true);
app.MapHub<NotificationHub>("/hubs/notifications", options => options.CloseOnAuthenticationExpiration = true);

// Every module endpoint runs its request validators (FluentValidation) through one shared filter.
var api = app.MapGroup(string.Empty).WithRequestValidation();
api.MapCoreEndpoints();
api.MapConsultationsEndpoints();
api.MapHospitalBookingsEndpoints();
api.MapAccountingEndpoints();
api.MapInpatientEndpoints();
api.MapSyncBatchEndpoints();

app.Run();

public partial class Program
{
    private const string AuthFailureItemKey = "auth.session_failure";
}
