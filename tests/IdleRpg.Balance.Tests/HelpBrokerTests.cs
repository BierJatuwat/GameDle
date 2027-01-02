using System.Text.Json;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Tests;

/// <summary>Helpers measuring some of a search, and what is taken from them (task 52).</summary>
public sealed class HelpBrokerTests : IDisposable
{
    private static readonly SearchOptions Tiny = new(new SearchSize("test", 36, 18, 1, 2, 3, 2, 2), 1, 2)
    {
        Presets = new[] { "swarm" },
        Lines = new[] { "Fighter", "Bard" },
        MaxStage = 8,
        ScreenFights = 2,
        KeepFights = 3,
        FinalFights = 3,
    };

    private readonly string _root = Directory.CreateTempSubdirectory("help-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static readonly HelpRules Rules = new(1, 3, true, 8);
    private static readonly IReadOnlyList<HelpJob> Jobs =
        Enumerable.Range(0, 20).Select(i => new HelpJob(null!, "p" + i)).ToList();

    // What the server itself would measure for a job.
    private static PresetScore Own(int i) => new("p" + i, i % 8, i % 8 == 0 ? null : 1000 + i);

    private static List<HelpValue> Right(HelpChunk chunk) => chunk.Jobs
        .Select(j => Own(int.Parse(j.Preset[1..], System.Globalization.CultureInfo.InvariantCulture)))
        .Select(s => new HelpValue(s.Stage, s.ClearMs))
        .ToList();

    private static void Finish(HelpBroker.Batch batch)
    {
        while (batch.RunOne())
        {
        }
    }

    [Fact]
    public void Values_come_back_in_the_order_asked_whoever_made_them()
    {
        var broker = new HelpBroker();
        var made = 0;
        var counted = 0;
        var batch = broker.Open(Rules, Jobs, i => { made++; return Own(i); }, () => counted++);

        var chunk = broker.Work("a/1", "A", workers: 4).Chunk!;
        var after = broker.Work("a/1", "A", 4, chunk.Id, Right(chunk));
        Finish(batch);

        Assert.Equal(Enumerable.Range(0, 20).Select(Own), batch.Results());
        Assert.Equal(4, after.Mine);
        Assert.Equal(20, counted);
        // The first chunk is all made again to check it; the rest once.
        Assert.Equal(20, made);
        Assert.Equal(new HelpMate("A", 4), Assert.Single(after.Team));
    }

    [Fact]
    public void A_wrong_value_drops_the_chunk_and_the_machine()
    {
        var broker = new HelpBroker();
        var batch = broker.Open(Rules, Jobs, Own, () => { });
        var chunk = broker.Work("a/1", "A", 4).Chunk!;
        var values = Right(chunk);
        values[2] = values[2] with { Stage = values[2].Stage == 1 ? 2 : 1, ClearMs = 5 };

        var answer = broker.Work("a/1", "A", 4, chunk.Id, values);

        Assert.True(answer.Banned);
        Assert.Null(answer.Chunk);
        Assert.Equal(1, broker.Rejected);
        Assert.Empty(answer.Team);
        Finish(batch);
        Assert.Equal(Enumerable.Range(0, 20).Select(Own), batch.Results());
    }

    [Fact]
    public void A_helper_is_given_no_more_than_it_can_finish_before_this_machine_gets_there()
    {
        var now = 0L;
        var broker = new HelpBroker(() => now);
        var batch = broker.Open(Rules, Jobs, Own, () => { });
        var first = broker.Work("a/1", "A", 4).Chunk!;
        for (var i = 0; i < 12; i++)
        {
            batch.RunOne();
        }

        now = 1000;
        var second = broker.Work("a/1", "A", 4, first.Id, Right(first)).Chunk!;

        // Four left, this machine three times as fast: one of them is the helper's share.
        Assert.Single(second.Jobs);
    }

    [Theory]
    [InlineData(99, 10)]
    [InlineData(0, 10)]
    [InlineData(1, -1)]
    public void A_value_no_measurement_can_give_is_not_taken(int stage, int clear)
    {
        var broker = new HelpBroker();
        broker.Open(Rules, Jobs, Own, () => { });
        var chunk = broker.Work("a/1", "A", 1).Chunk!;

        var answer = broker.Work("a/1", "A", 1, chunk.Id, new[] { new HelpValue(stage, clear) });

        Assert.True(answer.Banned);
    }

    [Fact]
    public void Only_an_open_chunk_handed_to_that_machine_is_taken()
    {
        var broker = new HelpBroker();
        broker.Open(Rules, Jobs, Own, () => { });
        var chunk = broker.Work("a/1", "A", 2).Chunk!;

        // Somebody else's, then the same answer twice.
        var other = broker.Work("b/1", "B", 2, chunk.Id, Right(chunk));
        var first = broker.Work("a/1", "A", 2, chunk.Id, Right(chunk));
        var again = broker.Work("a/1", "A", 2, chunk.Id, Right(chunk));

        Assert.Equal(0, other.Mine);
        Assert.Equal(2, first.Mine);
        Assert.Equal(2, again.Mine);
        Assert.Equal(2, again.Helped);
    }

    [Fact]
    public void A_chunk_that_does_not_come_back_is_handed_out_again_and_a_late_answer_dropped()
    {
        var now = 0L;
        var broker = new HelpBroker(() => now);
        broker.Open(Rules, Jobs, Own, () => { });
        var slow = broker.Work("a/1", "A", 4).Chunk!;

        now = 31_000;
        var taken = broker.Work("b/1", "B", 4).Chunk!;
        var late = broker.Work("a/1", "A", 0, slow.Id, Right(slow));

        Assert.Equal(slow.Jobs, taken.Jobs);
        Assert.Equal(0, late.Mine);
        // The one that went quiet is no longer listed as helping.
        Assert.Equal("B", Assert.Single(late.Team).Name);
    }

    [Fact]
    public void The_end_of_a_batch_does_not_wait_for_a_helper_and_looking_is_not_helping()
    {
        var broker = new HelpBroker();
        var batch = broker.Open(Rules, Jobs, Own, () => { });
        broker.Work("a/1", "A", 8);
        var looking = broker.Work("c/1", "C", 0);

        Finish(batch);

        Assert.Null(looking.Chunk);
        Assert.Equal("A", Assert.Single(looking.Team).Name);
        Assert.Equal(Enumerable.Range(0, 20).Select(Own), batch.Results());
    }

    [Fact]
    public async Task A_search_helped_finds_what_a_search_alone_finds()
    {
        var alone = new SearchRun(TestPaths.GameData, Path.Combine(_root, "alone")).Execute(Tiny);
        var broker = new HelpBroker();
        var scorer = new BuildScorer(GameData.Load(TestPaths.GameData));
        using var done = new CancellationTokenSource();

        // Two browsers, one of which goes away with work in hand.
        Task Help(string machine, int turns) => Task.Run(() =>
        {
            long? id = null;
            List<HelpValue>? values = null;
            for (var turn = 0; turn < turns && !done.IsCancellationRequested;)
            {
                var chunk = broker.Work(machine, machine, 3, id, values).Chunk;
                (id, values) = (null, null);
                if (chunk is null)
                {
                    Thread.Sleep(1);
                    continue;
                }

                turn++;
                var options = new BalanceOptions(chunk.Rules.Seed, 1, chunk.Rules.Fights, 1)
                {
                    Quick = chunk.Rules.Quick,
                    MaxStage = chunk.Rules.MaxStage,
                };
                // Read back from text, as a browser reads it.
                values = chunk.Jobs
                    .Select(j => scorer.Measure(options, scorer.Party(BuildJson.Read(BuildJson.Write(j.Build))), j.Preset))
                    .Select(s => new HelpValue(s.Stage, s.ClearMs))
                    .ToList();
                id = chunk.Id;
            }
        });

        var helpers = new[] { Help("stays", int.MaxValue), Help("leaves", 2) };
        var helped = new SearchRun(TestPaths.GameData, Path.Combine(_root, "helped")).Execute(Tiny, broker: broker);
        done.Cancel();
        await Task.WhenAll(helpers);

        static string Told(SearchResult result) =>
            JsonSerializer.Serialize(result.Searches.Select(SearchCheckpoint.Save))
            + JsonSerializer.Serialize(result.Boards! with { ElapsedMs = 0 });
        Assert.Equal(Told(alone), Told(helped));
        Assert.Equal(0, broker.Rejected);
        Assert.True(broker.Work("looker", "looker", 0).Helped > 0);
    }

    [Fact]
    public void A_line_of_talk_gets_a_reply_and_anything_else_none()
    {
        var broker = new HelpBroker();

        var reply = HelpLines.Answer(broker, """{"id":7,"machine":"a/1","name":"A","workers":0}""")!;

        Assert.StartsWith("{\"reply\":7,", reply);
        Assert.Null(HelpLines.Answer(broker, "not a request"));
        Assert.Null(HelpLines.Answer(broker, "{\"id\":1}"));
    }
}
