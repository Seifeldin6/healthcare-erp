using System.Security.Claims;
using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Hubs;

[Authorize]
public class ConsultationHub : Hub
{
    private const string JoinedRoomsKey = "consultation.joined-rooms";
    private const string LastTypingKey = "consultation.last-typing";
    private static readonly TimeSpan TypingThrottle = TimeSpan.FromMilliseconds(800);

    private readonly ConsultationsDbContext _db;
    private readonly ChatService _chat;

    public ConsultationHub(ConsultationsDbContext db, ChatService chat)
    {
        _db = db;
        _chat = chat;
    }

    public async Task JoinRoom(Guid chatRoomId)
    {
        var chatRoom = await FindRoomAsync(chatRoomId);
        await AuthorizeAsync(chatRoom.ConsultationId);

        await Groups.AddToGroupAsync(Context.ConnectionId, chatRoomId.ToString(), Context.ConnectionAborted);
        JoinedRooms().Add(chatRoomId);

        await Clients.Caller.SendAsync("JoinedRoom", new
        {
            ChatRoomId = chatRoomId,
            chatRoom.IsReadOnly
        }, Context.ConnectionAborted);
    }

    public async Task LeaveRoom(Guid chatRoomId)
    {
        JoinedRooms().Remove(chatRoomId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, chatRoomId.ToString(), Context.ConnectionAborted);
    }

    // attachmentUrl is the attachment reference returned by the upload endpoints (or the bare file id).
    public async Task SendMessage(
        Guid chatRoomId,
        string? messageContent,
        string messageType,
        string? attachmentUrl)
    {
        var participant = Participant();

        if (string.IsNullOrWhiteSpace(messageContent) && string.IsNullOrWhiteSpace(attachmentUrl))
            throw new HubException("Message content or attachment is required.");

        var chatRoom = await FindRoomAsync(chatRoomId);
        if (chatRoom.IsReadOnly)
            throw new HubException("Chat room is closed.");

        var consultation = await AuthorizeAsync(chatRoom.ConsultationId);

        Guid? attachmentFileId = null;
        if (!string.IsNullOrWhiteSpace(attachmentUrl))
        {
            if (!ChatService.TryParseAttachmentReference(attachmentUrl, consultation.Id, out var fileId))
                throw new HubException("Attachments must be files uploaded to this consultation.");
            attachmentFileId = fileId;
        }

        var outcome = await _chat.SendAsync(
            consultation,
            chatRoom,
            participant,
            new ConsultationEndpoints.SendChatMessageRequest(messageContent, attachmentFileId, messageType),
            Context.ConnectionAborted);
        if (outcome.Error is not null)
            throw new HubException(outcome.Error.HubMessage);
    }

    public Task MarkMessagesDelivered(Guid chatRoomId) => MarkAsync(chatRoomId, read: false);

    public Task MarkMessagesRead(Guid chatRoomId) => MarkAsync(chatRoomId, read: true);

    // Typing events are not stored; only connections admitted by JoinRoom may send them, and only to the other members.
    public Task StartTyping(Guid chatRoomId) => TypingAsync(chatRoomId, isTyping: true);

    public Task StopTyping(Guid chatRoomId) => TypingAsync(chatRoomId, isTyping: false);

    private async Task MarkAsync(Guid chatRoomId, bool read)
    {
        var participant = Participant();
        var chatRoom = await FindRoomAsync(chatRoomId);
        await AuthorizeAsync(chatRoom.ConsultationId);
        await _chat.MarkAsync(chatRoom, participant, read, null, Context.ConnectionAborted);
    }

    private async Task TypingAsync(Guid chatRoomId, bool isTyping)
    {
        var participant = Participant();
        if (!JoinedRooms().Contains(chatRoomId))
            throw new HubException("Access denied.");

        var now = DateTimeOffset.UtcNow;
        if (isTyping && Context.Items.TryGetValue(LastTypingKey, out var last) && last is DateTimeOffset previous && now - previous < TypingThrottle)
            return;
        Context.Items[LastTypingKey] = isTyping ? now : DateTimeOffset.MinValue;

        await Clients.OthersInGroup(chatRoomId.ToString()).SendAsync("UserTyping", new
        {
            ChatRoomId = chatRoomId,
            UserId = participant.UserId,
            SenderRole = participant.Role,
            IsTyping = isTyping,
            AtUtc = now
        }, Context.ConnectionAborted);
    }

    private HashSet<Guid> JoinedRooms()
    {
        if (Context.Items.TryGetValue(JoinedRoomsKey, out var value) && value is HashSet<Guid> rooms)
            return rooms;

        var created = new HashSet<Guid>();
        Context.Items[JoinedRoomsKey] = created;
        return created;
    }

    private async Task<ChatRoom> FindRoomAsync(Guid chatRoomId)
        => await _db.ChatRooms.AsNoTracking().FirstOrDefaultAsync(r => r.Id == chatRoomId && !r.IsDeleted, Context.ConnectionAborted)
           ?? throw new HubException("Chat room not found.");

    private async Task<Consultation> AuthorizeAsync(Guid consultationId)
    {
        var (consultation, error) = await _chat.AuthorizeAsync(consultationId, Participant(), Context.ConnectionAborted);
        return consultation ?? throw new HubException(error!.HubMessage);
    }

    private ChatParticipant Participant()
    {
        var userIdStr = Context.User?.FindFirstValue("sub")
            ?? Context.User?.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? Context.UserIdentifier;

        if (!Guid.TryParse(userIdStr, out var userId))
            throw new HubException("Unauthorized: missing user identifier.");

        Guid? patientId = Guid.TryParse(Context.User?.FindFirstValue("patient_id"), out var parsed) ? parsed : null;
        return new ChatParticipant(userId, Context.User?.FindFirstValue(ClaimTypes.Role), patientId);
    }
}
