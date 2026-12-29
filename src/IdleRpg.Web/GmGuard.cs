namespace IdleRpg.Web;

/// <summary>Who may change content: the game master's own page, on this machine, when started for it.</summary>
public static class GmGuard
{
    /// <summary>Another site cannot send this header without a preflight this server never grants.</summary>
    public const string Header = "X-GM";

    /// <summary>Null when the request may write; otherwise why not.</summary>
    public static string? Refusal(bool gm, string host, string? origin, string? header, int port)
    {
        if (!gm)
        {
            return "เปิดแบบอ่านอย่างเดียว ต้องเริ่มโปรแกรมด้วย --gm จึงจะแก้ได้";
        }

        // A name other than this machine's means the browser was led here by another site.
        var local = host == $"localhost:{port}" || host == $"127.0.0.1:{port}" || host == $"[::1]:{port}";
        return local && origin == "http://" + host && header == "1" ? null : "คำขอนี้ไม่ได้มาจากหน้า GM";
    }
}
