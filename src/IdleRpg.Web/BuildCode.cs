using System.IO.Compression;
using System.Text;

namespace IdleRpg.Web;

/// <summary>
/// A whole build as one line of letters that a chat does not change: the version, then the build's own JSON,
/// deflated and written in base64url, then the start of the text's SHA-256: a code cut short in copying would
/// otherwise still unpack into part of a build. Reading it gives back the same text byte for byte.
/// </summary>
public static class BuildCode
{
    public const string Prefix = "HX1.";

    // These guard the machine; they are not game numbers. A build is a few kilobytes.
    public const int LongestCode = 20_000;
    public const int LargestBuild = 64 * 1024;

    private static readonly UTF8Encoding Strict = new(false, true);

    private static string Sum(byte[] bytes) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 4).ToLowerInvariant();

    public static string? Make(string json)
    {
        var bytes = Strict.GetBytes(json);
        if (bytes.Length > LargestBuild)
        {
            return null;
        }

        using var packed = new MemoryStream();
        using (var deflate = new DeflateStream(packed, CompressionLevel.SmallestSize, true))
        {
            deflate.Write(bytes, 0, bytes.Length);
        }

        var code = Prefix + Convert.ToBase64String(packed.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_')
            + "." + Sum(bytes);
        return code.Length <= LongestCode ? code : null;
    }

    /// <summary>The build's text, or null and why not.</summary>
    public static string? Read(string code, out string? problem)
    {
        problem = null;
        if (code.Length > LongestCode)
        {
            problem = "โค้ดยาวเกินกว่าที่ build จะเป็นได้";
            return null;
        }

        if (!code.StartsWith(Prefix, StringComparison.Ordinal))
        {
            problem = code.StartsWith("HX", StringComparison.Ordinal)
                ? "โค้ดนี้เป็นเวอร์ชันที่เกมนี้ยังอ่านไม่ได้"
                : "ไม่ใช่โค้ด build";
            return null;
        }

        try
        {
            var end = code.LastIndexOf('.');
            var sum = code.Substring(end + 1);
            var text = code.Substring(Prefix.Length, Math.Max(0, end - Prefix.Length)).Replace('-', '+').Replace('_', '/');
            using var packed = new MemoryStream(Convert.FromBase64String(text.PadRight((text.Length + 3) / 4 * 4, '=')));
            using var deflate = new DeflateStream(packed, CompressionMode.Decompress);
            using var whole = new MemoryStream();
            var buffer = new byte[4096];
            int got;
            // Counted as it is unpacked: what a short code claims to hold is not believed.
            while ((got = deflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (whole.Length + got > LargestBuild)
                {
                    problem = "โค้ดนี้แตกออกมาใหญ่เกินไป";
                    return null;
                }

                whole.Write(buffer, 0, got);
            }

            if (whole.Length > 0 && sum == Sum(whole.ToArray()))
            {
                return Strict.GetString(whole.ToArray());
            }
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or DecoderFallbackException)
        {
        }

        problem = "โค้ดเสียหรือคัดลอกมาไม่ครบ";
        return null;
    }
}
