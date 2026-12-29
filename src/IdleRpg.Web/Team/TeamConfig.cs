using System.Net;
using System.Text.Json;

namespace IdleRpg.Web;

/// <summary>What a person may do. Each may do all that the one before may.</summary>
public enum Role { Tester, Gm, Owner }

public sealed record Member(string Email, string Name, Role Role);

/// <summary>
/// Team mode: the web is reached through Cloudflare Access. The file is kept on the machine only; the
/// repository has an example with made-up values.
/// </summary>
public sealed record TeamConfig(
    string Domain, string AccessTeam, string Audience, IReadOnlyList<Member> Members, int TunnelPort,
    string TunnelAddress, string OwnerAddress, string Contact)
{
    public Limits Limits { get; init; } = new();

    public string Origin => "https://" + Domain;

    public Member? Find(string email) =>
        Members.FirstOrDefault(m => string.Equals(m.Email, email, StringComparison.OrdinalIgnoreCase));

    /// <summary>The config, or everything that is missing from it: the web does not start with half of one.</summary>
    public static (TeamConfig? Config, IReadOnlyList<string> Missing) Read(string json)
    {
        var missing = new List<string>();
        JsonElement root;
        try
        {
            using var document = JsonDocument.Parse(json);
            root = document.RootElement.Clone();
        }
        catch (JsonException e)
        {
            return (null, new[] { "ไฟล์ไม่ใช่ JSON: " + e.Message });
        }

        string Text(JsonElement of, string name, string? standing = null)
        {
            var value = of.ValueKind == JsonValueKind.Object && of.TryGetProperty(name, out var found)
                && found.ValueKind == JsonValueKind.String ? found.GetString()!.Trim() : "";
            if (value.Length == 0 && standing is null)
            {
                missing.Add(name);
            }

            return value.Length == 0 ? standing ?? "" : value;
        }

        var domain = Text(root, "domain");
        var team = Text(root, "accessTeam").TrimEnd('/');
        var audience = Text(root, "audience");
        var tunnel = Text(root, "tunnelAddress", "127.0.0.1");
        var owner = Text(root, "ownerAddress", "127.0.0.1");
        var contact = Text(root, "contact", "เจ้าของเกม");
        var port = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("tunnelPort", out var p)
            && p.TryGetInt32(out var number) ? number : 0;
        if (port is <= 0 or > 65535)
        {
            missing.Add("tunnelPort");
        }

        if (domain.Contains('/') || domain.Contains(':'))
        {
            missing.Add("domain ต้องเป็นชื่อโดเมนอย่างเดียว");
        }

        if (team.Length > 0 && !team.StartsWith("https://", StringComparison.Ordinal))
        {
            missing.Add("accessTeam ต้องขึ้นต้นด้วย https://");
        }

        foreach (var address in new[] { tunnel, owner })
        {
            if (!IPAddress.TryParse(address, out _))
            {
                missing.Add($"'{address}' ไม่ใช่ IP");
            }
        }

        var limits = new Limits();
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("limits", out var set))
        {
            int Limit(string name, int standing)
            {
                if (set.ValueKind != JsonValueKind.Object || !set.TryGetProperty(name, out var found))
                {
                    return standing;
                }

                if (!found.TryGetInt32(out var number) || number <= 0)
                {
                    missing.Add($"limits.{name} ต้องเป็นจำนวนเต็มบวก");
                }

                return number;
            }

            limits = new Limits(
                Limit("fights", limits.Fights), Limit("seconds", limits.Seconds), Limit("bodyKb", limits.BodyKb),
                Limit("perMinute", limits.PerMinute));
        }

        var members = new List<Member>();
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("members", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var one in list.EnumerateArray())
            {
                var email = Text(one, "email");
                var name = Text(one, "name");
                var written = Text(one, "role");
                // A name goes into history, which may be published: an address must not.
                if (name.Contains('@'))
                {
                    missing.Add($"name ของสมาชิกห้ามเป็นอีเมล");
                }

                if (!Enum.TryParse<Role>(written, true, out var role) || int.TryParse(written, out _))
                {
                    missing.Add($"role '{written}' ต้องเป็น tester, gm หรือ owner");
                }

                members.Add(new Member(email, name, role));
            }
        }

        if (members.Count == 0)
        {
            missing.Add("members");
        }

        return missing.Count > 0
            ? (null, missing.Distinct().ToList())
            : (new TeamConfig(domain, team, audience, members, port, tunnel, owner, contact) { Limits = limits }, missing);
    }
}
