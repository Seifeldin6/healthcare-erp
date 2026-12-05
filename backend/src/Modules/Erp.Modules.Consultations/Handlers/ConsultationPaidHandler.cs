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

    public ConsultationPaidHandler(ConsultationsDbContext db)
    {
        _db = db;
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

        if (consultation.Status != ConsultationStatus.AcceptedAwaitingPayment)
            throw new InvalidOperationException(
                $"Consultation {notification.ConsultationId} is not in the AcceptedAwaitingPayment state " +
                $"(current: {consultation.Status}).");

        if (consultation.AvailabilitySlotId.HasValue)
        {
            var slot = await _db.AvailabilitySlots
                .FirstOrDefaultAsync(s => s.Id == consultation.AvailabilitySlotId.Value && !s.IsDeleted, cancellationToken);

            if (slot is null || slot.Status != SlotStatus.Held || slot.ConsultationId != consultation.Id)
                throw new InvalidOperationException(
                    $"Availability slot for consultation {notification.ConsultationId} is no longer held.");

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

        await _db.SaveChangesAsync(cancellationToken);
    }
}
