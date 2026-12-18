using Erp.Modules.Consultations.Data;
using Erp.Modules.Consultations.Endpoints;
using Erp.Modules.Consultations.Entities;
using Erp.Modules.Consultations.Enums;
using Erp.Modules.Consultations.Hubs;
using Erp.SharedKernel.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Erp.Modules.Consultations.Services;

// One place for every path that ends a consultation call (end-video, cancellation, prescription issue, restart): the
// sessions end in the caller's transaction, then the rooms are closed on the video server and the participants told.
public sealed class VideoCallService
{
    private readonly ConsultationsDbContext _db;
    private readonly IVideoProvider _videoProvider;
    private readonly IUserLookupService _userLookup;
    private readonly IHubContext<ConsultationHub> _hubContext;
    private readonly ILogger<VideoCallService> _logger;

    public VideoCallService(
        ConsultationsDbContext db,
        IVideoProvider videoProvider,
        IUserLookupService userLookup,
        IHubContext<ConsultationHub> hubContext,
        ILogger<VideoCallService> logger)
    {
        _db = db;
        _videoProvider = videoProvider;
        _userLookup = userLookup;
        _hubContext = hubContext;
        _logger = logger;
    }

    // Marks every active session of the consultation ended; the caller's SaveChanges persists it.
    public async Task<IReadOnlyList<VideoSession>> EndActiveSessionsAsync(Guid consultationId, CancellationToken ct)
    {
        var sessions = await _db.VideoSessions
            .Where(v => v.ConsultationId == consultationId && v.SessionStatus == VideoSessionStatus.Active && !v.IsDeleted)
            .ToListAsync(ct);

        foreach (var session in sessions)
            session.End();

        return sessions;
    }

    // Runs after the end is committed, so it never fails the request: a video server that cannot be reached is logged,
    // and the participants still cannot rejoin because no new token is issued for an ended session.
    public async Task CloseEndedRoomsAsync(Guid consultationId, string consultationStatus, IReadOnlyList<VideoSession> endedSessions)
    {
        if (endedSessions.Count == 0)
            return;

        foreach (var session in endedSessions)
        {
            try
            {
                await _videoProvider.EndRoomAsync(session.ExternalRoomName, CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Video room of session {VideoSessionId} could not be closed on the video server ({ErrorType}).",
                    session.Id, ex.GetType().Name);
            }
        }

        var chatRoomId = await _db.ChatRooms
            .AsNoTracking()
            .Where(r => r.ConsultationId == consultationId && !r.IsDeleted)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(CancellationToken.None);
        if (chatRoomId is null)
            return;

        var latest = endedSessions.OrderByDescending(s => s.StartedAtUtc).First();
        var endEvent = new ConsultationEndpoints.EndVideoResponse(consultationId, latest.Id, consultationStatus, latest.EndedAtUtc, latest.DurationSeconds);
        try
        {
            await _hubContext.Clients.Group(chatRoomId.Value.ToString()).SendAsync("VideoCallEnded", endEvent, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("VideoCallEnded for consultation {ConsultationId} could not be broadcast ({ErrorType}).", consultationId, ex.GetType().Name);
        }
    }

    public async Task<VideoJoinTicket> IssueTicketAsync(VideoSession session, Guid userId, bool isModerator, CancellationToken ct)
    {
        var account = await _userLookup.GetUserAccountAsync(userId, ct);
        var displayName = string.IsNullOrWhiteSpace(account?.FullName)
            ? (isModerator ? "Consultant" : "Patient")
            : account.FullName;

        return _videoProvider.IssueJoinTicket(session.ExternalRoomName, new VideoParticipant(userId, displayName, isModerator));
    }
}
