using System.Text;

namespace Erp.Modules.Core.Media.Storage;

internal static class ContentDispositionHeader
{
    // ASCII fallback plus the RFC 5987 UTF-8 form, so Arabic file names survive and no header injection is possible.
    public static string Build(string fileName, bool inline)
    {
        var ascii = new StringBuilder(fileName.Length);
        foreach (var c in fileName)
            ascii.Append(c is >= ' ' and <= '~' and not '"' and not '\\' and not ';' ? c : '_');

        var encoded = Uri.EscapeDataString(fileName);
        return $"{(inline ? "inline" : "attachment")}; filename=\"{ascii}\"; filename*=UTF-8''{encoded}";
    }
}
