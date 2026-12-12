# Healthcare ERP - Production Docker & Deployment Guide

This document provides production deployment, containerization, reverse proxy, and video server hosting specifications for DevOps and infrastructure engineers.

---

## 1. Runtime & Solution Specifications

- **Target Framework**: .NET 9.0 (`net9.0`)
- **Base Images**:
  - Build Stage: `mcr.microsoft.com/dotnet/sdk:9.0-alpine`
  - Runtime Stage: `mcr.microsoft.com/dotnet/aspnet:9.0-alpine`
- **Solution File**: `backend/src/Erp.slnx`
- **Startup Project**: `backend/src/Erp.Api/Erp.Api.csproj`
- **Output Assembly**: `Erp.Api.dll`

---

## 2. Database Requirements

- **Engine**: PostgreSQL 18+ (PostgreSQL 18.6 tested and verified)
- **Offline sync**: change feeds use `pg_current_xact_id()` and `pg_current_snapshot()` (PostgreSQL 13 or later). A feed only returns changes older than the oldest write transaction still open on the database server, so keep write transactions short and alert on sessions left `idle in transaction`; such a session delays feeds (it never loses changes).
- **Database Architecture**: Single database instance (e.g. `healthcare_erp`) with isolated schemas:
  - `core`
  - `consultations`
  - `hospital_bookings`
  - `accounting` (price lists, payers, charge items; `AccountingDbContext`)
  - `inpatient` (wards, rooms, beds, admission requests, admissions, deposits, census stay days; `InpatientDbContext`). Optional settings (all with defaults, no secret): `Inpatient__TimeZone` (`Africa/Cairo`), `Inpatient__AdmissionFromVisitHours` (24), `Inpatient__AdmissionRequestExpiryHours` (72), `Inpatient__AdmissionCancelWindowHours` (24), `Inpatient__CensusPollMinutes` (15), `Inpatient__BackgroundEnabled` (`true`; the census job).
- **Migrations & Seeding**:
  - EF Core migrations for the five contexts (`CoreDbContext`, `ConsultationsDbContext`, `HospitalBookingsDbContext`, `AccountingDbContext`, `InpatientDbContext`) run at API startup only when `Database:MigrateOnStartup` is `true`. The default is `true` in `Development` and `false` elsewhere; `docker-compose.yml` sets `Database__MigrateOnStartup=${DATABASE_MIGRATE_ON_STARTUP:-true}`, so the shipped stack migrates on start. The runtime image has no .NET SDK, so there is no `dotnet ef` step in the container.
  - With several API replicas, run migrations once instead: start one container (or a one-off `docker compose run --rm -e Database__MigrateOnStartup=true api`) and keep `DATABASE_MIGRATE_ON_STARTUP=false` for the others. Alternatively build an EF Core migration bundle on a machine with the SDK (`dotnet ef migrations bundle --project backend/src/Modules/Erp.Modules.Core --startup-project backend/src/Erp.Api --context CoreDbContext`, and the same for `ConsultationsDbContext`, `HospitalBookingsDbContext`, `AccountingDbContext` with `--project backend/src/Modules/Erp.Modules.Accounting` and `InpatientDbContext` with `--project backend/src/Modules/Erp.Modules.Inpatient`) and run the bundles against the database before deploying.
  - The initial `SuperAdmin` is created at startup in every environment when `SUPERADMIN_EMAIL` and `SUPERADMIN_PASSWORD` are set and no SuperAdmin exists yet; compose passes both through. Demo accounts and data are seeded only in `Development`.
  - Legal document placeholders (Arabic and English, titled "DRAFT - to be replaced by a lawyer") are seeded at startup in every environment once the database is reachable and migrated. Outside Development they stay drafts and nothing is required of users; the log warns which audiences have no text in force. After deployment a SuperAdmin replaces the drafts with lawyer-drafted texts and publishes them through `/api/v1/admin/legal` (see `docs/API_Integration_Guide.md` section 3.9). Development publishes the placeholders unless `Legal:PublishPlaceholdersInDevelopment=false`. Outside Development a placeholder can never be published (`409 LEGAL_PLACEHOLDER_NOT_PUBLISHABLE`), and the API refuses to start while one is in force (for example on a database copied from Development); start it once with `Legal__RetirePublishedPlaceholders=true` to retire them (audited), then remove the setting and publish the lawyer-drafted texts. Users who must accept a new version are told in the app by a background job (`Legal__NotificationsBackgroundEnabled`, default `true`; `Legal__NotificationPollSeconds`, 60).
  - Upgrading a database that was never started on a release with the identity-number backfill: the migration that drops the old plaintext `patients."NationalId"` column stops with an error while any row still holds plaintext. Start the previous release once (its startup backfill encrypts the numbers), then upgrade.

---

## 3. Environment Variables Reference

Production deployments override configuration using standard ASP.NET Core double-underscore (`__`) environment variables:

