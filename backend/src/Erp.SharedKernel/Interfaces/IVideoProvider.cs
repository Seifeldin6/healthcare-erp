namespace Erp.SharedKernel.Interfaces;

public interface IVideoProvider
{
    // "Jitsi" (self-hosted Jitsi with JWT authentication) or "JaaS" (8x8 Jitsi as a Service).
    string ProviderName { get; }

    // A new unguessable, lowercase room name; never derived from an entity id.
    string CreateRoomName();

    VideoRoomAddress GetRoomAddress(string roomName);

    // A signed, participant-specific token valid only for this room and only for a short time.
    VideoJoinTicket IssueJoinTicket(string roomName, VideoParticipant participant);

    // Closes the room on the video server when the provider supports it, disconnecting everyone still in it.
    Task EndRoomAsync(string roomName, CancellationToken ct = default);
}

public sealed record VideoParticipant(Guid UserId, string DisplayName, bool IsModerator);

// RoomName is the name the client passes to the Jitsi SDK (for JaaS it carries the app id prefix).
public sealed record VideoRoomAddress(string ServerUrl, string RoomName, string JoinUrl);

public sealed record VideoJoinTicket(VideoRoomAddress Address, string Token, DateTimeOffset ExpiresAtUtc, bool IsModerator);
