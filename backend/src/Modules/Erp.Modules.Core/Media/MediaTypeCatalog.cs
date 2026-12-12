using Erp.SharedKernel.Media;

namespace Erp.Modules.Core.Media;

public sealed record MediaTypeInfo(string ContentType, MediaKind Kind, IReadOnlyList<string> Extensions, bool IsHeic = false);

// The only content types a chat attachment or patient document may declare. HEIC/HEIF photos are converted to JPEG by
// the media worker, so a ready file is always JPEG, PNG, WEBP, MP4/MOV, PDF or one of the voice formats.
public static class MediaTypeCatalog
{
    public static readonly IReadOnlyList<MediaTypeInfo> Entries =
    [
        new("image/jpeg", MediaKind.Image, [".jpg", ".jpeg"]),
        new("image/png", MediaKind.Image, [".png"]),
        new("image/webp", MediaKind.Image, [".webp"]),
        new("image/heic", MediaKind.Image, [".heic"], IsHeic: true),
        new("image/heif", MediaKind.Image, [".heif", ".heic"], IsHeic: true),
        new("video/mp4", MediaKind.Video, [".mp4", ".m4v"]),
        new("video/quicktime", MediaKind.Video, [".mov"]),
        new("application/pdf", MediaKind.Pdf, [".pdf"]),
        new("audio/mp4", MediaKind.VoiceNote, [".m4a", ".mp4"]),
        new("audio/x-m4a", MediaKind.VoiceNote, [".m4a"]),
        new("audio/aac", MediaKind.VoiceNote, [".aac"]),
        new("audio/mpeg", MediaKind.VoiceNote, [".mp3"]),
        new("audio/ogg", MediaKind.VoiceNote, [".ogg", ".oga", ".opus"]),
        new("audio/webm", MediaKind.VoiceNote, [".webm"])
    ];

    private static readonly Dictionary<string, MediaTypeInfo> ByContentType =
        Entries.ToDictionary(e => e.ContentType, StringComparer.OrdinalIgnoreCase);

    public static MediaTypeInfo? Find(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
            return null;

        var bare = contentType.Split(';', 2)[0].Trim();
        return ByContentType.GetValueOrDefault(bare);
    }

    // The extension stored for the clean file; HEIC becomes JPEG after conversion.
    public static string CleanExtension(MediaTypeInfo type) => type.IsHeic ? ".jpg" : type.Extensions[0];

    public static string CleanContentType(MediaTypeInfo type) => type.IsHeic ? "image/jpeg" : type.ContentType;
}