| Environment Variable | Description | Required in Production | Default / Example Value |
|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Hosting environment (`Production`, `Staging`, `Development`) | Yes | `Production` |
| `ASPNETCORE_URLS` | Kestrel binding URLs | Yes | `http://+:5000` |
| `ConnectionStrings__DefaultConnection` | PostgreSQL connection string; may omit the password when `Database__Password` is set | Yes | `Host=postgres;Port=5432;Database=healthcare_erp;Username=erp_admin` |
| `Database__Password` | Database password merged into the connection string when it has none (compose takes it from `POSTGRES_PASSWORD`) | Yes, unless in the connection string | `<STRONG_PASSWORD>` |
| `Database__MigrateOnStartup` | Apply EF Core migrations at startup | No | `false` (compose default `true`) |
| `SUPERADMIN_EMAIL` / `SUPERADMIN_PASSWORD` | Initial SuperAdmin, created when both are set and none exists. Outside Development startup fails when the password is shorter than 12 characters, lacks letters or digits, or is a known sample value | First deployment | `<admin email>` / `<strong password>` |
| `Jwt__Key` | Secret key for HMAC-SHA256 signing. Startup fails outside Development when it is missing, shorter than 32 characters, or the retired sample value | Yes | `<openssl rand -base64 48>` |
| `Jwt__AccessTokenMinutes` | Access token lifetime | No | `15` |
| `Cors__AllowedOrigins__0` (`__1`, ...) | Browser origins allowed outside Development (compose: `CORS_ALLOWED_ORIGIN`) | For browser clients | `https://portal.example.com` |
| `ForwardedHeaders__KnownProxies__0` / `ForwardedHeaders__KnownNetworks__0` | Reverse proxy IPs or CIDR ranges trusted for `X-Forwarded-For` / `X-Forwarded-Proto` (compose: `FORWARDED_HEADERS_KNOWN_NETWORK`) | Behind a proxy | `172.18.0.0/16` |
| `Auth__SessionCacheSeconds` | How long user/tenant session state is cached | No | `30` |
| `Auth__HubRevalidationSeconds` | How often open SignalR connections are re-checked and revoked ones closed (5 to 300) | No | `30` |
| `Payments__PendingChargeTimeoutMinutes` | A payment still `Pending`, or an online booking still awaiting payment on a claimed slot, after this many minutes moves to manual review; compose: `PAYMENTS_PENDING_CHARGE_TIMEOUT_MINUTES` | No | `15` |
| `Cache__Provider` | `Memory` (single instance) or `Redis` (several instances share session revocation, login lockout and the SignalR backplane); compose: `CACHE_PROVIDER` | With more than one instance | `Memory` |
| `Cache__RedisConnection` | StackExchange.Redis connection string, required when the provider is `Redis`; compose: `CACHE_REDIS_CONNECTION` | With Redis | `redis:6379` |
| `Cache__RedisInstanceName` | Key prefix in Redis | No | `healthcare-erp:` |
| `Outbox__MaxAttempts` | Delivery attempts before a cross-module event is dead-lettered; compose: `OUTBOX_MAX_ATTEMPTS` | No | `8` |
| `Outbox__BaseRetryDelaySeconds` | First retry delay, doubled on every attempt (capped by `Outbox__MaxRetryDelaySeconds`, default 3600); compose: `OUTBOX_BASE_RETRY_DELAY_SECONDS` | No | `5` |
| `Idempotency__RetentionHours` | How long a stored idempotent response (`Idempotency-Key`) is replayed before it is purged; compose: `IDEMPOTENCY_RETENTION_HOURS`. Also `Idempotency__InProgressTimeoutSeconds` (120), `Idempotency__MaxStoredResponseBytes` (1048576), `Idempotency__CleanupIntervalMinutes` (60) | No | `24` |
| `Sync__OperationalWindowDays` | Offline change feeds for slots and bookings include records scheduled from this many days ago; compose: `SYNC_OPERATIONAL_WINDOW_DAYS` | No | `30` |
| `Outbox__LeaseSeconds` / `Outbox__PollIntervalMilliseconds` / `Outbox__BatchSize` | Claim lease (renewed before each message of a batch), background polling interval, and messages per pass | No | `60` / `2000` / `50` |
| `Outbox__ProcessedRetentionDays` / `Outbox__InboxRetentionDays` | Days a processed cross-module event and an inbox record are kept before the retention job deletes them (dead letters stay until resolved). Also `Outbox__RetentionBatchSize` (1000), `Outbox__RetentionIntervalMinutes` (60), `Outbox__RetentionEnabled` (`true`) | No | `7` / `30` |
| `Jwt__Issuer` | JWT issuer validation claim | Yes | `healthcare-erp-api` |
| `Jwt__Audience` | JWT audience validation claim | Yes | `healthcare-erp-clients` |
| `Video__Provider` | `Jitsi` (self-hosted Jitsi Meet with JWT authentication) or `JaaS` (8x8 Jitsi as a Service, for demos and testing); compose: `VIDEO_PROVIDER` | No | `Jitsi` |
| `Video__TokenLifetimeMinutes` | Lifetime of each participant video token (1 to 60); clients call `join-video` again for a fresh token; compose: `VIDEO_TOKEN_LIFETIME_MINUTES` | No | `10` |
| `Video__ServerUrl` | `Jitsi` mode: base URL of your Jitsi server, `https` outside Development; public `meet.jit.si` is refused outside Development; compose: `VIDEO_SERVER_URL` | Yes (`Jitsi` mode) | `https://video.yourdomain.com` |
| `Jitsi__AppId` | `iss` of the participant tokens; must equal `JWT_APP_ID` on the Jitsi server; compose: `JITSI_APP_ID` | No | `healthcare-erp` |
| `Jitsi__AppSecret` | HS256 signing secret, equal to `JWT_APP_SECRET` on the Jitsi server, at least 32 characters; required outside Development unless an RSA key is set (startup fails otherwise); in Development a missing value becomes a random per-process secret; compose: `JITSI_APP_SECRET` | Yes (`Jitsi` mode, outside Development) | `<openssl rand -hex 32>` |
| `Jitsi__PrivateKey` / `Jitsi__PrivateKeyPath` + `Jitsi__KeyId` | Alternative to the secret: RS256 signing (PEM inline with `\n` escapes, or a file such as a Docker secret) for a Jitsi server that verifies tokens through an ASAP key server; at least 2048 bits; not together with `Jitsi__AppSecret` | No | `/run/secrets/jitsi_jwt.pem`, `erp/participants-1` |
| `Jitsi__Audience` / `Jitsi__Subject` | `aud` and `sub` of the participant tokens (`sub` is the Jitsi XMPP domain, or `*`); compose: `JITSI_AUDIENCE`, `JITSI_SUBJECT` | No | `jitsi` / `*` |
| `Jitsi__EndMeeting__Url` | Optional: prosody `mod_muc_end_meeting` endpoint, called server to server when a call ends so the room closes for everyone; compose: `JITSI_END_MEETING_URL` | No | `http://prosody:5280/end-meeting` |
| `Jitsi__EndMeeting__MucDomain` | XMPP MUC domain of the rooms (docker-jitsi-meet `XMPP_MUC_DOMAIN`); compose: `JITSI_END_MEETING_MUC_DOMAIN` | No | `muc.meet.jitsi` |
| `Jitsi__EndMeeting__KeyId` + `Jitsi__EndMeeting__PrivateKey` / `__PrivateKeyPath` | RS256 key of the end-meeting system token; its public key is served by the key server named in prosody `prosody_password_public_key_repo_url`; required when the URL is set. Also `Jitsi__EndMeeting__Issuer` (default `Jitsi__AppId`) and `__Audience` (default `jitsi`); compose: `JITSI_END_MEETING_KEY_ID`, `JITSI_END_MEETING_PRIVATE_KEY` | With the URL | `erp/system-1` |
| `JaaS__AppId` / `JaaS__KeyId` / `JaaS__PrivateKey` (or `JaaS__PrivateKeyPath`) | `JaaS` mode: app id (`vpaas-magic-cookie-...`), full key id (`<app id>/<key>`), and the RSA private key from the JaaS console (PEM, `\n` escapes allowed); `JaaS__ServerUrl` defaults to `https://8x8.vc`; compose: `JAAS_APP_ID`, `JAAS_KEY_ID`, `JAAS_PRIVATE_KEY` | Yes (`JaaS` mode) | `vpaas-magic-cookie-<id>` |
| `FileStorage__Provider` | `S3` (every environment) or `Local` (Development only; startup fails elsewhere). Empty: `Local` in Development, `S3` otherwise | No | `S3` |
| `FileStorage__S3__ServiceUrl` | S3 endpoint the API and the media worker call (compose: `http://seaweedfs:8333`) | Yes (S3) | `http://seaweedfs:8333` |
| `FileStorage__S3__PublicServiceUrl` | Endpoint clients reach; pre-signed links are signed for this host (compose: `S3_PUBLIC_URL`) | Yes when it differs | `https://files.example.com` |
| `FileStorage__S3__Bucket` / `__Region` / `__ForcePathStyle` | Bucket (created in the background when missing, `__CreateBucketIfMissing`), signing region, path-style addressing; compose: `S3_BUCKET` | No | `healthcare-erp` / `us-east-1` / `true` |
| `FileStorage__S3__AccessKey` / `FileStorage__S3__SecretKey` | Storage credentials; the secret must be at least 16 characters and not a sample value outside Development; compose: `S3_ACCESS_KEY`, `S3_SECRET_KEY` (required) | Yes (S3) | `<secret>` |
| `FileStorage__RootPath` | Development only (`Local` provider): directory outside `wwwroot`, shared by the API and the media worker | No | `App_Data/uploads` |
| `Media__*` | Limits: `ImageMaxBytes` (10 MB), `VideoMaxBytes` (25 MB), `PdfMaxBytes` (15 MB), `VoiceNoteMaxBytes` (5 MB), `VideoMaxSeconds` (60), `VoiceNoteMaxSeconds` (120), `VoiceNotesEnabled`, `HeicEnabled` (default `false`: HEIC refused; compose `MEDIA_HEIC_ENABLED`), `ConsultationQuotaBytes` (200 MB), `PatientDocumentsQuotaBytes` (500 MB), `PartitionQuotaBytes` (50 GB per tenant, consultant or patient; a tenant plan may set its own), `UploadRequestsPerMinutePerPartition` (60), `UploadRequestsPerMinutePerUser` (20), `UploadLinkMinutes` (15), `DownloadLinkMinutes` (5), `ConfirmWindowMinutes` (60), `HiddenDocumentRetentionDays` (unset: files of documents hidden by patients are kept; set after legal review; compose `MEDIA_HIDDEN_DOCUMENT_RETENTION_DAYS`), `HiddenDocumentPurgeIntervalMinutes` (60). Set the same limits on the API and the media worker | No | see `appsettings.json` |
| `Billing__GraceDays` | Days a module stays writable after its paid period ends; compose `BILLING_GRACE_DAYS` | No | `7` |
| `Billing__ReminderDays__0..n`, `Billing__LifecycleIntervalMinutes`, `Billing__AccessCacheSeconds` | Renewal reminder stages (default 30, 7, 1 days), lifecycle job interval (60), module access and plan limit cache per API instance (60 seconds). With `Cache__Provider=Redis` a billing change is evicted on every instance at once over Redis pub/sub; this time is only the fallback when a message is lost (and the delay on several instances without Redis) | No | see `appsettings.json` |
| `Billing__PriceCacheSeconds` | Current-price lookups (`IPriceListReader`) cached per API instance; the instance that changes a price list evicts at once, other instances see the change within this time; `0` turns the cache off | No | `60` |
| `Encryption__LookupHashKey` (`ENCRYPTION_LOOKUP_HASH_KEY`) | HMAC-SHA256 key of the lookup hash used to search national ids and passport numbers exactly and keep them unique: base64 of 32 random bytes, a different key from `Encryption__FieldKey`. Startup fails outside Development when it is missing, malformed, not 32 bytes, not random, or equal to the field key. Back it up and never change it casually: a new key makes every stored number unsearchable and breaks duplicate checks until the numbers are re-hashed (no re-hash tool yet) | Yes | `<openssl rand -base64 32>` |
| `Encryption__FieldKey` | AES-256-GCM key for consultant payout account details and patients' national ids and passport numbers: base64 of 32 random bytes (`openssl rand -base64 32`). Startup fails outside Development when it is missing, malformed, not 32 bytes or not random. Back it up: without it stored payout accounts cannot be decrypted (payouts to them fail safely and return the money) | Yes | `<openssl rand -base64 32>` |
| `Encryption__FieldKeyId`, `Encryption__RetiredFieldKeys__<id>` | Id stored with every encrypted value (default `k1`); to rotate, set a new key and id and keep each old key under its id so old values stay readable | No | `k1` |
| `Payouts__Enabled` | Weekly consultant payouts. Unset: on in Development (mock provider), off elsewhere. No payout provider is integrated yet, so keep it `false` in production; `true` without a registered provider stops startup. While off, statements are still written and balances wait | No | `false` |
| `Notifications__Channels__Push__Provider`, `Notifications__Channels__Email__Provider`, `Notifications__Channels__Sms__Provider`, `Notifications__Channels__WhatsApp__Provider` | Provider of each external notification channel: push `Fcm` or `Disabled`, email `Smtp` or `Disabled`, SMS and WhatsApp `Disabled` (no real provider yet). Unset means `Disabled` outside Development; `Development` is refused outside Development; a real provider without its settings stops startup. Compose passes `NOTIFICATIONS_PUSH_PROVIDER`, `NOTIFICATIONS_EMAIL_PROVIDER`, `NOTIFICATIONS_SMS_PROVIDER`, `NOTIFICATIONS_WHATSAPP_PROVIDER` (default `Disabled`) | No | `Disabled` |
| `Notifications__Fcm__ProjectId`, `Notifications__Fcm__ServiceAccountJson` | Firebase Cloud Messaging project and service account key (JSON, a secret: set it only through the environment). Required when push is `Fcm` | With `Fcm` | empty |
| `Notifications__Smtp__Host`, `__Port`, `__UseSsl`, `__Username`, `__Password`, `__FromAddress` | SMTP server for email (`SMTP_HOST`, `SMTP_PORT`, `SMTP_USE_SSL`, `SMTP_USERNAME`, `SMTP_PASSWORD`, `SMTP_FROM_ADDRESS`). Host and from address are required when email is `Smtp`. `docker compose --profile dev up` also starts `mailpit` (SMTP 1025, inbox on `http://localhost:8025`) for local testing | With `Smtp` | empty |
| `Notifications__MaxAttempts`, `Sessions__IdleEndMinutes` | Delivery attempts before a notification delivery fails (retry delay doubles from 30 seconds), and minutes without a request after which a sign-in session is recorded as expired (the refresh token resumes it) | No | `5`, `720` |
| `Notifications__DeliveryRetentionDays` | Days a finished external delivery (sent, failed or skipped) is kept before the retention job deletes it; queued deliveries and the in-app notification are never deleted. Also `Notifications__DeliveryRetentionBatchSize` (1000), `Notifications__DeliveryRetentionIntervalMinutes` (60), `Notifications__DeliveryRetentionEnabled` (`true`); compose: `NOTIFICATIONS_DELIVERY_RETENTION_DAYS` | No | `90` |
| `RateLimiting__TenantRequestsPerMinute` | API requests per minute shared by all signed-in users of one tenant, counted per API instance (a sliding one-minute window); a tenant plan's `apiRequestsPerMinute` overrides it. Over the limit the API answers `429 TENANT_RATE_LIMITED` with `Retry-After`; SuperAdmin, patients and independent consultants are not counted. Compose: `RATE_LIMITING_TENANT_REQUESTS_PER_MINUTE` | No | `3000` |
| `Telemetry__OtlpEndpoint`, `Telemetry__OtlpProtocol`, `Telemetry__ServiceName`, `Telemetry__SampleRatio` | OpenTelemetry traces and metrics exported over OTLP to a collector (for example `http://otel-collector:4317` with `Grpc`, or port 4318 with `HttpProtobuf`). Empty endpoint: nothing is collected or exported. Service name `healthcare-erp-api`, sample ratio `1.0` of new traces. Compose: `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_PROTOCOL` | No | empty |
| `Logging__Console__FormatterName` | Console log format: `json` (default outside Development; one JSON object per line with `TraceId` and `SpanId` in the scopes, so a log line joins its trace) or `simple` | No | `json` |
| `Payouts__HoldDays`, `Payouts__MinimumAmount`, `Payouts__WeeklyRunDay`, `Payouts__RunAtLocalTime`, `Payouts__TimeZone`, `Payouts__AccountChangeHoldHours`, `Payouts__CheckIntervalMinutes`, `Payouts__ProcessingTimeoutMinutes`, `Payouts__StatementIssuerName` | Consultant payouts: earnings payable 3 days after completion, minimum payout 100, weekly run `Sunday` at `06:00` in `Africa/Cairo` (the image includes `tzdata`; an unknown zone stops startup), 48-hour hold after a payout account change, scheduler tick every 15 minutes, a payout stuck in the provider call for 30 minutes goes to manual review, issuer name printed on statements | No | see `appsettings.json` |
| `HospitalBookings__TimeZone`, `HospitalBookings__ReminderHoursBefore`, `HospitalBookings__RemindersBackgroundEnabled`, `HospitalBookings__ReminderPollSeconds`, `HospitalBookings__WaitlistOfferMinutes`, `HospitalBookings__CheckInTokenMinutes`, `HospitalBookings__CheckInOpensMinutesBefore` | Front desk and patient experience: local time zone of working hours, waitlist days and the queue display (`Africa/Cairo`, needs `tzdata`), reminders 24 hours ahead checked every 300 seconds (safe on several instances), waitlist offers held 30 minutes, QR check-in codes valid 10 minutes from 2 hours before the appointment. Compose passes `HOSPITAL_TIME_ZONE` and `REMINDER_HOURS_BEFORE` | No | see `appsettings.json` |
| `HospitalBookings__ActionTokenKey` | Base64 key signing reminder links and QR check-in codes (a secret; at least 32 random bytes). Empty: derived from `Jwt__Key`, so rotating the JWT key invalidates outstanding links. Compose passes `BOOKING_ACTION_TOKEN_KEY` | No | derived |
| `Notifications__BookingActionBaseUrl` | The web page that receives reminder links (`?action=confirm&token=...`) and posts the token to `/api/v1/hospital-bookings/booking-links/confirm` or `/cancel`. Empty: the email reminder has no links and the tokens reach the app only. Compose passes `BOOKING_ACTION_BASE_URL` | No | empty |
| `RateLimiting__PatientSearchPermitLimit`, `RateLimiting__PatientSearchWindowSeconds`, `RateLimiting__BookingLinkPermitLimit` | Patient search per signed-in user (30 per 60 seconds) and anonymous booking links per client address (20 per minute); behind a proxy, set `ForwardedHeaders__KnownProxies` so the client address is real | No | 30, 60, 20 |
| `RateLimiting__QueueDisplayPermitLimit` | Requests per minute per client address to the queue display device feed (`X-Display-Key`); several screens behind one address share it; compose: `RATE_LIMITING_QUEUE_DISPLAY_PERMIT_LIMIT` | No | 120 |
| `ConnectionStrings__ReportingReplica` | Connection string of a PostgreSQL streaming replica for the reporting engine (a login with read access to every module schema). Empty: reports run on the primary. Report commands always run in a read-only transaction | No | empty |
| `Reporting__TimeZone`, `Reporting__CommandTimeoutSeconds`, `Reporting__MinimumGroupSize`, `Reporting__MaxGroups`, `Reporting__MaxExportRows`, `Reporting__MaxPdfRows`, `Reporting__ExportRetentionDays`, `Reporting__DownloadLinkMinutes`, `Reporting__BackgroundEnabled`, `Reporting__PollIntervalSeconds`, `Reporting__ExportLeaseMinutes`, `Reporting__MaxExportAttempts`, `Reporting__ExportsPerPass`, `Reporting__SchedulesPerPass` | Reporting engine: periods and schedules in `Africa/Cairo` (needs `tzdata`), 60-second command timeout, groups of at least 5 patients for research and clinical aggregates, at most 5000 groups per run, export limits (50 000 rows, 2000 for PDF), export files kept 7 days, 5-minute download links, the background job (schedules, exports, purge every 10 seconds; safe on several instances), 10-minute export lease, 3 attempts | No | see `appsettings.json` |
| `Console__ChurnAfterDays`, `Console__MaxExportRows`, `Console__AtRiskTrendPercent`, `Console__AtRiskInactiveDays`, `Console__RenewalDueDays`, `Console__UsageSnapshotIntervalMinutes`, `Console__UsageBackfillDays` | SuperAdmin console: churn after 30 days without renewal, synchronous export limit (10 000 rows), at-risk thresholds (-30 % usage, 14 days without sign-in), renewal-due window (30 days), daily usage snapshot job interval (60 minutes; one instance at a time) and the days computed on its first run (60) | No | see `appsettings.json` |
| `MediaWorker__*` (worker only) | `Concurrency` (2), `MaxConcurrentPerPartition` (1), `MaxAttempts` (5), `RetryBaseSeconds` (30), `LeaseSeconds` (300), `MalwareScanner` (`ClamAV`; `None` only in Development), `ClamAvHost`/`ClamAvPort`, tool paths (`FfprobePath`, `FfmpegPath`, `HeifConvertPath`, `PdfToPpmPath`), `ToolTimeoutSeconds`, `TempPath`, `HeartbeatFile` | No | see `mediaworker.json` |
| `RateLimiting__AuthPermitLimit` | Fixed-window permit limit per IP for auth endpoints | No | `10` |
| `RateLimiting__AuthWindowSeconds` | Fixed-window duration in seconds for auth rate limiting | No | `60` |
| `RateLimiting__LoginMaxFailures` / `RateLimiting__LoginLockoutMinutes` | Per-identifier login lockout | No | `5` / `15` |

