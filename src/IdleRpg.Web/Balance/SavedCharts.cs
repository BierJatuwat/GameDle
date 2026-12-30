using System.Text.Json;

namespace IdleRpg.Web;

/// <summary>A graph a user of the dashboard put together: its name and what it asks for, not its numbers.</summary>
public sealed record SavedChart(string Id, string Name, string Query, string By, string ByEmail, string At);

/// <summary>The team's saved graphs (task 48), in one file beside the runs.</summary>
public sealed class SavedCharts
{
    public const int LongestName = 60;
    public const int LongestQuery = 2000;
    public const int Most = 200;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _file;
    private readonly object _gate = new();

    public SavedCharts(string folder) => _file = Path.Combine(Path.GetFullPath(folder), "charts.json");

    public IReadOnlyList<SavedChart> All()
    {
        lock (_gate)
        {
            return Read();
        }
    }

    public SavedChart? Add(string? name, string? query, string by, string byEmail, string at, out string problem)
    {
        name = name?.Trim() ?? "";
        problem = name.Length is 0 or > LongestName ? $"ชื่อกราฟต้องยาว 1–{LongestName} ตัวอักษร"
            : query is null or { Length: 0 or > LongestQuery } ? "ข้อมูลกราฟไม่ถูกต้อง"
            : "";
        if (problem.Length > 0)
        {
            return null;
        }

        lock (_gate)
        {
            var all = Read();
            if (all.Count >= Most)
            {
                problem = $"บันทึกได้ไม่เกิน {Most} กราฟ ลบของเก่าก่อน";
                return null;
            }

            var chart = new SavedChart(Guid.NewGuid().ToString("N")[..12], name, query!, by, byEmail, at);
            Write(all.Append(chart).ToList());
            return chart;
        }
    }

    public SavedChart? Find(string id) => All().FirstOrDefault(c => c.Id == id);

    public void Remove(string id)
    {
        lock (_gate)
        {
            Write(Read().Where(c => c.Id != id).ToList());
        }
    }

    // A file that cannot be read is left as it is: nothing is saved over it.
    private List<SavedChart> Read() =>
        File.Exists(_file) ? JsonSerializer.Deserialize<List<SavedChart>>(File.ReadAllText(_file), Json) ?? new() : new();

    private void Write(List<SavedChart> charts)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file + ".new", JsonSerializer.Serialize(charts, Json));
        File.Move(_file + ".new", _file, overwrite: true);
    }
}
