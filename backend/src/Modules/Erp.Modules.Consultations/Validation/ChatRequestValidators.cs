using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Services;
using Erp.SharedKernel.Validation;
using FluentValidation;

namespace Erp.Modules.Consultations.Validation;

public sealed class SendChatMessageRequestValidator : AbstractValidator<ConsultationEndpoints.SendChatMessageRequest>
{
    public SendChatMessageRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => !string.IsNullOrWhiteSpace(r.MessageContent) || r.AttachmentFileId.HasValue)
            .WithName("MessageContent")
            .WithMessage("Message content or attachment is required.");
        RuleFor(r => r.MessageContent).OptionalText("Message content", ChatService.MaxMessageLength);
        RuleFor(r => r.MessageType).OptionalText("Message type", 30);
        RuleFor(r => r.Id).NotEqual(Guid.Empty).When(r => r.Id.HasValue).WithMessage("Message id must not be empty.");
    }
}

public sealed class RequestAttachmentUploadRequestValidator : AbstractValidator<ConsultationEndpoints.RequestAttachmentUploadRequest>
{
    public RequestAttachmentUploadRequestValidator()
    {
        RuleFor(r => r.FileName).RequiredText("File name", 255);
        RuleFor(r => r.ContentType).RequiredText("Content type", 100);
        RuleFor(r => r.SizeBytes).GreaterThan(0).WithMessage("File size must be greater than zero.");
        RuleFor(r => r.DurationSeconds).GreaterThan(0).When(r => r.DurationSeconds.HasValue).WithMessage("Duration must be greater than zero.");
        RuleFor(r => r.FileId).NotEqual(Guid.Empty).When(r => r.FileId.HasValue).WithMessage("File id must not be empty.");
    }
}

public sealed class AttachFromDocumentRequestValidator : AbstractValidator<ConsultationEndpoints.AttachFromDocumentRequest>
{
    public AttachFromDocumentRequestValidator()
    {
        RuleFor(r => r.DocumentId).NotEqual(Guid.Empty).WithMessage("Document id is required.");
        RuleFor(r => r.FileId).NotEqual(Guid.Empty).When(r => r.FileId.HasValue).WithMessage("File id must not be empty.");
    }
}

public sealed class SaveAttachmentToDocumentsRequestValidator : AbstractValidator<ConsultationEndpoints.SaveAttachmentToDocumentsRequest>
{
    public SaveAttachmentToDocumentsRequestValidator()
    {
        RuleFor(r => r.Title).OptionalText("Title", 200);
        RuleFor(r => r.DocumentId).NotEqual(Guid.Empty).When(r => r.DocumentId.HasValue).WithMessage("Document id must not be empty.");
        RuleFor(r => r.DependentDocumentId).NotEqual(Guid.Empty).When(r => r.DependentDocumentId.HasValue).WithMessage("Dependent document id must not be empty.");
        RuleFor(r => r.DependentDocumentId).NotEqual(r => r.DocumentId).When(r => r.DependentDocumentId.HasValue && r.DocumentId.HasValue)
            .WithMessage("The two copies need different document ids.");
    }
}
