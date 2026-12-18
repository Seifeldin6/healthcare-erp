using System.Text;

namespace Erp.MediaWorker.Processing;

// The real type check: the first bytes of the uploaded object must match the declared content type, so a renamed
// executable, script or HTML page never becomes a "photo" or "PDF".
public static class FileSignatures
{
    public const int HeaderLength = 64;

    private static readonly HashSet<string> HeifBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "hevm", "hevs", "mif1", "msf1"];

    private static readonly HashSet<string> VideoBrands =
    [
        "isom", "iso2", "iso3", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "M4V ", "M4VH", "M4VP", "qt  ",
        "3gp4", "3gp5", "3gp6", "3g2a", "dash", "mmp4", "MSNV", "f4v "
    ];

    private static readonly HashSet<string> AudioMp4Brands = ["M4A ", "M4B ", "mp42", "mp41", "isom", "iso2", "dash"];

    // QuickTime files written without an ftyp box start with one of these atoms.
    private static readonly HashSet<string> QuickTimeAtoms = ["moov", "mdat", "wide", "free", "skip", "pnot"];

    public static bool Matches(string declaredContentType, ReadOnlySpan<byte> header) => declaredContentType.ToLowerInvariant() switch
    {
        "image/jpeg" => header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
        "image/png" => header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
        "image/webp" => header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
        "image/heic" or "image/heif" => HasFtypBrand(header, HeifBrands),
        "video/mp4" or "video/quicktime" => HasFtypBrand(header, VideoBrands) || HasQuickTimeAtom(header),
        "application/pdf" => header.StartsWith("%PDF-"u8),
        "audio/mp4" or "audio/x-m4a" => HasFtypBrand(header, AudioMp4Brands),
        "audio/aac" => header.Length >= 2 && header[0] == 0xFF && (header[1] & 0xF6) == 0xF0,
        "audio/mpeg" => header.StartsWith("ID3"u8) || (header.Length >= 2 && header[0] == 0xFF && (header[1] & 0xE0) == 0xE0),
        "audio/ogg" => header.StartsWith("OggS"u8),
        "audio/webm" => header.StartsWith(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 }),
        _ => false
    };

    // ISO base media files: [size][ftyp][major brand][minor version][compatible brands...].
    private static bool HasFtypBrand(ReadOnlySpan<byte> header, HashSet<string> brands)
    {
        if (header.Length < 12 || !header[4..8].SequenceEqual("ftyp"u8))
            return false;

        if (brands.Contains(Encoding.ASCII.GetString(header[8..12])))
            return true;

        var boxSize = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
        var end = Math.Min(Math.Max(boxSize, 16), header.Length);
        for (var offset = 16; offset + 4 <= end; offset += 4)
        {
            if (brands.Contains(Encoding.ASCII.GetString(header[offset..(offset + 4)])))
                return true;
        }

        return false;
    }

    private static bool HasQuickTimeAtom(ReadOnlySpan<byte> header)
        => header.Length >= 8 && QuickTimeAtoms.Contains(Encoding.ASCII.GetString(header[4..8]));
}
