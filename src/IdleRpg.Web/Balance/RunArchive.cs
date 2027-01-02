using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using IdleRpg.Data;
using IdleRpg.Sim;

namespace IdleRpg.Web;

/// <summary>What run.json of an archive says of the run. No email and no path is ever in it.</summary>
public sealed record ArchiveRun(
    int Format, string Size, int Seed, string At, string DataVersion, string CodeVersion, string By);

/// <summary>An archive that has been read and found whole.</summary>
public sealed record RunUpload(ArchiveRun Run, IReadOnlyList<(string Name, byte[] Bytes)> Files, string Identity);

/// <summary>
/// A finished run as one zip (task 51): results.json, report.md, run.json and the builds, and nothing else. It is
/// read into memory and checked from end to end before anything is kept, because it may come from anywhere.
/// </summary>
public static class RunArchive
{
    public const long MostPacked = 20L * 1024 * 1024;

    public const long MostUnpacked = 100L * 1024 * 1024;

    private const int MostFiles = 5_000;

    private const int Format = 1;

    private const string Results = "results.json";
    private const string Report = "report.md";
    private const string About = "run.json";
    private const string Builds = "builds/";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
    };

    public static string FileName(BalanceRun run) =>
        $"balance-{run.Size}-seed{run.Seed.ToString(CultureInfo.InvariantCulture)}-{run.At.Split(' ')[0]}.zip";

    public static bool IsBuildName(string name) =>
        name.Length == 17 && name[0] == 'b' && name.Skip(1).All(char.IsAsciiHexDigitLower);

    public static string IdentityOf(byte[] results) => Convert.ToHexString(SHA256.HashData(results));

    /// <summary>The zip of a finished run, from the out folder of its run.</summary>
    public static byte[] Pack(BalanceRun run, string outFolder)
    {
        var results = File.ReadAllBytes(Path.Combine(outFolder, Results));
        var codeVersion = JsonDocument.Parse(results).RootElement.GetProperty("codeVersion").GetString() ?? "";
        var about = new ArchiveRun(
            Format, run.Size, run.Seed, run.At, run.DataVersion, codeVersion, ShownName(run.By));

        using var packed = new MemoryStream();
        using (var zip = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] bytes)
            {
                using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                entry.Write(bytes);
            }

            Add(Results, results);
            Add(Report, File.ReadAllBytes(Path.Combine(outFolder, Report)));
            Add(About, JsonSerializer.SerializeToUtf8Bytes(about, Json));
            foreach (var file in Directory.GetFiles(Path.Combine(outFolder, "builds"), "*.json").Order(StringComparer.Ordinal))
            {
                if (IsBuildName(Path.GetFileNameWithoutExtension(file)))
                {
                    Add(Builds + Path.GetFileName(file), File.ReadAllBytes(file));
                }
            }
        }

        return packed.ToArray();
    }

    // A name to show. What looks like an address is never one.
    private static string ShownName(string name) =>
        name.Contains('@', StringComparison.Ordinal) ? "" : name;

    /// <summary>Null with the reason, in words for the person who chose the file.</summary>
    public static RunUpload? Read(Stream packed, IReadOnlyCollection<string> sizes, out string? problem)
    {
        try
        {
            var files = Unpack(packed, out problem);
            return files is null ? null : Check(files, sizes, out problem);
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException or IOException)
        {
            problem = "ไฟล์นี้ไม่ใช่ zip หรือเสียหาย";
            return null;
        }
    }

    private static SortedDictionary<string, byte[]>? Unpack(Stream packed, out string? problem)
    {
        using var zip = new ZipArchive(packed, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MostFiles)
        {
            problem = "มีไฟล์ใน zip มากเกินไป";
            return null;
        }

        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        var buffer = new byte[81920];
        var total = 0L;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            var build = name.StartsWith(Builds, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal)
                && IsBuildName(name[Builds.Length..^5]);
            if (name is not (Results or Report or About) && !build)
            {
                problem = $"มีไฟล์ที่ไม่ได้อยู่ในรายการ: {Shortened(name)}";
                return null;
            }

            // Counted as it comes out: what the zip says of its own sizes is not believed.
            using var read = entry.Open();
            using var kept = new MemoryStream();
            int got;
            while ((got = read.Read(buffer)) > 0)
            {
                total += got;
                if (total > MostUnpacked)
                {
                    problem = "แตกแล้วใหญ่เกิน 100 MB";
                    return null;
                }

                kept.Write(buffer, 0, got);
            }

            if (!files.TryAdd(name, kept.ToArray()))
            {
                problem = $"มีไฟล์ชื่อซ้ำ: {Shortened(name)}";
                return null;
            }
        }

        problem = null;
        return files;
    }

    private static RunUpload? Check(
        SortedDictionary<string, byte[]> files, IReadOnlyCollection<string> sizes, out string? problem)
    {
        if (new[] { Results, Report, About }.FirstOrDefault(n => !files.ContainsKey(n)) is { } missing)
        {
            problem = $"ไม่มี {missing}";
            return null;
        }

        // The format first, so that a file of another one is told so rather than called broken.
        var format = FormatOf(files[Results]);
        if (format is not { } read || !LeaderboardResults.Readable(read))
        {
            problem = format is null
                ? "results.json อ่านไม่ได้"
                : $"ไม่รู้จักรูปแบบผล {format} (เว็บนี้อ่านรูปแบบ {LeaderboardResults.CurrentFormat})";
            return null;
        }

        var results = Parse<LeaderboardResults>(files[Results]);
        if (results is null || !Whole(results)
            || results.Champions.DistinctBy(c => (c.Level, c.Preset, c.Line)).Count() != results.Champions.Count)
        {
            problem = "โครงของ results.json ไม่ถูกต้อง";
            return null;
        }

        var run = Parse<ArchiveRun>(files[About]);
        if (run is null || !Whole(run) || run.Format != Format || (results.Plan is null && run.Size != results.Size) || !sizes.Contains(run.Size)
            || (ulong)run.Seed != results.Seed || run.By.Length > 80 || run.DataVersion.Length is 0 or > 100
            || !DateTimeOffset.TryParseExact(
                run.At, "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            problem = "run.json ไม่ถูกต้องหรือไม่ตรงกับ results.json";
            return null;
        }

        foreach (var (name, bytes) in files)
        {
            if (name.StartsWith(Builds, StringComparison.Ordinal) && !IsBuild(bytes))
            {
                problem = $"ไฟล์ build อ่านไม่ได้: {name}";
                return null;
            }
        }

        problem = null;
        return new RunUpload(
            run with { By = ShownName(run.By) }, files.Where(f => f.Key != About).Select(f => (f.Key, f.Value)).ToList(),
            IdentityOf(files[Results]));
    }

    private static int? FormatOf(byte[] results)
    {
        try
        {
            using var document = JsonDocument.Parse(results);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("format", out var format) && format.TryGetInt32(out var number)
                ? number
                : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static T? Parse<T>(byte[] bytes)
        where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(bytes, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Nothing that must be there is missing, and no list holds an empty place, however deep.
    private static bool Whole(object value)
    {
        if (value is IDictionary map)
        {
            return map.Values.Cast<object?>().All(v => v is not null && Whole(v));
        }

        if (value is not string && value is IEnumerable list)
        {
            return list.Cast<object?>().All(v => v is not null && Whole(v));
        }

        var type = value.GetType();
        if (type.Namespace?.StartsWith("IdleRpg", StringComparison.Ordinal) != true)
        {
            return true;
        }

        var nullability = new NullabilityInfoContext();
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            var held = property.GetValue(value);
            if (held is null)
            {
                if (!property.PropertyType.IsValueType && nullability.Create(property).ReadState == NullabilityState.NotNull)
                {
                    return false;
                }
            }
            else if (!property.PropertyType.IsValueType && !Whole(held))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsBuild(byte[] bytes)
    {
        try
        {
            BuildJson.Read(System.Text.Encoding.UTF8.GetString(bytes));
            return true;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or InvalidOperationException
            or KeyNotFoundException or FormatException or NullReferenceException or GameDataException)
        {
            return false;
        }
    }

    private static string Shortened(string name) => name.Length <= 60 ? name : name[..60] + "…";
}
