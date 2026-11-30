using System.Security.Cryptography;
using System.Text;

namespace OrderOrange.Shared;

/// <summary>
/// The code that opens a store's customer order screen on a TV: <c>storeId-signature</c>.
/// Short enough to type with a TV remote; the signature is what stops anyone typing a
/// store id and watching someone else's orders. The screen shows only order numbers.
/// </summary>
public static class ScreenCode
{
    private static byte[] _key = Encoding.UTF8.GetBytes("wajibat-bill-verify-v1");

    /// <summary>Point every app at the same secret at startup (same one the bills use).</summary>
    public static void UseSecret(string? secret)
    {
        if (!string.IsNullOrWhiteSpace(secret)) _key = Encoding.UTF8.GetBytes(secret);
    }

    public static string For(int storeId) => $"{storeId}-{Sign(storeId)}";

    /// <summary>Reads a typed or linked code, rejecting anything not signed by us.</summary>
    public static bool TryRead(string? code, out int storeId)
    {
        storeId = 0;
        if (string.IsNullOrWhiteSpace(code)) return false;
        var parts = code.Trim().ToLowerInvariant().Split('-');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out var s) || s <= 0) return false;
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(parts[1]), Encoding.ASCII.GetBytes(Sign(s))))
            return false;
        storeId = s;
        return true;
    }

    private static string Sign(int storeId)
    {
        var mac = HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"screen:{storeId}"));
        return Convert.ToHexString(mac)[..6].ToLowerInvariant();
    }
}
