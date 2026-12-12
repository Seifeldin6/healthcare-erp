using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Constants;
using Erp.SharedKernel.Events;
using Erp.SharedKernel.Messaging;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Handlers;

// A consultation that can no longer be confirmed (missing, other patient, wrong status, lost slot, concurrent change)
// is a business outcome, not a delivery failure: it raises PaymentConfirmationFailed so Core moves the captured
// payment to manual review, and the message completes instead of being retried.
public sealed class ConsultationPaidHandler : INotificationHandler<ConsultationPaidIntegrationEvent>
{
    private readonly ConsultationsDbContext _db;

    public ConsultationPaidHandler(ConsultationsDbContext db)
    {
        _db = db;
    }

    public Task Handle(ConsultationPaidIntegrationEvent notification, CancellationToken ct)
        => _db.HandleOnceAsync(notification, nameof(ConsultationPaidHandler), token => ConfirmAsync(notification, token), ct);

    private async Task ConfirmAsync(ConsultationPaidIntegrationEvent notification, CancellationToken ct)
    {
        var consultation = await _db.Consultations.FirstOrDefaultAsync(c => c.Id == notification.ConsultationId, ct);

        var failure = consultation switch
        {
            null => "the consultation was not found",
            // The payer is the patient, or for a dependent's consultation the acting guardian.
            _ when !consultation.IsPatientSide(notification.PatientId) => "the consultation belongs to another patient",
            _ when consultation.Status == ConsultationStatus.Expired => "the consultation expired before payment confirmation",
            _ when consultation.Status != ConsultationStatus.AcceptedAwaitingPayment => $"the consultation is in status {consultation.Status}",
            _ => null
        };

        if (failure is null && consultation!.AvailabilitySlotId.HasValue)
        {
            var slot = await _db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, ct);

            if (slot is null || slot.Status != SlotStatus.Held || slot.ConsultationId != consultation.Id)
                failure = "the calendar slot is no longer held";
            else
            {
                slot.Book();
                consultation.Confirm();
            }
        }
        else if (failure is null)
        {
            consultation!.ActivateChat();
        }

        if (failure is not null)
        {
            _db.ChangeTracker.Clear();
            RaiseConfirmationFailed(notification, failure);
            return;
        }

        if (!await _db.ChatRooms.AnyAsync(r => r.ConsultationId == notification.ConsultationId, ct))
            _db.ChatRooms.Add(ChatRoom.Create(consultation!.Id));

        _db.AddIntegrationEvent(new ConsultationConfirmedIntegrationEvent(
            consultation!.Id,
            consultation.PatientId,
            notification.ProviderUserId,
            notification.TenantId ?? consultation.TenantId,
            consultation.AgreedFeeAmount,
            DateTimeOffset.UtcNow));

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A cancellation or slot change committed first (xmin); the confirmation is abandoned and refunded.
            _db.ChangeTracker.Clear();
            RaiseConfirmationFailed(notification, "the consultation or its slot was changed concurrently");
        }
    }

    private void RaiseConfirmationFailed(ConsultationPaidIntegrationEvent notification, string failure)
        => _db.AddIntegrationEvent(new PaymentConfirmationFailedIntegrationEvent(
            notification.PaymentId,
            ModuleNames.Consultations,
            notification.ConsultationId,
            $"Payment captured but {failure}.",
            DateTimeOffset.UtcNow));
}
