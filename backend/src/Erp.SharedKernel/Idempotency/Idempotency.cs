using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;

namespace Erp.SharedKernel.Idempotency;

public static partial class IdempotencyHeaders
{
    public const string Key = "Idempotency-Key";
    public const string Replayed = "Idempotent-Replayed";
    public const int MinKeyLength = 8;
    public const int MaxKeyLength = 128;

    public static bool IsValidKey(string? key) => key is not null && KeyPattern().IsMatch(key);

    [GeneratedRegex("^[A-Za-z0-9._:-]{8,128}$")]
    private static partial Regex KeyPattern();
}

public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    public int RetentionHours { get; set; } = 24;

    // A claim older than this whose request never finished (crashed instance) may be taken over by a retry.
    public int InProgressTimeoutSeconds { get; set; } = 120;

    public int MaxStoredResponseBytes { get; set; } = 1_048_576;

    public int CleanupIntervalMinutes { get; set; } = 60;
}

public enum IdempotencyClaimOutcome
{
    Claimed,
    Replay,
    InProgress,
    KeyReused
}

public sealed record StoredIdempotentResponse(int StatusCode, string? ContentType, string? Location, byte[]? Body);

public sealed record IdempotencyClaim(IdempotencyClaimOutcome Outcome, Guid RecordId, StoredIdempotentResponse? Response = null);

// Marks an endpoint whose response must never be stored (it carries tokens or one-time secrets) or that is not a plain
// state change. The Idempotency-Key header is ignored there, and such endpoints cannot be used in a sync batch.
public sealed class SkipIdempotencyMetadata
{
    public static readonly SkipIdempotencyMetadata Instance = new();

    private SkipIdempotencyMetadata() { }
}

public static class IdempotencyEndpointExtensions
{
    public static TBuilder WithoutIdempotency<TBuilder>(this TBuilder builder) where TBuilder : IEndpointConventionBuilder
        => builder.WithMetadata(SkipIdempotencyMetadata.Instance);
}
