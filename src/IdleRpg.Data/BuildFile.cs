using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data.Parsing;

namespace IdleRpg.Data;

/// <summary>A named character build and where it starts, for simulations.</summary>
public sealed class NamedBuild
{
    public NamedBuild(string id, CharacterBuild build, HexCell startCell)
    {
        Id = id;
        Build = build;
        StartCell = startCell;
    }

    public string Id { get; }

    public CharacterBuild Build { get; }

    public HexCell StartCell { get; }
}

public static class BuildFile
{
    /// <summary>Loads a list of builds; throws with every problem found.</summary>
    public static IReadOnlyList<NamedBuild> Load(string path)
    {
        var errors = new List<DataError>();
        var file = Path.GetFileName(path);
        var builds = new List<NamedBuild>();
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            builds = JsonObject.RootList(new JsonContext(file, errors), document.RootElement, Parse);
        }
        catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
        {
            errors.Add(new DataError(file, "", "", e.Message));
        }

        foreach (var repeated in builds.GroupBy(b => b.Id).Where(g => g.Count() > 1))
        {
            errors.Add(new DataError(file, repeated.Key, "id", "used more than once"));
        }

        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        return builds.AsReadOnly();
    }

    private static NamedBuild Parse(JsonObject o)
    {
        var id = o.String("id");
        var build = new CharacterBuild(
            id,
            o.EnumList<ClassId>("classLevels"),
            o.Objects("skills", s => new SkillLevel(s.String("skill"), s.Int("level"))),
            o.Objects("loadout", s => new LoadoutEntry(s.String("skill"))
            {
                Rank = s.Has("rank") ? s.Int("rank") : (int?)null,
            }))
        {
            Behavior = o.Has("behavior") ? o.Enum<Behavior>("behavior") : (Behavior?)null,
            Element = o.Has("element") ? o.Enum<SkillTag>("element") : (SkillTag?)null,
            Companion = BuildJson.Companion(o),
            CharacterLevel = o.OptionalInt("characterLevel", 1),
            Stats = BuildJson.Stats(o),
        };
        return new NamedBuild(id, build, HexCell.FromOffset(o.Int("startCol"), o.Int("startRow")));
    }
}
