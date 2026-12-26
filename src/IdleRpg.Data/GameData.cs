using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data.Parsing;

namespace IdleRpg.Data;

/// <summary>Everything the game loads from data/. Immutable.</summary>
public sealed class GameData
{
    private GameData(
        IReadOnlyList<SkillDef> skills, IReadOnlyList<EnemyDef> enemies,
        StageConfig stage, CombatConfig combat, ClassBaseStats classStats, ClassTiers classTiers,
        CompanionRules companions)
    {
        Companions = companions;
        Skills = skills;
        Enemies = enemies;
        Stage = stage;
        Combat = combat;
        ClassStats = classStats;
        ClassTiers = classTiers;
    }

    /// <summary>In file order.</summary>
    public IReadOnlyList<SkillDef> Skills { get; }

    /// <summary>In file order.</summary>
    public IReadOnlyList<EnemyDef> Enemies { get; }

    public StageConfig Stage { get; }

    public CombatConfig Combat { get; }

    public ClassBaseStats ClassStats { get; }

    public ClassTiers ClassTiers { get; }

    public CompanionRules Companions { get; }

    /// <summary>Loads the data directory; throws with every problem found, not just the first.</summary>
    public static GameData Load(string path)
    {
        var errors = new List<DataError>();
        var skills = LoadFile(path, "skills.json", errors, SkillParser.ParseSkills);
        var enemies = LoadFile(path, "enemies.json", errors, EnemyParser.ParseEnemies);
        var stage = LoadFile(path, "stage-config.json", errors, ConfigParser.ParseStage);
        var combat = LoadFile(path, "combat-config.json", errors, ConfigParser.ParseCombat);
        var classStats = LoadFile(path, "class-base-stats.json", errors, ConfigParser.ParseClassStats);

        var classTiers = LoadFile(path, "class-tiers.json", errors, ConfigParser.ParseClassTiers);

        var companions = LoadFile(path, "companions.json", errors, CompanionParser.Parse);

        Validator.Validate(skills, enemies, stage, errors);
        Validator.ValidateTiers(classTiers, errors);

        if (errors.Count > 0)
        {
            throw new GameDataException(errors);
        }

        return new GameData(skills!, enemies!, stage!, combat!, classStats!, classTiers!, companions!);
    }

    private static T? LoadFile<T>(
        string directory, string file, List<DataError> errors, Func<JsonContext, JsonElement, T?> parse)
        where T : class
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, file)));
            return parse(new JsonContext(file, errors), document.RootElement);
        }
        catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException)
        {
            errors.Add(new DataError(file, "", "", e.Message));
            return null;
        }
    }
}