`docker-compose.yml` has no secret defaults: `POSTGRES_PASSWORD`, `JWT_KEY`, `S3_ACCESS_KEY` and `S3_SECRET_KEY` are required (`${VAR:?...}`), PostgreSQL is published on `127.0.0.1` only, so copy `.env.example` to `.env` and fill them before any `docker compose` command, including `docker compose up -d postgres`. The video keys depend on `VIDEO_PROVIDER`, so compose passes them through empty when unset and the API itself refuses to start when the selected mode is incomplete (for `Jitsi`: `VIDEO_SERVER_URL` and `JITSI_APP_SECRET`; for `JaaS`: `JAAS_APP_ID`, `JAAS_KEY_ID`, `JAAS_PRIVATE_KEY`).

## 3b. Several API Instances and Redis

Cross-module events go through each module's transactional outbox. Messages are claimed with `FOR UPDATE SKIP LOCKED` and a lease, so any number of API instances can run the background dispatcher; a message held by a crashed instance is picked up again when its lease expires. Dead-lettered messages are listed for SuperAdmin at `GET /api/admin/outbox`.

Session revocation state and login lockout counters live in `IDistributedCache`. With one instance the default in-memory provider is enough. With several instances use Redis so a deactivation or a lockout applies on every instance; the same Redis then serves as the SignalR backplane, so notifications and chat messages reach clients connected to any instance, and carries billing cache evictions (pub/sub channel `<Cache__RedisInstanceName>billing-cache-evictions`), so a subscription or plan change applies on every instance at once:

