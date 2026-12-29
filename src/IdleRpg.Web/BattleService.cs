using System.Text.Json;
using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>Custom, when present, is the editor's own build and Build is ignored.</summary>
public sealed record BattleRequest(
    string? Build, int Stage, string? Preset, long Seed, JsonElement? Custom = null);

public sealed record BattleResponse(
    string Outcome, string Reason, int DurationMs, BoardConfig Board,
    IReadOnlyList<JsonObject> Events, BattleSummary Summary)
{
    /// <summary>The character's weapon id, null for its class's own.</summary>
    public string? Weapon { get; init; }

    /// <summary>The version of the game data it was fought with. It is not part of the event log.</summary>
    public string ContentVersion { get; init; } = "";

    /// <summary>The names the build's skills go by with its weapon, where they differ.</summary>
    public IReadOnlyDictionary<string, string> FormNames { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// For each character of the party, by unit id, the names its skills go by with the weapon it holds, where
    /// they differ. Two who use one skill with different weapons each have their own.
    /// </summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> FormNamesByUnit { get; init; } =
        new Dictionary<int, IReadOnlyDictionary<string, string>>();

    /// <summary>Skills that strike back on their own, so their hits come with no cast.</summary>
    public IReadOnlyList<string> Counters { get; init; } = Array.Empty<string>();

    /// <summary>Every unit that appears, by its id. It is not part of the event log.</summary>
    public IReadOnlyDictionary<int, UnitLook> Units { get; init; } = new Dictionary<int, UnitLook>();

    /// <summary>Every skill and damage source that appears, by its id. It is not part of the event log.</summary>
    public IReadOnlyDictionary<string, SourceLook> Looks { get; init; } = new Dictionary<string, SourceLook>();

    /// <summary>What each character wears, by unit id. It is not part of the event log.</summary>
    public IReadOnlyDictionary<int, GearLook> Gear { get; init; } = new Dictionary<int, GearLook>();
}

/// <summary>Runs one fight for the page. The page only ever draws what the events say.</summary>
public sealed class BattleService
{
    public const int MaxStage = 100;

    private readonly GameData _data;
    private readonly UnitFactory _units;
    private readonly StageFactory _stages;

    public BattleService(GameData data, IReadOnlyList<NamedBuild> builds)
    {
        _data = data;
        Builds = builds;
        _units = new UnitFactory(
            data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
            data.Companions, data.Stats, data.Weapons);
        _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
    }

    public IReadOnlyList<NamedBuild> Builds { get; }

    /// <summary>Of the data the game loaded; see IdleRpg.Data.ContentVersion.</summary>
    public string ContentVersion { get; init; } = "";

    public Editor Editor => new(_data);

    public ItemList Items => new(_data);

    public IReadOnlyList<string>? Wearable(string json, string? position, out string? problem)
    {
        try
        {
            problem = null;
            return Items.Wearable(BuildJson.Read(json), position);
        }
        catch (GameDataException e)
        {
            problem = e.Message;
            return null;
        }
    }

    public IReadOnlyList<StagePreset> Presets => _data.Stage.Presets;

    public IReadOnlyList<CompanionDef> Companions => _data.Companions.Types;

    public IReadOnlyDictionary<string, string> FormNames(CharacterBuild build)
    {
        var group = WeaponRules.Group(WeaponRules.Held(_data.Weapons, build));
        return _data.Skills
            .Select(s => (s.Id, Form: s.Forms.FirstOrDefault(f => f.Group == group)))
            .Where(s => s.Form is not null)
            .ToDictionary(s => s.Id, s => s.Form!.Name);
    }

    /// <summary>Skill ids to their English names.</summary>
    public IReadOnlyDictionary<string, string> SkillNames =>
        _data.Skills.Concat(_data.ItemSkills).Select(s => (s.Id, s.Name))
            // What an item or a set does in a fight is logged under these.
            .Concat(_data.Items.Items.Select(i => (Id: "item:" + i.Id, i.Name)))
            .Concat(_data.Items.Sets.Select(s => (Id: "set:" + s.Id, Name: "ชุด" + s.Name)))
            .Concat(_data.Enemies.SelectMany(e => e.Skills).Select(s => (s.Id, Name: Title(s.Id))))
            .Concat(_data.Companions.Types.SelectMany(t => t.Skills).Select(s => (s.Id, s.Name)))
            .DistinctBy(s => s.Id)
            .ToDictionary(s => s.Id, s => s.Name);

    /// <summary>Null with a message when the request names something that does not exist.</summary>
    public BattleResponse? Run(BattleRequest request, out string? problem)
    {
        var build = request.Custom is { } custom
            ? Custom(custom, out var broken)
            : Named(request.Build, out broken);
        problem = build is null ? broken
            : Presets.All(p => p.Id != request.Preset) ? "unknown preset"
            : request.Stage < 1 || request.Stage > MaxStage ? $"stage must be from 1 to {MaxStage}"
            : request.Seed < 0 ? "seed must not be negative"
            : null;
        if (problem is not null)
        {
            return null;
        }

        var worn = Wearing.Of(_data.Items, build!.Build, _data.Skills).Effects;
        var party = _units.CreateParty(build.Build, build.StartCell, worn);
        var input = _stages.Create(request.Stage, request.Preset!, party, (ulong)request.Seed);
        var result = BattleEngine.Run(input);
        var units = FightLooks.Units(input, result, new[] { new Fielded(build.Build, worn) });
        return new BattleResponse(
            result.Outcome == BattleOutcome.Victory ? "victory" : "defeat",
            result.Reason == EndReason.Timeout ? "timeout" : "elimination",
            result.DurationMs, _data.Combat.Board,
            result.Events.Select(e => EventJson.Write(e, _data.Combat.Tags)).ToList(), BattleSummary.From(result))
        {
            ContentVersion = ContentVersion,
            Units = units,
            Looks = FightLooks.Looks(_data, result, units),
            Gear = GearLooks.Of(_data, units, new[] { new Fielded(build.Build, worn) }),
            Weapon = EquipmentRules.Worn(build.Build, worn).Weapon,
            FormNames = FormNames(EquipmentRules.Worn(build.Build, worn)),
            FormNamesByUnit = NamesByUnit(units, new[] { EquipmentRules.Worn(build.Build, worn) }),
            Counters = party[0].Skills.Where(s => s.Def.Effects.Any(e => e is TriggerEffect { On: "meleeEvade" }))
                .Select(s => s.Def.Id)
                .ToList(),
        };
    }

    /// <summary>A party of test builds and editor builds, standing where the page put them.</summary>
    public IReadOnlyList<UnitSpec>? Party(
        IReadOnlyList<PartyMember> members, out IReadOnlyList<Fielded>? builds, out string? problem)
    {
        builds = null;
        if (members is null || members.Count < 1 || members.Count > ContentValidator.MaxParty)
        {
            problem = $"ปาร์ตี้ต้องมี 1–{ContentValidator.MaxParty} ตัว";
            return null;
        }

        var found = new List<Fielded>();
        var units = new List<IReadOnlyList<UnitSpec>>();
        try
        {
            foreach (var member in members)
            {
                var named = member.Custom is { ValueKind: JsonValueKind.Object } custom
                    ? Custom(custom, out problem)
                    : Named(member.Build, out problem);
                if (named is null)
                {
                    return null;
                }

                // The party screen places the character; the companion finds its own cell beside it.
                var build = named.Build.Companion is { } pet
                    ? named.Build with { Companion = pet with { StartCell = null } }
                    : named.Build;
                var worn = Wearing.Of(_data.Items, build, _data.Skills).Effects;
                units.Add(_units.CreateParty(build, HexCell.FromOffset(member.Col, member.Row), worn));
                found.Add(new Fielded(build, worn));
            }

            var party = PartySetup.Combine(units, _data.Combat.Board);
            builds = found;
            problem = null;
            return party;
        }
        catch (ArgumentException e)
        {
            problem = e.Message;
            return null;
        }
    }

    // Characters are placed in the order of the party, so their ids run in that order too.
    private IReadOnlyDictionary<int, IReadOnlyDictionary<string, string>> NamesByUnit(
        IReadOnlyDictionary<int, UnitLook> units, IReadOnlyList<CharacterBuild> builds) =>
        units.Where(u => u.Value.Kind == "character").OrderBy(u => u.Key)
            .Zip(builds, (unit, build) => (unit.Key, Names: FormNames(build)))
            .ToDictionary(p => p.Key, p => p.Names);

    /// <summary>A fight as the replay page takes it.</summary>
    public BattleResponse Respond(BattleInput input, BattleResult result, IReadOnlyList<Fielded> party)
    {
        var builds = party.Select(f => EquipmentRules.Worn(f.Build, f.Worn)).ToList();
        var units = FightLooks.Units(input, result, party);
        return new(
            result.Outcome == BattleOutcome.Victory ? "victory" : "defeat",
            result.Reason == EndReason.Timeout ? "timeout" : "elimination",
            result.DurationMs, _data.Combat.Board,
            result.Events.Select(e => EventJson.Write(e, _data.Combat.Tags)).ToList(), BattleSummary.From(result))
        {
            ContentVersion = ContentVersion,
            Units = units,
            Looks = FightLooks.Looks(_data, result, units),
            Gear = GearLooks.Of(_data, units, party),
            Weapon = builds.Count > 0 ? builds[0].Weapon : null,
            FormNamesByUnit = NamesByUnit(units, builds),
            FormNames = builds.SelectMany(FormNames).DistinctBy(p => p.Key).ToDictionary(p => p.Key, p => p.Value),
            Counters = builds.SelectMany(b => b.Loadout.Select(l => l.SkillId)).Distinct()
                .Where(id => _data.Skills.Any(s => s.Id == id
                    && s.Effects.Any(e => e is TriggerEffect { On: "meleeEvade" })))
                .ToList(),
        };
    }

    private NamedBuild? Named(string? id, out string? problem)
    {
        var build = Builds.FirstOrDefault(b => b.Id == id);
        problem = build is null ? "unknown build" : null;
        return build;
    }

    private NamedBuild? Custom(JsonElement json, out string? problem)
    {
        CharacterBuild build;
        try
        {
            build = BuildJson.Read(json.GetRawText());
        }
        catch (GameDataException e)
        {
            problem = e.Message;
            return null;
        }

        var errors = new BuildValidator(
                _data.Skills, _data.ClassTiers, _data.Combat, _data.Companions, _data.Stats, _data.Weapons,
                _data.ItemSkills)
            .Validate(build, Wearing.Of(_data.Items, build, _data.Skills).Effects);
        if (errors.Count > 0)
        {
            problem = string.Join("; ", errors.Select(e => e.Code + ": " + e.Message));
            return null;
        }

        problem = null;
        if (string.IsNullOrWhiteSpace(build.Name))
        {
            build = build with { Name = "hero" };
        }

        return new NamedBuild(build.Name, build, build.StartCell ?? HexCell.FromOffset(3, 1));
    }

    // Enemy skills have no display name in the data.
    private static string Title(string id) =>
        string.Join(' ', id.Split('-').Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
}
