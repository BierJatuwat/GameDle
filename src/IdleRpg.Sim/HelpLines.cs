using System.Text.Json;
using IdleRpg.Data;

namespace IdleRpg.Sim;

/// <summary>
/// The broker as the program that started this one talks to it: a request a line in, a reply a line out, each
/// carrying the number the asker gave it.
/// </summary>
public static class HelpLines
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Request(
        long Id, string Machine, string Name, int Workers, long? Chunk, IReadOnlyList<HelpValue>? Values);

    public static void Listen(HelpBroker broker, TextReader from, TextWriter to)
    {
        var reading = new Thread(() =>
        {
            while (from.ReadLine() is { } line)
            {
                // Checking a chunk takes a while; the next request is not kept waiting for it.
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (Answer(broker, line) is { } reply)
                    {
                        to.WriteLine(reply);
                    }
                });
            }
        })
        {
            IsBackground = true,
        };
        reading.Start();
    }

    /// <summary>The reply to one line, null when the line is not a request.</summary>
    public static string? Answer(HelpBroker broker, string line)
    {
        Request? asked;
        try
        {
            asked = JsonSerializer.Deserialize<Request>(line, Json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (asked is not { Machine: not null, Name: not null })
        {
            return null;
        }

        var answer = broker.Work(asked.Machine, asked.Name, asked.Workers, asked.Chunk, asked.Values);
        return JsonSerializer.Serialize(
            new
            {
                reply = asked.Id,
                chunk = answer.Chunk is null ? null : new
                {
                    id = answer.Chunk.Id,
                    seed = answer.Chunk.Rules.Seed,
                    fights = answer.Chunk.Rules.Fights,
                    quick = answer.Chunk.Rules.Quick,
                    maxStage = answer.Chunk.Rules.MaxStage,
                    jobs = answer.Chunk.Jobs.Select(j => new { build = BuildJson.Write(j.Build), preset = j.Preset }),
                },
                mine = answer.Mine,
                helped = answer.Helped,
                team = answer.Team,
                banned = answer.Banned,
            },
            Json);
    }
}