```bash
# in .env: CACHE_PROVIDER=Redis (CACHE_REDIS_CONNECTION defaults to redis:6379)
docker compose up -d
```

Per-tenant API rate limits (`RateLimiting__TenantRequestsPerMinute`) are counted on each instance, so with N instances behind a balancer a tenant can make up to N times the limit; set the value per instance accordingly.

The `redis` service runs Valkey, a BSD-licensed server that speaks the Redis protocol (Redis 7.4 and later 7.x are source-available only); the service name, port and `StackExchange.Redis` client are unchanged. `REDIS_IMAGE` replaces the image, but the compose `command` and health check call `valkey-server` and `valkey-cli`, so a Redis image (for example `redis:7.2-alpine`) also needs `redis-server` and `redis-cli` there. It always starts with the stack, has no published port, and keeps no data on disk; with `CACHE_PROVIDER=Memory` it stays idle. Losing it only drops cached session state (reloaded from the database) and lockout counters. For a managed Redis, point `CACHE_REDIS_CONNECTION` at it (for example `host:6380,password=...,ssl=true`) and keep the password in the environment, never in a committed file.

Files are in S3-compatible storage, so any number of API instances and media workers can run; none of them keeps files on its own disk.

## 3c. File Storage, Malware Scanning and the Media Worker

