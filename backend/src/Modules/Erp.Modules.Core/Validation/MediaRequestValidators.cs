using Erp.Modules.Core.Endpoints;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Core.Validation;

public sealed class RequestDocumentUploadRequestValidator : AbstractValidator<PatientDocumentEndpoints.RequestDocumentUploadRequest>
{
    public RequestDocumentUploadRequestValidator()
    {
        RuleFor(r => r.FileName).RequiredText("File name", 255);
        RuleFor(r => r.ContentType).RequiredText("Content type", 100);
        RuleFor(r => r.SizeBytes).GreaterThan(0).WithMessage("File size must be greater than zero.");
        RuleFor(r => r.Title).OptionalText("Title", 200);
        RuleFor(r => r.DurationSeconds).GreaterThan(0).When(r => r.DurationSeconds.HasValue).WithMessage("Duration must be greater than zero.");
        RuleFor(r => r.DocumentId).NotEqual(Guid.Empty).When(r => r.DocumentId.HasValue).WithMessage("Document id must not be empty.");
    }
}
