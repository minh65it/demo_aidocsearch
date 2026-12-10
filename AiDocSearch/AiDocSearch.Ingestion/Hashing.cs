using System.Security.Cryptography;
using System.Text;

namespace AiDocSearch.Ingestion;

/// <summary>Hashing helpers used for change detection (file hash) and chunk reuse (chunk content hash).</summary>
public static class Hashing
{
    /// <summary>Upper-case hex SHA-256 of the UTF-8 bytes of <paramref name="text"/>.</summary>
    public static string Sha256Hex(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>Streams the file into SHA-256. Opens with shared read/write/delete so files being edited or synced can still be hashed.</summary>
    public static async Task<string> Sha256HexOfFileAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }
}