- `seaweedfs` (S3 API on port 8333, data in the `seaweed_data` volume): the S3 identity is written from `S3_ACCESS_KEY`/`S3_SECRET_KEY` when the container starts. Clients upload and download directly with pre-signed links signed for `S3_PUBLIC_URL`, so publish it through your reverse proxy with TLS (for example `https://files.example.com` proxied to `seaweedfs:8333`, request body limit at least 30 MB). Keep the server in an Egyptian data center (health files stay in Egypt). Pin `SEAWEEDFS_IMAGE` to a tested version in production.
- `clamav` (clamd on port 3310, internal only; signatures in `clamav_db`): the first start downloads the signature database, which takes several minutes; until then uploads wait in quarantine and are retried. ClamAV needs about 1.5 to 2 GB of memory.
- `media-worker` (image `backend/Dockerfile.mediaworker`, with ffmpeg, libheif tools and poppler): claims confirmed uploads from `core.stored_files`, validates and cleans them, writes the clean objects, and marks files ready. Limited by `MEDIA_WORKER_CPUS` and `MEDIA_WORKER_MEMORY`; scale it with more replicas or `MEDIA_WORKER_CONCURRENCY`, and keep `MEDIA_WORKER_MAX_PER_TENANT` low so one tenant cannot occupy all workers. Its health check watches a heartbeat file touched after every queue poll. It does not migrate the database: start it after the API applied the migrations.
- Storage layout: `quarantine/<partition>/<fileId>` for uploads waiting for the worker, `files/<partition>/<fileId>/original.<ext>`, `thumbnail.jpg`, `preview.jpg` for clean files; `<partition>` is `tenants/<id>`, `consultants/<id>` or `patients/<id>`.
- Operations the code does not do and the storage server must: encryption at rest (SeaweedFS volume encryption or an encrypted disk), a lifecycle rule that deletes `quarantine/` objects older than 2 days (rejected or abandoned uploads whose deletion failed), moving old `files/` objects to cheaper storage if wanted, and backups of the `seaweed_data` volume (or a SeaweedFS replica) to a second location in Egypt.
- HEIC is refused by default (`MEDIA_HEIC_ENABLED=false`; the apps convert photos to JPEG). An operator who switches it on needs a libheif build with the HEVC (libde265) decoder in the worker image (check it once with an iPhone photo after building); the worker then requires `heif-convert` at startup.
- Hidden patient documents: with `MEDIA_HIDDEN_DOCUMENT_RETENTION_DAYS` unset (the default) their files are kept and the API logs a warning at startup; once set, the API purges them after that many days.
- Development without Docker: the API uses the local adapter under `FileStorage:RootPath`; run the worker with `dotnet run --project backend/src/Erp.MediaWorker` (Development, malware scanner `None`, same `RootPath`, default `../Erp.Api/App_Data/uploads`).

## 3d. Payment Gateway

No real payment gateway adapter exists yet; the mock gateway is registered only in Development. In every other environment the routes that charge or refund (consultation checkout, paid online hospital bookings, tenant and consultant `approve-refund`) answer `503 PAYMENTS_UNAVAILABLE` and charge nothing; everything else, including free follow-up bookings, desk payments and walk-ins, keeps working. Registering a real `IPaymentGateway` adapter (the provider must support payouts) enables these routes with no other change.

## 3a. Health Check

Both checks are anonymous in every environment and answer only the overall status as plain text, never which dependency failed or why (failures are in the logs).

