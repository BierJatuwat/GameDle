using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IdleRpg.Web;

/// <summary>
/// Checks the token Cloudflare Access puts on a request. Anything that cannot be checked is refused.
/// </summary>
public sealed class AccessTokens
{
    public const string Header = "Cf-Access-Jwt-Assertion";

    private static readonly TimeSpan Skew = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BetweenFetches = TimeSpan.FromSeconds(60);

    private readonly string _issuer;
    private readonly string _audience;
    private readonly Func<Task<string>> _fetch;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _fetching = new(1, 1);
    private Dictionary<string, RSAParameters> _keys = new(StringComparer.Ordinal);
    private DateTimeOffset _fetched = DateTimeOffset.MinValue;

    /// <param name="fetch">The team's certs document, from {issuer}/cdn-cgi/access/certs.</param>
    public AccessTokens(string issuer, string audience, Func<Task<string>> fetch, Func<DateTimeOffset>? now = null)
    {
        _issuer = issuer;
        _audience = audience;
        _fetch = fetch;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public static AccessTokens For(TeamConfig team)
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        return new AccessTokens(
            team.AccessTeam, team.Audience, () => client.GetStringAsync(team.AccessTeam + "/cdn-cgi/access/certs"));
    }

    /// <summary>The verified email, or null.</summary>
    public async Task<string?> Email(string? token)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 3 })
        {
            return null;
        }

        try
        {
            using var header = JsonDocument.Parse(Decode(parts[0]));
            // Only one algorithm is taken: the token does not choose how it is checked.
            if (header.RootElement.GetProperty("alg").GetString() != "RS256"
                || header.RootElement.GetProperty("kid").GetString() is not { } kid
                || await Key(kid) is not { } key)
            {
                return null;
            }

            using var rsa = RSA.Create(key);
            if (!rsa.VerifyData(
                Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Decode(parts[2]),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            {
                return null;
            }

            using var body = JsonDocument.Parse(Decode(parts[1]));
            var claims = body.RootElement;
            var now = _now();
            var audience = claims.GetProperty("aud");
            var meant = audience.ValueKind == JsonValueKind.Array
                ? audience.EnumerateArray().Any(a => a.GetString() == _audience)
                : audience.GetString() == _audience;
            if (!meant || claims.GetProperty("iss").GetString() != _issuer
                || DateTimeOffset.FromUnixTimeSeconds(claims.GetProperty("exp").GetInt64()) <= now - Skew
                || (claims.TryGetProperty("nbf", out var from)
                    && DateTimeOffset.FromUnixTimeSeconds(from.GetInt64()) > now + Skew))
            {
                return null;
            }

            return claims.GetProperty("email").GetString() is { Length: > 0 } email ? email : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or KeyNotFoundException
            or InvalidOperationException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    // A key not seen before is looked for again, but not as often as someone may ask with made-up ones.
    private async Task<RSAParameters?> Key(string kid)
    {
        if (_keys.TryGetValue(kid, out var known))
        {
            return known;
        }

        await _fetching.WaitAsync();
        try
        {
            if (!_keys.ContainsKey(kid) && _now() - _fetched >= BetweenFetches)
            {
                _fetched = _now();
                try
                {
                    using var certs = JsonDocument.Parse(await _fetch());
                    _keys = certs.RootElement.GetProperty("keys").EnumerateArray()
                        .Where(k => k.GetProperty("kty").GetString() == "RSA")
                        .ToDictionary(
                            k => k.GetProperty("kid").GetString()!,
                            k => new RSAParameters
                            {
                                Modulus = Decode(k.GetProperty("n").GetString()!),
                                Exponent = Decode(k.GetProperty("e").GetString()!),
                            },
                            StringComparer.Ordinal);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                    or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
                {
                    // The keys already held stay; an unknown one is refused.
                }
            }

            return _keys.TryGetValue(kid, out var found) ? found : null;
        }
        finally
        {
            _fetching.Release();
        }
    }

    private static byte[] Decode(string text)
    {
        var padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight((padded.Length + 3) / 4 * 4, '='));
    }
}
