namespace IdleRpg.Web;

/// <summary>Set on the one kind of route that takes a file, which may be bigger than other requests of a team.</summary>
public sealed record TakesBytes(long Most);

/// <summary>Who a request is from. Email is "" for the owner at this machine.</summary>
public sealed record Who(string Email, string Name, Role Role, bool Tunnel);

/// <summary>The least role a route asks for. Every route that is not a read must carry one.</summary>
public sealed record RoleNeeded(Role Role);

public static class TeamGate
{
    private static readonly object Key = new();

    public static Who Who(this HttpContext context) => (Who)context.Items[Key]!;

    public static TBuilder Needs<TBuilder>(this TBuilder route, Role role)
        where TBuilder : IEndpointConventionBuilder =>
        route.WithMetadata(new RoleNeeded(role));

    /// <summary>
    /// Says who each request is from before anything else sees it. The tunnel's port takes only a token that
    /// checks; the owner's port takes only this machine. No header but the token is believed.
    /// </summary>
    public static void UseIdentity(this WebApplication app, TeamConfig? team, AccessTokens? tokens, string actor, int port)
    {
        app.Use(async (context, next) =>
        {
            if (team is null)
            {
                context.Items[Key] = new Who("", actor, Role.Owner, false);
                await next(context);
                return;
            }

            var request = context.Request;
            if (context.Connection.LocalPort == team.TunnelPort)
            {
                var email = await tokens!.Email(request.Headers[AccessTokens.Header].ToString());
                if (email is null)
                {
                    await Refuse(context, StatusCodes.Status401Unauthorized, "ต้องเข้าผ่านหน้าล็อกอินของทีม");
                    return;
                }

                if (team.Find(email) is not { } member)
                {
                    await Refuse(
                        context, StatusCodes.Status403Forbidden, $"อีเมลนี้ยังไม่อยู่ในรายชื่อทีม ติดต่อ {team.Contact}");
                    return;
                }

                context.Items[Key] = new Who(member.Email, member.Name, member.Role, true);
                await next(context);
                return;
            }

            // A request that came through Cloudflare has no business here, however it arrived.
            var host = request.Host.Value;
            var local = context.Connection.LocalPort == port
                && (host == $"localhost:{port}" || host == $"127.0.0.1:{port}" || host == $"[::1]:{port}")
                && !request.Headers.ContainsKey(AccessTokens.Header) && !request.Headers.ContainsKey("Cf-Connecting-Ip");
            if (!local)
            {
                await Refuse(context, StatusCodes.Status403Forbidden, "พอร์ตนี้ใช้จากเครื่องเจ้าของเท่านั้น");
                return;
            }

            context.Items[Key] = new Who("", actor, Role.Owner, false);
            await next(context);
        });

    }

    /// <summary>After routing: the route says what it takes.</summary>
    public static void UseRoles(this WebApplication app, TeamConfig? team)
    {
        var rate = team is null ? null : new RateGate(team.Limits.PerMinute);
        app.Use(async (context, next) =>
        {
            var method = context.Request.Method;
            var endpoint = context.GetEndpoint();
            var needed = endpoint?.Metadata.GetMetadata<RoleNeeded>();
            var reads = HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);
            // A route nobody gave a role to is not open to anybody.
            if (endpoint is not null && (needed is null ? !reads : context.Who().Role < needed.Role))
            {
                await Refuse(
                    context, StatusCodes.Status403Forbidden,
                    needed is null ? "route นี้ยังไม่ได้กำหนดสิทธิ์" : $"ต้องมีสิทธิ์ {needed.Role.ToString().ToLowerInvariant()} ขึ้นไป");
                return;
            }

            var who = context.Who();
            if (team != null && who.Tunnel)
            {
                // Access keeps a cookie, so another site must not be able to have this browser send things.
                if (!reads && context.Request.Headers.Origin != team.Origin)
                {
                    await Refuse(context, StatusCodes.Status403Forbidden, "คำขอนี้ไม่ได้มาจากหน้าเว็บนี้");
                    return;
                }

                if (context.Request.Path.StartsWithSegments("/api") && !rate!.Allows(who.Email))
                {
                    await Refuse(context, StatusCodes.Status429TooManyRequests, "ส่งคำขอถี่เกินไป รอสักหนึ่งนาที");
                    return;
                }
            }

            if (team != null && context.Request.ContentLength
                > (endpoint?.Metadata.GetMetadata<TakesBytes>()?.Most ?? team.Limits.BodyKb * 1024L))
            {
                await Refuse(context, StatusCodes.Status413PayloadTooLarge, $"ข้อมูลที่ส่งใหญ่เกิน {team.Limits.BodyKb} KB");
                return;
            }

            await next(context);
        });
    }

    private static Task Refuse(HttpContext context, int status, string why)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { error = why });
    }
}
