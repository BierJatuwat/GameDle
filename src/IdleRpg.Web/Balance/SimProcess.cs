using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IdleRpg.Web;

/// <summary>What one search is started with. Folder holds the copy of the data and takes the results.</summary>
public sealed record SearchSpec(string Folder, string Size, int Seed, int Threads, string Kind = RunKind.Search)
{
    public const string PlanFile = "plan.json";

    /// <summary>The plan of a search asked by size, as the old run page still does (task 53).</summary>
    public static string PlanOfSize(string size, int seed) => JsonSerializer.Serialize(new
    {
        perLine = size == "small" ? 70 : size == "night" ? 1000 : 330,
        seed,
    });
}

/// <summary>Builds counts measurements made by this server; a what-if does not say it.</summary>
public sealed record RunProgress(string Step, long Done, long Total, int? SecondsLeft, long Builds = 0, int Rejected = 0);

/// <summary>A search that is going on. Exit gives the simulator's exit code.</summary>
public interface IRunningSearch
{
    Task<int> Exit { get; }

    /// <summary>Asks it to save and leave.</summary>
    void Stop();

    void Kill();

    /// <summary>Passes a helper's request to the search and gives its reply; null when it takes no helpers.</summary>
    Task<JsonObject?> Ask(JsonObject request) => Task.FromResult<JsonObject?>(null);
}

public delegate IRunningSearch StartSearch(SearchSpec spec, Action<RunProgress> progress, Action<string> log);

/// <summary>
/// The simulator as a program of its own, so that one that hangs or runs out of memory does not take the web with
/// it. Every option goes in as an argument of its own; no command line is ever put together as text.
/// </summary>
public sealed class SimProcess : IRunningSearch
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Process _process;
    private readonly string _stopFile;
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonObject?>> _asked = new();
    private long _asks;

    private SimProcess(Process process, string stopFile)
    {
        _process = process;
        _stopFile = stopFile;
    }

    public Task<int> Exit { get; private set; } = Task.FromResult(0);

    public static ProcessStartInfo StartInfo(string simulator, SearchSpec spec)
    {
        var info = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // A what-if reads the drafts and the search it starts from out of its own folder.
        var whatIf = spec.Kind == RunKind.WhatIf;
        var from = whatIf
            ? new[] { "--base", Path.Combine(spec.Folder, "base"), "--drafts", Path.Combine(spec.Folder, "drafts.json") }
            // An impact check only reads the search it starts from.
            : spec.Kind == RunKind.Impact ? new[] { "--base", Path.Combine(spec.Folder, "base") }
            : Array.Empty<string>();
        var asked = whatIf
            ? new[] { "--size", spec.Size, "--seed", spec.Seed.ToString(CultureInfo.InvariantCulture) }
            : spec.Kind == RunKind.Impact ? Array.Empty<string>()
            : new[] { "--plan", Path.Combine(spec.Folder, SearchSpec.PlanFile) };
        foreach (var argument in new[]
        {
            simulator, spec.Kind,
            "--data", Path.Combine(spec.Folder, "data"),
            "--out", Path.Combine(spec.Folder, "out"),
            "--threads", spec.Threads.ToString(CultureInfo.InvariantCulture),
            "--progress", "json",
            // Should the web die without stopping it, it stops itself.
            "--parent", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
        })
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var argument in asked.Concat(from))
        {
            info.ArgumentList.Add(argument);
        }

        // A search takes the help of teammates' browsers (task 52).
        if (spec.Kind == RunKind.Search)
        {
            info.ArgumentList.Add("--helpers");
        }

        return info;
    }

    public static SimProcess Start(
        ProcessStartInfo info, string stopFile, Action<RunProgress> progress, Action<string> log)
    {
        var process = new Process { StartInfo = info };
        var running = new SimProcess(process, stopFile);
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { Length: > 0 } line)
            {
                if (running.Answered(line))
                {
                    return;
                }

                try
                {
                    if (JsonSerializer.Deserialize<RunProgress>(line, Json) is { Step: not null } now)
                    {
                        progress(now);
                    }
                }
                catch (JsonException)
                {
                    log(line);
                }
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { Length: > 0 } line)
            {
                log(line);
            }
        };
        process.Start();
        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            log("ลดความสำคัญของโปรแกรมไม่ได้: " + e.Message);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        running.Exit = running.Wait();
        return running;
    }

    public void Stop()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_stopFile)!);
        File.WriteAllText(_stopFile, "");
    }

    public void Kill()
    {
        try
        {
            _process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It has already left.
        }
    }

    public async Task<JsonObject?> Ask(JsonObject request)
    {
        var id = Interlocked.Increment(ref _asks);
        var waiting = new TaskCompletionSource<JsonObject?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _asked[id] = waiting;
        var line = (JsonObject)request.DeepClone();
        line["id"] = id;
        try
        {
            lock (_asked)
            {
                _process.StandardInput.WriteLine(line.ToJsonString());
                _process.StandardInput.Flush();
            }

            return await waiting.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException)
        {
            // It has left, or is leaving: nothing to hand out.
            return null;
        }
        finally
        {
            _asked.TryRemove(id, out _);
        }
    }

    private bool Answered(string line)
    {
        if (!line.StartsWith("{\"reply\":", StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            if (JsonNode.Parse(line) is JsonObject reply && (long?)reply["reply"] is { } id
                && _asked.TryGetValue(id, out var waiting))
            {
                reply.Remove("reply");
                waiting.TrySetResult(reply);
            }
        }
        catch (JsonException)
        {
            // Half a line from a program that was killed.
        }

        return true;
    }

    private async Task<int> Wait()
    {
        await _process.WaitForExitAsync();
        var code = _process.ExitCode;
        foreach (var waiting in _asked.Values)
        {
            waiting.TrySetResult(null);
        }

        _process.Dispose();
        return code;
    }
}
