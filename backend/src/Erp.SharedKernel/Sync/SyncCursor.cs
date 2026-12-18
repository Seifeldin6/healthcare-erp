using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Erp.SharedKernel.Sync;

// Opaque to clients. It records only a feed position, bound to the collection and scope it was issued for; the caller's
// permissions are re-evaluated on every request, so a forged cursor can move the position but never widen the scope.
public sealed record SyncCursor(string Collection, string Scope, long TransactionId, long Sequence)
{
    private const string Version = "v1";

    public static SyncCursor Start(string collection, string scope) => new(collection, scope, -1, -1);

    public string Encode()
        => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(
            string.Join('|', Version, Collection, Scope, TransactionId.ToString(CultureInfo.InvariantCulture), Sequence.ToString(CultureInfo.InvariantCulture))));

    public static bool TryDecode(string? value, string collection, string scope, out SyncCursor cursor)
    {
        cursor = Start(collection, scope);
        if (string.IsNullOrEmpty(value))
            return true;

        string text;
        try
        {
            text = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value));
        }
        catch (FormatException)
        {
            return false;
        }

        var parts = text.Split('|');
        if (parts.Length != 5 ||
            parts[0] != Version ||
            !string.Equals(parts[1], collection, StringComparison.Ordinal) ||
            !string.Equals(parts[2], scope, StringComparison.Ordinal) ||
            !long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var transactionId) ||
            !long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sequence) ||
            transactionId < -1 || sequence < -1)
        {
            return false;
        }

        cursor = new SyncCursor(collection, scope, transactionId, sequence);
        return true;
    }
}
