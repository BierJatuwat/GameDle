using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace IdleRpg.Web;

/// <summary>What one search is started with. Folder holds the copy of the data and takes the results.</summary>
public sealed record SearchSpec(string Folder, string Size, int Seed, int Threads, string Kind = RunKind.Search);

/// <summary>Builds counts measurements made by this server; a what-if does not say it.</summary>
public sealed record RunProgress(string Step, long Done, long Total, int? SecondsLeft, long Builds = 0);

/// <summary>A search that is going on. Exit gives the simulator's exit code.</summary>
public interface IRunningSearch
{
    Task<int> Exit { get; }

    /// <summary>Asks it to save and leave.</summary>
    void Stop();

    void Kill();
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
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        // A what-if reads the drafts and the search it starts from out of its own folder.
        var whatIf = spec.Kind == RunKind.WhatIf;
        var from = whatIf
            ? new[] { "--base", Path.Combine(spec.Folder, "base"), "--drafts", Path.Combine(spec.Folder, "drafts.json") }
            : Array.Empty<string>();
        foreach (var argument in new[]
        {
            simulator, spec.Kind,
            "--data", Path.Combine(spec.Folder, "data"),
            "--out", Path.Combine(spec.Folder, "out"),
            "--size", spec.Size,
            "--seed", spec.Seed.ToString(CultureInfo.InvariantCulture),
            "--threads", spec.Threads.ToString(CultureInfo.InvariantCulture),
            "--progress", "json",
            // Should the web die without stopping it, it stops itself.
            "--parent", Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
        })
        {
            info.ArgumentList.Add(argument);
        }

        foreach (var argument in from)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    public static SimProcess Start(
        ProcessStartInfo info, string stopFile, Action<RunProgress> progress, Action<string> log)
    {
        var process = new Process { StartInfo = info };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is { Length: > 0 } line)
            {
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
        var running = new SimProcess(process, stopFile);
        running.Exit = Wait(process);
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

    private static async Task<int> Wait(Process process)
    {
        await process.WaitForExitAsync();
        var code = process.ExitCode;
        process.Dispose();
        return code;
    }
}
