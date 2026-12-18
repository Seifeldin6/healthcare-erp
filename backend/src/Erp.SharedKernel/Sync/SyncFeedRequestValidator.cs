using FluentValidation;

namespace Erp.SharedKernel.Sync;

public sealed class SyncFeedRequestValidator : AbstractValidator<SyncFeedRequest>
{
    public SyncFeedRequestValidator()
    {
        RuleFor(r => r.Cursor)
            .MaximumLength(512)
            .WithErrorCode("SYNC_CURSOR_INVALID")
            .WithMessage("The sync cursor is not valid.");

        RuleFor(r => r.Limit)
            .InclusiveBetween(1, SyncOptions.MaxPageSize)
            .When(r => r.Limit.HasValue)
            .WithMessage($"Limit must be between 1 and {SyncOptions.MaxPageSize}.");
    }
}