- `GET /health` (liveness): the database is reachable (`CanConnectAsync`); `200 Healthy` or `503 Unhealthy`. The image `HEALTHCHECK` calls `curl -fsS http://localhost:5000/health`; use it to restart a dead container.
- `GET /health/ready` (readiness): the database, Redis when `Cache__Provider=Redis` (a ping), and object storage (a metadata request). Database or Redis down: `503 Unhealthy`, take the instance out of the load balancer. Storage down: `200 Degraded`, the instance keeps serving (file operations answer `503 STORAGE_UNAVAILABLE` on their own). Each check times out after 5 seconds. Point the load balancer's readiness probe here.

## 3e. Observability

- Logs: JSON lines on the console (`Logging__Console__FormatterName=json`, the default outside Development) with `TraceId` and `SpanId` in the scopes.
- Traces and metrics: set `Telemetry__OtlpEndpoint` to a local OpenTelemetry collector (for example the `otel/opentelemetry-collector-contrib` image next to the stack, forwarding to Jaeger, Tempo or Prometheus). Exported: incoming HTTP requests (span named by method and route template), database commands, SignalR hub method calls, one span per outbox message handled, one span per background job pass, and the framework meters (HTTP server, Kestrel, SignalR connections, rate limiting, EF Core, Npgsql pool, runtime) plus `erp.outbox.messages`, `erp.outbox.message.duration`, `erp.job.runs`, `erp.job.duration`, `erp.rate_limit.rejections` and `erp.retention.deleted`.
- Privacy: spans keep route templates (`http.route`) and drop raw paths, query strings, connection strings and exception messages; labels are module, event type, job, outcome, policy and table names only, never tenant, user or patient ids. Database spans keep the SQL text, which is parameterized. Database commands outside a request, job or outbox span (the pollers) are not traced.

---

## 4. Reverse Proxy Configuration (Nginx & Traefik)

The API hosts both REST Minimal APIs and real-time WebSockets (SignalR) at `/hubs/consultation` and `/hubs/notifications`. The reverse proxy MUST forward HTTP/1.1 WebSocket headers and `X-Forwarded-For` / `X-Forwarded-Proto`, and the proxy's address or network must be listed in `ForwardedHeaders__KnownProxies__N` or `ForwardedHeaders__KnownNetworks__N`; otherwise every client shares the proxy's IP in the per-IP auth rate limiter.

### 4.1 Nginx Reference Configuration

```nginx
upstream erp_backend {
    server erp-api:5000;
    keepalive 32;
}

server {
    listen 80;
    server_name api.healthcare.local;
    return 301 https://$host$request_uri;
}

server {
    listen 443 ssl http2;
    server_name api.healthcare.local;

    ssl_certificate /etc/ssl/certs/api.healthcare.local.crt;
    ssl_certificate_key /etc/ssl/private/api.healthcare.local.key;
    ssl_protocols TLSv1.2 TLSv1.3;
    ssl_ciphers HIGH:!aNULL:!MD5;

    # General REST API proxy
    location / {
        proxy_pass http://erp_backend;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }

    # SignalR Real-Time WebSocket Hub (Requires Upgrade headers)
    location /hubs/ {
        proxy_pass http://erp_backend;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_cache_bypass $http_upgrade;

        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;

        # WebSocket timeouts
        proxy_read_timeout 3600s;
        proxy_send_timeout 3600s;
    }
}
```

---

## 5. Telehealth Video Server Hosting Options

The API issues real Jitsi JWTs: one per participant, valid only for one room (a random 128-bit name per call) and for `Video__TokenLifetimeMinutes` (default 10), with the moderator flag for the consultant and recording, live streaming, transcription and dial-out disabled. The consultant receives its token from `POST /api/v1/consultations/{id}/start-video`, and each participant can get its own from `POST /api/v1/consultations/{id}/join-video` while the call is active. The video server must enforce these tokens: a server that lets guests in without a token defeats them. Switching between the options is a configuration change only.

### Option A: JaaS (demos and testing)
- Create a JaaS account (free developer tier), then in the console create an API key: download the private key and note the app id (`vpaas-magic-cookie-...`) and the full key id (`<app id>/<key>`).
- Configuration (`.env`):
  ```ini
  VIDEO_PROVIDER=JaaS
  JAAS_APP_ID=<vpaas-magic-cookie-...>
  JAAS_KEY_ID=<vpaas-magic-cookie-.../key>
  JAAS_PRIVATE_KEY=<PEM with line breaks written as \n>
  ```
- Rooms are `https://8x8.vc/<app id>/<room>`; the API returns `roomName` with the app id prefix, ready for the Jitsi SDKs.
- JaaS has no API to close a room, so when a call ends the API stops issuing tokens for it and already issued tokens expire within the token lifetime; clients hang up on `VideoCallEnded`.
- JaaS runs outside Egypt: use it for demos and testing, never for real patients.

### Option B: Self-hosted Jitsi Meet with JWT authentication (real patients)
- Full step-by-step setup with docker-jitsi-meet, JWT authentication, a TURN server, peer-to-peer for two-person calls, and the optional end-meeting endpoint: [`docs/JITSI_SELF_HOSTING.md`](JITSI_SELF_HOSTING.md).
- Configuration (`.env`):
  ```ini
  VIDEO_PROVIDER=Jitsi
  VIDEO_SERVER_URL=https://video.yourdomain.com
  JITSI_APP_ID=healthcare-erp            # = JWT_APP_ID on the Jitsi server
  JITSI_APP_SECRET=<openssl rand -hex 32> # = JWT_APP_SECRET on the Jitsi server
  ```
- Public `meet.jit.si` does not enforce this platform's tokens: the API allows it only in Development and refuses to start with it in any other environment.

---

## 6. Multi-Stage Production Dockerfile

The media worker has its own image, `backend/Dockerfile.mediaworker` (same build stage, `aspnet:9.0-alpine` runtime plus `ffmpeg`, `libheif-tools` and `poppler-utils`, a heartbeat health check, entry point `Erp.MediaWorker.dll`). Reference API `Dockerfile` at `backend/Dockerfile` alongside `backend/.dockerignore` (excluding `**/bin/` and `**/obj/` so container `obj/` restore assets are never overwritten by host build artifacts):

