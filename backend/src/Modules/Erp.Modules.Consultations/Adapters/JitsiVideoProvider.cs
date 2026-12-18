using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Erp.Modules.Consultations.Adapters.Video;
using Erp.SharedKernel.Interfaces;

namespace Erp.Modules.Consultations.Adapters;

// Self-hosted Jitsi Meet with token authentication (prosody AUTH_TYPE=jwt). Tokens are signed with Jitsi:AppSecret
// (HS256) or Jitsi:PrivateKey and Jitsi:KeyId (RS256, ASAP key server) and accepted only for one room.
internal sealed class JitsiVideoProvider : IVideoProvider
{
    public const string EndMeetingHttpClientName = "JitsiEndMeeting";

    private readonly JitsiSettings _settings;
    private readonly TimeSpan _tokenLifetime;
    private readonly IHttpClientFactory _httpClientFactory;

    public JitsiVideoProvider(JitsiSettings settings, TimeSpan tokenLifetime, IHttpClientFactory httpClientFactory)
    {
        _settings = settings;
        _tokenLifetime = tokenLifetime;
        _httpClientFactory = httpClientFactory;
    }

    public string ProviderName => "Jitsi";

    public string CreateRoomName() => VideoRoomNames.Create();

    public VideoRoomAddress GetRoomAddress(string roomName)
        => new(_settings.ServerUrl, roomName, $"{_settings.ServerUrl}/{roomName}");

    public VideoJoinTicket IssueJoinTicket(string roomName, VideoParticipant participant)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(_tokenLifetime);

        var payload = VideoTokenClaims.Registered(_settings.AppId, _settings.Audience, _settings.Subject, now, expiresAt);
        payload["room"] = roomName;
        payload["context"] = new Dictionary<string, object?>
        {
            ["user"] = new Dictionary<string, object?>
            {
                ["id"] = participant.UserId.ToString(),
                ["name"] = participant.DisplayName,
                // Honored by prosody token affiliation modules; without one, Jitsi makes the first participant moderator.
                ["moderator"] = participant.IsModerator,
                ["affiliation"] = participant.IsModerator ? "owner" : "member"
            },
            ["features"] = VideoTokenClaims.DisabledFeatures()
        };

        return new VideoJoinTicket(GetRoomAddress(roomName), _settings.Signer.Sign(payload), expiresAt, participant.IsModerator);
    }

    // mod_muc_end_meeting: POST {Url}?conference=room@muc-domain with a short-lived RS256 system token. A 404 means the
    // room is already gone (nobody joined, or everyone left), which is the wanted outcome.
    public async Task EndRoomAsync(string roomName, CancellationToken ct = default)
    {
        var endMeeting = _settings.EndMeeting;
        if (endMeeting is null)
            return;

        var now = DateTimeOffset.UtcNow;
        var payload = VideoTokenClaims.Registered(endMeeting.Issuer, endMeeting.Audience, "*", now, now.AddMinutes(1));
        var conference = Uri.EscapeDataString($"{roomName}@{endMeeting.MucDomain}");
        var separator = string.IsNullOrEmpty(endMeeting.Url.Query) ? "?" : "&";

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{endMeeting.Url}{separator}conference={conference}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endMeeting.Signer.Sign(payload));

        using var response = await _httpClientFactory.CreateClient(EndMeetingHttpClientName).SendAsync(request, ct);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            throw new HttpRequestException($"Jitsi end-meeting returned {(int)response.StatusCode}.", null, response.StatusCode);
    }
}

// JaaS (8x8 Jitsi as a Service): RS256 tokens with the JaaS key id; rooms live under the app id ("{appId}/{room}").
internal sealed class JaasVideoProvider : IVideoProvider
{
    private readonly JaasSettings _settings;
    private readonly TimeSpan _tokenLifetime;

    public JaasVideoProvider(JaasSettings settings, TimeSpan tokenLifetime)
    {
        _settings = settings;
        _tokenLifetime = tokenLifetime;
    }

    public string ProviderName => "JaaS";

    public string CreateRoomName() => VideoRoomNames.Create();

    public VideoRoomAddress GetRoomAddress(string roomName)
    {
        var clientRoom = $"{_settings.AppId}/{roomName}";
        return new VideoRoomAddress(_settings.ServerUrl, clientRoom, $"{_settings.ServerUrl}/{clientRoom}");
    }

    public VideoJoinTicket IssueJoinTicket(string roomName, VideoParticipant participant)
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(_tokenLifetime);

        var payload = VideoTokenClaims.Registered("chat", "jitsi", _settings.AppId, now, expiresAt);
        payload["room"] = roomName;
        payload["context"] = new Dictionary<string, object?>
        {
            ["user"] = new Dictionary<string, object?>
            {
                ["id"] = participant.UserId.ToString(),
                ["name"] = participant.DisplayName,
                ["moderator"] = participant.IsModerator ? "true" : "false"
            },
            ["features"] = VideoTokenClaims.DisabledFeatures()
        };

        return new VideoJoinTicket(GetRoomAddress(roomName), _settings.Signer.Sign(payload), expiresAt, participant.IsModerator);
    }

    // JaaS has no API to close a room: the session ends on our side, no new token is issued for it, issued tokens expire
    // within the token lifetime, and the participants receive VideoCallEnded.
    public Task EndRoomAsync(string roomName, CancellationToken ct = default) => Task.CompletedTask;
}

internal static class VideoRoomNames
{
    // 128 random bits, lowercase hex: Jitsi lowercases the room claim, and nothing about the consultation is derivable.
    public static string Create() => $"consultation-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}";
}

internal static class VideoTokenClaims
{
    // nbf is backdated slightly so a video server whose clock runs a little behind still accepts a fresh token.
    private static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    public static Dictionary<string, object?> Registered(string issuer, string audience, string subject, DateTimeOffset now, DateTimeOffset expiresAt) => new()
    {
        ["iss"] = issuer,
        ["aud"] = audience,
        ["sub"] = subject,
        ["iat"] = now.ToUnixTimeSeconds(),
        ["nbf"] = now.Subtract(ClockSkew).ToUnixTimeSeconds(),
        ["exp"] = expiresAt.ToUnixTimeSeconds(),
        ["jti"] = Guid.NewGuid().ToString("N")
    };

    // Consultation calls are never recorded, streamed, transcribed or bridged to phone lines (owner decision pending).
    public static Dictionary<string, object?> DisabledFeatures() => new()
    {
        ["recording"] = false,
        ["livestreaming"] = false,
        ["transcription"] = false,
        ["outbound-call"] = false,
        ["sip-outbound-call"] = false
    };
}
