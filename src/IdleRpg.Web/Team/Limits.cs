using System.Collections.Concurrent;

namespace IdleRpg.Web;

/// <summary>What one server takes on, in team mode. These guard the machine; they are not game numbers.</summary>
public sealed record Limits(int Fights = 3, int Seconds = 20, int BodyKb = 512, int PerMinute = 300);

/// <summary>So many fights at once, and no answer waited for longer than the limit.</summary>
public sealed class FightGate
{
    private readonly SemaphoreSlim _slots;
    private readonly TimeSpan _limit;
    private readonly TimeSpan _wait;

    public FightGate(int fights, TimeSpan limit, TimeSpan? wait = null)
    {
        _slots = new SemaphoreSlim(fights, fights);
        _limit = limit;
        _wait = wait ?? TimeSpan.FromSeconds(5);
    }

    public async ValueTask<object?> Run(Func<ValueTask<object?>> fight)
    {
        if (!await _slots.WaitAsync(_wait))
        {
            return Refuse(StatusCodes.Status429TooManyRequests, "มีไฟต์กำลังคำนวณเต็มแล้ว ลองใหม่อีกครู่");
        }

        // The slot is given back when the work is over, not when the waiting is: what was started still runs.
        var work = Task.Run(async () => await fight());
        _ = work.ContinueWith(_ => _slots.Release(), TaskScheduler.Default);
        try
        {
            return await work.WaitAsync(_limit);
        }
        catch (TimeoutException)
        {
            return Refuse(StatusCodes.Status503ServiceUnavailable, "ไฟต์นี้คำนวณนานเกินกำหนด");
        }
    }

    private static IResult Refuse(int status, string why) => Results.Json(new { error = why }, statusCode: status);
}

/// <summary>So many requests a minute from one person.</summary>
public sealed class RateGate
{
    private readonly ConcurrentDictionary<string, (long Minute, int Count)> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _perMinute;
    private readonly Func<DateTimeOffset> _now;

    public RateGate(int perMinute, Func<DateTimeOffset>? now = null)
    {
        _perMinute = perMinute;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public bool Allows(string who)
    {
        var minute = _now().ToUnixTimeSeconds() / 60;
        return _seen.AddOrUpdate(
            who, _ => (minute, 1), (_, was) => was.Minute == minute ? (minute, was.Count + 1) : (minute, 1))
            .Count <= _perMinute;
    }
}