```dockerfile
# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:9.0-alpine AS build
WORKDIR /app

COPY src/Erp.slnx ./src/
COPY src/Erp.Api/Erp.Api.csproj ./src/Erp.Api/
COPY src/Erp.MediaWorker/Erp.MediaWorker.csproj ./src/Erp.MediaWorker/
COPY src/Erp.SharedKernel/Erp.SharedKernel.csproj ./src/Erp.SharedKernel/
COPY src/Modules/Erp.Modules.Core/Erp.Modules.Core.csproj ./src/Modules/Erp.Modules.Core/
COPY src/Modules/Erp.Modules.Consultations/Erp.Modules.Consultations.csproj ./src/Modules/Erp.Modules.Consultations/
COPY src/Modules/Erp.Modules.HospitalBookings/Erp.Modules.HospitalBookings.csproj ./src/Modules/Erp.Modules.HospitalBookings/
COPY src/Modules/Erp.Modules.Accounting/Erp.Modules.Accounting.csproj ./src/Modules/Erp.Modules.Accounting/
COPY src/Modules/Erp.Modules.Inpatient/Erp.Modules.Inpatient.csproj ./src/Modules/Erp.Modules.Inpatient/
COPY tests/Erp.Tests/Erp.Tests.csproj ./tests/Erp.Tests/

RUN dotnet restore src/Erp.slnx

COPY src/ ./src/

RUN dotnet publish src/Erp.Api/Erp.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Stage 2: Minimal Alpine Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0-alpine AS runtime
WORKDIR /app

RUN apk add --no-cache curl tzdata \
    && addgroup -S appgroup \
    && adduser -S appuser -G appgroup \
    && mkdir -p /app/App_Data/uploads \
    && chown -R appuser:appgroup /app/App_Data

USER appuser

COPY --from=build --chown=appuser:appgroup /app/publish .

ENV ASPNETCORE_URLS=http://+:5000 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    FileStorage__RootPath=/app/App_Data/uploads

EXPOSE 5000

HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD curl -fsS http://localhost:5000/health || exit 1

ENTRYPOINT ["dotnet", "Erp.Api.dll"]
```

---

## 7. Production Docker Compose Stack

The repository's `docker-compose.yml` (aligned with `.env.example`) is the reference; it defines these services:

| Service | Image | Purpose | Persistent volume | Published port |
|---|---|---|---|---|
| `postgres` | `postgres:18-alpine` | Database (one schema per module) | `pgdata` | `127.0.0.1:5433` |
| `redis` | `valkey/valkey:8-alpine` | Shared cache and SignalR backplane (used when `CACHE_PROVIDER=Redis`) | none | none |
| `seaweedfs` | `chrislusf/seaweedfs` | S3-compatible health file storage | `seaweed_data` | `8333` (put TLS in front) |
| `clamav` | `clamav/clamav:stable` | Malware scanning (clamd) | `clamav_db` | none |
| `mailpit` (profile `dev`) | `axllent/mailpit` | Local mail catcher for the SMTP email provider; never used in production | none | `127.0.0.1:8025` (inbox), `127.0.0.1:1025` (SMTP) |
| `media-worker` | `backend/Dockerfile.mediaworker` | Upload validation, scanning, cleaning, previews; CPU and memory limited | none | none |
| `api` | `backend/Dockerfile` | REST API and SignalR hubs; migrates on start | none | `5000` |

`S3_ACCESS_KEY`, `S3_SECRET_KEY`, `POSTGRES_PASSWORD` and `JWT_KEY` are required (`${VAR:?...}`). The extract below shows the PostgreSQL, Redis and API services; the `seaweedfs`, `clamav` and `media-worker` services are described in section 3c and defined in `docker-compose.yml`:

