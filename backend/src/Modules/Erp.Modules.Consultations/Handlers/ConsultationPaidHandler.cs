using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.SharedKernel.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Handlers;

public sealed class ConsultationPaidHandler : INotificationHandler<ConsultationPaidIntegrationEvent>
{
    private readonly ConsultationsDbContext _db;
    private readonly IPublisher _publisher;

    public ConsultationPaidHandler(ConsultationsDbContext db, IPublisher publisher)
    {
        _db = db;
        _publisher = publisher;
    }

    public async Task Handle(ConsultationPaidIntegrationEvent notification, CancellationToken cancellationToken)
    {
        var consultation = await _db.Consultations
            .FirstOrDefaultAsync(c => c.Id == notification.ConsultationId, cancellationToken);

        if (consultation is null)
            throw new InvalidOperationException(
                $"Consultation {notification.ConsultationId} was not found in Consultations.");

        if (consultation.PatientId != notification.PatientId)
            throw new InvalidOperationException(
                $"Consultation {notification.ConsultationId} does not belong to patient {notification.PatientId}.");

        if (consultation.Status == ConsultationStatus.Expired)
        {
            var reason = $"Consultation {notification.ConsultationId} expired prior to payment confirmation.";
            await _publisher.Publish(new PaymentConfirmationFailedIntegrationEvent(
                notification.PaymentId,
                "Consultations",
                notification.ConsultationId,
                reason,
                DateTimeOffset.UtcNow), cancellationToken);
            throw new InvalidOperationException($"PAYMENT_REQUIRES_MANUAL_REVIEW: {reason}");
        }

        if (consultation.Status != ConsultationStatus.AcceptedAwaitingPayment)
            throw new InvalidOperationException(
                $"Consultation {notification.ConsultationId} is not in the AcceptedAwaitingPayment state " +
                $"(current: {consultation.Status}).");

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await _db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, cancellationToken);

            if (slot is null || slot.Status != SlotStatus.Held || slot.ConsultationId != consultation.Id)
            {
                var reason = $"Availability slot for consultation {notification.ConsultationId} is no longer held.";
                await _publisher.Publish(new PaymentConfirmationFailedIntegrationEvent(
                    notification.PaymentId,
                    "Consultations",
                    notification.ConsultationId,
                    reason,
                    DateTimeOffset.UtcNow), cancellationToken);
                throw new InvalidOperationException($"PAYMENT_REQUIRES_MANUAL_REVIEW: {reason}");
            }

            slot.Book();
            consultation.Confirm();
        }
        else
        {
            consultation.ActivateChat();
        }

        var existingRoom = await _db.ChatRooms
            .FirstOrDefaultAsync(r => r.ConsultationId == notification.ConsultationId, cancellationToken);

        if (existingRoom is null)
        {
            var chatRoom = ChatRoom.Create(consultation.Id);
            _db.ChatRooms.Add(chatRoom);
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var reason = $"Concurrency conflict confirming consultation {notification.ConsultationId} after payment.";
            await _publisher.Publish(new PaymentConfirmationFailedIntegrationEvent(
                notification.PaymentId,
                "Consultations",
                notification.ConsultationId,
                reason,
                DateTimeOffset.UtcNow), cancellationToken);
            throw new InvalidOperationException($"PAYMENT_REQUIRES_MANUAL_REVIEW: {reason}");
        }

        var providerUserId = notification.ProviderUserId ?? await _db.ConsultantProfiles
            .AsNoTracking()
            .Where(p => p.Id == consultation.ConsultantProfileId)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefaultAsync(cancellationToken);

        await _publisher.Publish(new ConsultationConfirmedIntegrationEvent(
            consultation.Id,
            consultation.PatientId,
            providerUserId,
            notification.TenantId ?? consultation.TenantId,
            consultation.AgreedFeeAmount,
            DateTimeOffset.UtcNow), cancellationToken);
    }
}