```yaml
services:
  postgres:
    image: ${POSTGRES_IMAGE:-postgres:18-alpine}
    container_name: erp_postgres
    restart: unless-stopped
    environment:
      POSTGRES_DB: ${POSTGRES_DB:-healthcare_erp}
      POSTGRES_USER: ${POSTGRES_USER:-erp_admin}
      POSTGRES_PASSWORD: ${POSTGRES_PASSWORD:?POSTGRES_PASSWORD is required}
    volumes:
      - pgdata:/var/lib/postgresql
    ports:
      - "127.0.0.1:${POSTGRES_PORT:-5433}:5432"
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U ${POSTGRES_USER:-erp_admin} -d ${POSTGRES_DB:-healthcare_erp}"]
      interval: 10s
      timeout: 5s
      retries: 5

  # Shared cache and SignalR backplane for several API instances; used when CACHE_PROVIDER=Redis.
  redis:
    image: ${REDIS_IMAGE:-valkey/valkey:8-alpine}
    container_name: erp_redis
    restart: unless-stopped
    command: ["valkey-server", "--appendonly", "no", "--save", ""]
    healthcheck:
      test: ["CMD", "valkey-cli", "ping"]
      interval: 10s
      timeout: 3s
      retries: 5

  api:
    build:
      context: ./backend
      dockerfile: Dockerfile
    container_name: erp_api
    restart: unless-stopped
    depends_on:
      postgres:
        condition: service_healthy
      redis:
        condition: service_healthy
      seaweedfs:
        condition: service_healthy
    environment:
      - ASPNETCORE_ENVIRONMENT=${ASPNETCORE_ENVIRONMENT:-Production}
      - ASPNETCORE_URLS=http://+:5000
      - ConnectionStrings__DefaultConnection=Host=postgres;Port=5432;Database=${POSTGRES_DB:-healthcare_erp};Username=${POSTGRES_USER:-erp_admin}
      - Database__Password=${POSTGRES_PASSWORD:?POSTGRES_PASSWORD is required}
      - Database__MigrateOnStartup=${DATABASE_MIGRATE_ON_STARTUP:-true}
      - SUPERADMIN_EMAIL=${SUPERADMIN_EMAIL:-}
      - SUPERADMIN_PASSWORD=${SUPERADMIN_PASSWORD:-}
      - Jwt__Key=${JWT_KEY:?JWT_KEY is required}
      - Jwt__Issuer=${JWT_ISSUER:-healthcare-erp-api}
      - Jwt__Audience=${JWT_AUDIENCE:-healthcare-erp-clients}
      # Encrypts consultant payout account details at rest (AES-256-GCM); losing it makes the stored accounts unreadable.
      - Encryption__FieldKey=${ENCRYPTION_FIELD_KEY:?ENCRYPTION_FIELD_KEY is required}
      - Encryption__FieldKeyId=${ENCRYPTION_FIELD_KEY_ID:-k1}
      - Encryption__LookupHashKey=${ENCRYPTION_LOOKUP_HASH_KEY:?ENCRYPTION_LOOKUP_HASH_KEY is required}
      # No payout provider is integrated yet: keep payouts off outside Development (enabling them without one stops startup).
      - Payouts__Enabled=${PAYOUTS_ENABLED:-false}
      # Each notification channel is a real provider (push Fcm, email Smtp) or Disabled; SMS and WhatsApp stay Disabled.
      - Notifications__Channels__Push__Provider=${NOTIFICATIONS_PUSH_PROVIDER:-Disabled}
      - Notifications__Channels__Email__Provider=${NOTIFICATIONS_EMAIL_PROVIDER:-Disabled}
      - Notifications__Channels__Sms__Provider=${NOTIFICATIONS_SMS_PROVIDER:-Disabled}
      - Notifications__Channels__WhatsApp__Provider=${NOTIFICATIONS_WHATSAPP_PROVIDER:-Disabled}
      - Notifications__Fcm__ProjectId=${FCM_PROJECT_ID:-}
      - Notifications__Fcm__ServiceAccountJson=${FCM_SERVICE_ACCOUNT_JSON:-}
      - Notifications__Smtp__Host=${SMTP_HOST:-}
      - Notifications__Smtp__Port=${SMTP_PORT:-587}
      - Notifications__Smtp__UseSsl=${SMTP_USE_SSL:-true}
      - Notifications__Smtp__Username=${SMTP_USERNAME:-}
      - Notifications__Smtp__Password=${SMTP_PASSWORD:-}
      - Notifications__Smtp__FromAddress=${SMTP_FROM_ADDRESS:-}
      - Notifications__MaxAttempts=${NOTIFICATIONS_MAX_ATTEMPTS:-5}
      - Notifications__DeliveryRetentionDays=${NOTIFICATIONS_DELIVERY_RETENTION_DAYS:-90}
      - Sessions__IdleEndMinutes=${SESSIONS_IDLE_END_MINUTES:-720}
      # Reports read from a streaming replica when set; empty means the primary (always in a read-only transaction).
      - ConnectionStrings__ReportingReplica=${REPORTING_REPLICA_CONNECTION:-}
      - Reporting__TimeZone=${REPORTING_TIME_ZONE:-Africa/Cairo}
      # Video keys depend on VIDEO_PROVIDER (Jitsi or JaaS); the API refuses to start when the selected mode is incomplete.
      - Video__Provider=${VIDEO_PROVIDER:-Jitsi}
      - Video__ServerUrl=${VIDEO_SERVER_URL:-}
      - Video__TokenLifetimeMinutes=${VIDEO_TOKEN_LIFETIME_MINUTES:-10}
      - Jitsi__AppId=${JITSI_APP_ID:-healthcare-erp}
      - Jitsi__AppSecret=${JITSI_APP_SECRET:-}
      - Jitsi__Audience=${JITSI_AUDIENCE:-jitsi}
      - Jitsi__Subject=${JITSI_SUBJECT:-*}
      - Jitsi__EndMeeting__Url=${JITSI_END_MEETING_URL:-}
      - Jitsi__EndMeeting__MucDomain=${JITSI_END_MEETING_MUC_DOMAIN:-muc.meet.jitsi}
      - Jitsi__EndMeeting__KeyId=${JITSI_END_MEETING_KEY_ID:-}
      - Jitsi__EndMeeting__PrivateKey=${JITSI_END_MEETING_PRIVATE_KEY:-}
      - JaaS__AppId=${JAAS_APP_ID:-}
      - JaaS__KeyId=${JAAS_KEY_ID:-}
      - JaaS__PrivateKey=${JAAS_PRIVATE_KEY:-}
      - FileStorage__Provider=S3
      - FileStorage__S3__ServiceUrl=http://seaweedfs:8333
      - FileStorage__S3__PublicServiceUrl=${S3_PUBLIC_URL:-http://localhost:8333}
      - FileStorage__S3__Bucket=${S3_BUCKET:-healthcare-erp}
      - FileStorage__S3__AccessKey=${S3_ACCESS_KEY:?S3_ACCESS_KEY is required}
      - FileStorage__S3__SecretKey=${S3_SECRET_KEY:?S3_SECRET_KEY is required}
      - Media__ConsultationQuotaBytes=${MEDIA_CONSULTATION_QUOTA_BYTES:-209715200}
      - Media__PartitionQuotaBytes=${MEDIA_TENANT_QUOTA_BYTES:-53687091200}
      - Media__UploadRequestsPerMinutePerPartition=${MEDIA_UPLOADS_PER_MINUTE_PER_TENANT:-60}
      - Media__UploadRequestsPerMinutePerUser=${MEDIA_UPLOADS_PER_MINUTE_PER_USER:-20}
      - Media__VoiceNotesEnabled=${MEDIA_VOICE_NOTES_ENABLED:-true}
      - Media__HeicEnabled=${MEDIA_HEIC_ENABLED:-false}
      - Media__HiddenDocumentRetentionDays=${MEDIA_HIDDEN_DOCUMENT_RETENTION_DAYS:-}
      - Billing__GraceDays=${BILLING_GRACE_DAYS:-7}
      - RateLimiting__AuthPermitLimit=${RATE_LIMITING_AUTH_PERMIT_LIMIT:-10}
      - RateLimiting__AuthWindowSeconds=${RATE_LIMITING_AUTH_WINDOW_SECONDS:-60}
      - RateLimiting__LoginMaxFailures=${RATE_LIMITING_LOGIN_MAX_FAILURES:-5}
      - RateLimiting__LoginLockoutMinutes=${RATE_LIMITING_LOGIN_LOCKOUT_MINUTES:-15}
      - RateLimiting__QueueDisplayPermitLimit=${RATE_LIMITING_QUEUE_DISPLAY_PERMIT_LIMIT:-120}
      - RateLimiting__TenantRequestsPerMinute=${RATE_LIMITING_TENANT_REQUESTS_PER_MINUTE:-3000}
      # OpenTelemetry traces and metrics go to this OTLP collector endpoint (for example http://otel-collector:4317); empty
      # turns them off.
      - Telemetry__OtlpEndpoint=${OTEL_EXPORTER_OTLP_ENDPOINT:-}
      - Telemetry__OtlpProtocol=${OTEL_EXPORTER_OTLP_PROTOCOL:-Grpc}
      - Cors__AllowedOrigins__0=${CORS_ALLOWED_ORIGIN:-}
      - Cache__Provider=${CACHE_PROVIDER:-Memory}
      - Cache__RedisConnection=${CACHE_REDIS_CONNECTION:-redis:6379}
      - Payments__PendingChargeTimeoutMinutes=${PAYMENTS_PENDING_CHARGE_TIMEOUT_MINUTES:-15}
      - Outbox__MaxAttempts=${OUTBOX_MAX_ATTEMPTS:-8}
      - Outbox__BaseRetryDelaySeconds=${OUTBOX_BASE_RETRY_DELAY_SECONDS:-5}
      - Idempotency__RetentionHours=${IDEMPOTENCY_RETENTION_HOURS:-24}
      - Sync__OperationalWindowDays=${SYNC_OPERATIONAL_WINDOW_DAYS:-30}
      - ForwardedHeaders__KnownNetworks__0=${FORWARDED_HEADERS_KNOWN_NETWORK:-}
    ports:
      - "5000:5000"

volumes:
  pgdata:
    driver: local
  seaweed_data:
    driver: local
  clamav_db:
    driver: local
```
