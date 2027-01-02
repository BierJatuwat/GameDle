using System.Text.Json.Nodes;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>Code is the validator's, null when the skill is simply at its top level.</summary>
public sealed record AddOption(ClassId From, string? Blocked, string? Code)
{
    /// <summary>
    /// Skills of higher tiers that rest on this class's points here: one fewer and they would lack points
    /// below them, so theirs have to come out first.
    /// </summary>
    public IReadOnlyList<string> HeldBy { get; init; } = Array.Empty<string>();
}

/// <summary>How far a class has paid for one of its tiers with points in the tiers below.</summary>
public sealed record TierProgress(int Tier, int Below, int Needed);

/// <summary>One upcast rank of a skill for this build: what it costs and the level it fights at (0 unlearned).</summary>
public sealed record RankOption(int Rank, bool Open, int Cost, int Level);

/// <summary>Chosen is the rank the loadout asks for, or the highest open one when it asks for none.</summary>
public sealed record SkillCapacity(int DiscountBp, int Chosen, IReadOnlyList<RankOption> Ranks);

public sealed record CapacityReport(int Pool, int Used, CapacityPool Sources);

public sealed record SkillReport(
    string Id, int Level, int Cap, string? Now, string? Next, IReadOnlyList<AddOption> Add,
    IReadOnlyList<string> AwakeChoices, bool AwakeOpen)
{
    public required SkillCapacity Capacity { get; init; }

    /// <summary>Its name with the weapon held.</summary>
    public required string Name { get; init; }

    /// <summary>Levels the worn items add; an unlearned active skill with some can still be equipped.</summary>
    public int Bonus { get; init; }

    /// <summary>One for each weapon group, for a skill that comes out differently; else empty.</summary>
    public IReadOnlyList<FormReport> Forms { get; init; } = Array.Empty<FormReport>();
}

/// <summary>A cell of an aim, in axial steps from the one using the skill, who faces east.</summary>
public sealed record AimCell(int Q, int R);

public sealed record FormReport(
    string Group, string Name, string Text, int Range, IReadOnlyList<AimCell> Cells, bool Held);

public sealed record ClassReport(
    ClassId Id, int Level, int Tier, int Points, int Spent, int SubclassSlots, IReadOnlyList<string> Subclasses)
{
    /// <summary>Whether this class has Magical Secrets.</summary>
    public bool Secrets { get; init; }

    /// <summary>The gauges the class brings.</summary>
    public IReadOnlyList<string> Mechanics { get; init; } = Array.Empty<string>();

    /// <summary>One for each tier its tree has, lowest first.</summary>
    public IReadOnlyList<TierProgress> Tiers { get; init; } = Array.Empty<TierProgress>();
}

public sealed record GaugeOption(string Id, ClassId Class, bool IsBase);

/// <summary>Blocked is the validator's reason against one more point, null when it is allowed.</summary>
public sealed record StatLine(StatId Id, int Value, int? NextCost, string? Blocked);

/// <summary>Plain is the unit from class levels alone; Final has the stats on top. Passives are in neither.</summary>
public sealed record StatReport(
    int CharacterLevel, int Budget, int Spent, IReadOnlyList<StatLine> Lines, UnitStats? Plain, UnitStats? Final);

public sealed record BuildReport(
    JsonNode Json, IReadOnlyList<BuildError> Errors, IReadOnlyList<ClassReport> Classes,
    IReadOnlyList<SkillReport> Skills, IReadOnlyList<GaugeOption> GaugeUses,
    int SecretSlots, IReadOnlyList<string> SecretOptions, bool NeedsElement)
{
    public required StatReport Stats { get; init; }

    public required IReadOnlyList<ValueSource> Values { get; init; }

    public required CapacityReport Capacity { get; init; }

    public required EquipmentReport Equipment { get; init; }

    /// <summary>The kind of weapon in the first hand, from the item worn there or an old build's own.</summary>
    public string? Weapon { get; init; }

    /// <summary>The further pairs of weapons a passive offers beside the one in the first hand.</summary>
    public IReadOnlyList<PairReport> Pairs { get; init; } = Array.Empty<PairReport>();

    public CompanionReport? Companion { get; init; }
}

/// <summary>Weapons that may go in the other hand once earned, and what earning them takes.</summary>
public sealed record PairReport(IReadOnlyList<string> Weapons, bool Open, string Needs);

/// <summary>The companion's attack as a share of its owner's, at the build's character level.</summary>
public sealed record CompanionReport(int AtkBp, bool Grows);

/// <summary>
/// What the editor may show about a build. It has no rules of its own: whether something is allowed
/// is found by trying it and asking BuildValidator.
/// </summary>
public sealed class BuildAdvisor
{
    private readonly GameData _data;
    private readonly BuildValidator _validator;
    private readonly Progression _progression;
    private readonly ItemEditor _items;
    private readonly ValueSources _sources;

    public BuildAdvisor(GameData data)
    {
        _data = data;
        _validator = new BuildValidator(data.Skills, data.ClassTiers, data.Combat, data.Companions, data.Stats, data.Weapons, data.ItemSkills);
        _items = new ItemEditor(data);
        _sources = new ValueSources(data);
        _progression = new Progression(data.Skills, data.Combat.Progression, data.ClassTiers);
    }

    public BuildReport Check(CharacterBuild build)
    {
        var outfit = Wearing.Of(_data.Items, build, _data.Skills);
        var worn = outfit.Effects;
        var errors = _validator.Validate(build, worn);
        var classes = build.ClassLevels.Where(c => _data.ClassStats.Order.Contains(c)).Distinct().ToList();
        var secrets = _data.Skills.Where(s => _progression.CanBeSecret(build, s)).Select(s => s.Id).ToList();
        var skills = _data.Skills
            .Where(s => s.Classes.Any(t => classes.Contains(t.Class))
                || build.LevelOf(s.Id) > 0 || build.MagicalSecrets.Contains(s.Id) || Bonus(build, worn, s) > 0)
            .Concat(EquipmentRules.Granted(worn))
            .Select(s => Skill(build, worn, s, classes))
            .ToList();

        return new BuildReport(
            JsonNode.Parse(BuildJson.Write(build))!,
            errors,
            classes.Select(c => Class(build, c)).ToList(),
            skills,
            Uses(build, classes),
            _progression.SecretSlots(build),
            _progression.SecretSlots(build) > 0 ? secrets : new List<string>(),
            _data.Skills.Any(s => build.LevelOf(s.Id) > 0
                && s.Effects.Any(e => e is ModifierEffect { Choice: "element" })))
        {
            Stats = Stats(build, worn, errors),
            Values = Values(build, worn),
            Capacity = Capacity(build, worn),
            Equipment = _items.Report(build, outfit),
            Weapon = worn.Weapon ?? build.Weapon,
            Pairs = Pairs(build, worn.Weapon),
            Companion = Companion(build),
        };
    }

    private IReadOnlyList<PairReport> Pairs(CharacterBuild build, string? mainHand) =>
        _data.Skills
            .Where(s => mainHand != null && (s.OffHand?.Mastery?.Main.Contains(mainHand) ?? false))
            .Select(s => new PairReport(
                s.OffHand!.Mastery!.Weapons,
                s.Mastered(build) != null,
                $"ต้องมี {s.Name} เลเวล {s.OffHand.Mastery.SkillLevel} และ {string.Join(" หรือ ", s.Classes.Select(c => c.Class.Name))}"
                    + $" เลเวล {s.OffHand.Mastery.ClassLevel}"))
            .ToList();

    private CompanionReport? Companion(CharacterBuild build) =>
        _data.Companions.Types.FirstOrDefault(t => t.Id == build.Companion?.Type) is { } type
            ? new CompanionReport(StatRules.CompanionAtkBp(type, build.CharacterLevel), type.AtkByLevel.Count > 0)
            : null;

    private int Bonus(CharacterBuild build, EquipmentEffects worn, SkillDef skill) =>
        EquipmentRules.LevelBonus(_data.Combat.Tags, worn, build, skill);

    private CapacityReport Capacity(CharacterBuild build, EquipmentEffects worn)
    {
        var use = CapacityRules.Use(
            _data.Capacity, _data.Skills, _data.Combat.Progression.AwakeLevels, build, worn, _data.Combat.Tags);
        return new CapacityReport(use.Pool, use.Used, use.Sources);
    }

    private SkillCapacity Cost(CharacterBuild build, EquipmentEffects worn, SkillDef skill)
    {
        var awakeLevels = _data.Combat.Progression.AwakeLevels;
        var level = build.LevelOf(skill.Id);
        var unlocked = Awakening.UnlockedRank(level, awakeLevels);
        // Passives have no rank.
        var top = skill.Kind == SkillKind.Passive ? 0 : awakeLevels.Count;
        var ranks = Enumerable.Range(0, top + 1)
            .Select(rank => new RankOption(
                rank,
                rank <= unlocked,
                CapacityRules.Line(_data.Capacity, _data.Skills, build, skill, rank, worn, _data.Combat.Tags).Cost,
                EquipmentRules.Level(_data.Combat.Tags, worn, build, skill, rank, awakeLevels)))
            .ToList();
        var asked = build.Loadout.FirstOrDefault(l => l.SkillId == skill.Id)?.Rank;
        return new SkillCapacity(
            CapacityRules.DiscountBp(_data.Capacity, _data.Skills, build, skill, worn, _data.Combat.Tags),
            asked ?? Math.Min(unlocked, top),
            ranks);
    }

    // Nothing to tell for a build with no class the game knows.
    private IReadOnlyList<ValueSource> Values(CharacterBuild build, EquipmentEffects worn) =>
        Stages(build, worn) is { } stages ? _sources.Of(build, worn, stages) : Array.Empty<ValueSource>();

    private UnitStages? Stages(CharacterBuild build, EquipmentEffects worn) =>
        build.ClassLevels.Count > 0 && build.ClassLevels.All(c => _data.ClassStats.Order.Contains(c))
            ? UnitStages.Of(
                new BaseStatCalculator(_data.ClassStats), _data.Stats, _data.Weapons,
                EquipmentRules.Worn(build, worn), worn)
            : null;

    private StatReport Stats(CharacterBuild build, EquipmentEffects worn, IReadOnlyList<BuildError> errors)
    {
        var rules = _data.Stats;
        var lines = Enum.GetValues<StatId>()
            .Select(id =>
            {
                var value = build.Stats.Of(id);
                var more = build with { Stats = build.Stats.With(id, value + 1) };
                // Only what the point itself would newly break counts against it.
                var problem = _validator.Validate(more, worn).Except(errors).FirstOrDefault(e =>
                    e.Code is BuildErrorCodes.StatPointsExceeded or BuildErrorCodes.StatAboveCap);
                return new StatLine(id, value, StatRules.NextCost(rules, value), problem?.Message);
            })
            .ToList();

        var stages = Stages(build, worn);
        return new StatReport(
            build.CharacterLevel,
            StatRules.Budget(rules, build.CharacterLevel),
            StatRules.Spent(rules, build.Stats),
            lines,
            stages?.Plain,
            stages?.Final);
    }

    private ClassReport Class(CharacterBuild build, ClassId id)
    {
        var tier = _progression.Tier(build, id);
        return new ClassReport(
            id,
            Progression.ClassLevel(build, id),
            tier,
            _progression.PointsFor(build, id),
            build.SpentPoints?.Where(p => p.From == id).Sum(p => p.Points) ?? 0,
            _data.Combat.Progression.SubclassTiers.Count(t => tier >= t),
            _data.ClassTiers.Gauges.Where(g => g.Class == id)
                .SelectMany(g => g.Uses.Where(u => !u.IsBase && u.MinTier <= tier).Select(u => u.Id))
                .ToList())
        {
            Secrets = _data.Combat.Progression.SecretClasses.Contains(id),
            Mechanics = _data.ClassTiers.Gauges.Where(g => g.Class == id).Select(g => g.Id).ToList(),
            Tiers = _data.Skills.SelectMany(s => s.Classes).Where(c => c.Class == id)
                .Select(c => c.UnlockLevel).Distinct().OrderBy(u => u)
                .Select(u => new TierProgress(u, _progression.PointsBelow(build, id, u), _progression.PointsNeededBelow(u)))
                .ToList(),
        };
    }

    private IReadOnlyList<GaugeOption> Uses(CharacterBuild build, List<ClassId> classes) =>
        _data.ClassTiers.Gauges.Where(g => classes.Contains(g.Class))
            .SelectMany(g => g.Uses.Select(u => new GaugeOption(u.Id, g.Class, u.IsBase)))
            .Where(o => _validator.Validate(build with { GaugeUses = new[] { new GaugeUseChoice(o.Id) } })
                .All(e => e.Code != BuildErrorCodes.GaugeUseNotAvailable))
            .ToList();

    private SkillReport Skill(CharacterBuild build, EquipmentEffects worn, SkillDef skill, List<ClassId> classes)
    {
        var level = build.LevelOf(skill.Id);
        var cap = _progression.Cap(build, skill);
        var choice = build.AwakeChoices.TryGetValue(skill.Id, out var picked) ? picked : (int?)null;
        var awakeLevels = _data.Combat.Progression.AwakeLevels;
        var choiceAwake = skill.Awakes.FirstOrDefault(a => a.Choices.Count > 0);
        var valid = choiceAwake is null || choice is null || (choice >= 0 && choice < choiceAwake.Choices.Count);

        var weapon = WeaponRules.Held(_data.Weapons, EquipmentRules.Worn(build, worn));
        SkillDef Held(int at, int? picked, WeaponDef? with) => EquipmentRules.Patch(
            _data.Combat.Tags, worn,
            WeaponRules.Reach(WeaponRules.Resolve(skill, with, at, picked, awakeLevels), with));
        // Items raise a learned skill past its cap and lend an unlearned active one.
        var bonus = Bonus(build, worn, skill);
        var fights = level > 0 || skill.Kind == SkillKind.Active ? level + bonus : 0;
        string Text(int at) => skill.OffHand is { } hands
            ? SkillText.OffHand(hands, at, _data.Weapons)
            : SkillText.Describe(Held(at, valid ? choice : null, weapon), at);

        // Each choice as it would read at the level that opens it, or the current one if higher.
        var choices = choiceAwake is null
            ? new List<string>()
            : Enumerable.Range(0, choiceAwake.Choices.Count)
                .Select(i =>
                {
                    var at = Math.Max(level, awakeLevels[choiceAwake.Tier - 1]);
                    return SkillText.Describe(Held(at, i, weapon), at);
                })
                .ToList();

        var shown = Math.Max(1, fights);
        var forms = skill.Forms.Count == 0
            ? new List<FormReport>()
            : _data.Weapons.Select(w => w.Group).Prepend(WeaponGroups.Melee).Distinct()
                .Select(group =>
                {
                    var with = group == WeaponRules.Group(weapon)
                        ? weapon
                        : _data.Weapons.FirstOrDefault(w => w.Group == group);
                    var formed = Held(shown, valid ? choice : null, with);
                    return new FormReport(
                        group, formed.Name, SkillText.Describe(formed, shown), formed.Targeting?.Range ?? 0,
                        Aim(formed.Targeting), group == WeaponRules.Group(weapon));
                })
                .ToList();

        var payers = skill.Classes.Select(c => c.Class).Where(classes.Contains).ToList();
        if (_progression.IsSecret(build, skill))
        {
            payers.AddRange(_progression.SecretPayers(build, skill).Where(c => !payers.Contains(c)).ToList());
        }

        return new SkillReport(
            skill.Id,
            level,
            cap,
            fights > 0 ? Text(fights) : null,
            level < skill.MaxLevel ? Text(fights + 1) : null,
            payers.Select(from => Option(build, skill, from) with { HeldBy = HeldBy(build, skill, from) }).ToList(),
            choices,
            choiceAwake is not null && level >= awakeLevels[choiceAwake.Tier - 1])
        {
            Capacity = Cost(build, worn, skill),
            Bonus = bonus,
            Name = Held(shown, null, weapon).Name,
            Forms = forms,
        };
    }

    // The cells a cast covers on open ground, drawn by the engine's own shapes.
    private static IReadOnlyList<AimCell> Aim(TargetingDef? targeting)
    {
        if (targeting is null || targeting.Affects == Affects.Self)
        {
            return Array.Empty<AimCell>();
        }

        var board = new Board(25, 25);
        var from = HexCell.FromOffset(12, 12);
        var away = from;
        for (var i = 0; i < targeting.Range; i++)
        {
            away = away.Neighbor(0);
        }

        var shape = targeting.Shape;
        var cells = shape.Type switch
        {
            ShapeType.Line => HexShapes.Line(board, from, 0, shape.Length),
            ShapeType.Cone => HexShapes.Cone(board, from, 0, shape.Depth),
            ShapeType.Circle => HexShapes.Circle(board, away, shape.Radius),
            _ => HexShapes.Single(board, away),
        };
        return cells.Where(c => c != from).Select(c => new AimCell(c.Q - from.Q, c.R - from.R)).ToList();
    }

    private IReadOnlyList<string> HeldBy(CharacterBuild build, SkillDef skill, ClassId from)
    {
        var spent = build.SpentPoints?.ToList();
        var at = spent?.FindIndex(p => p.SkillId == skill.Id && p.From == from && p.Points > 0) ?? -1;
        if (spent is null || at < 0)
        {
            return Array.Empty<string>();
        }

        spent[at] = spent[at] with { Points = spent[at].Points - 1 };
        var less = build with { SpentPoints = spent };
        return spent.Where(p => p.From == from && p.Points > 0).Select(p => p.SkillId).Distinct()
            .Where(id => _data.Skills.FirstOrDefault(s => s.Id == id) is { } other
                && _progression.LowerTierShortfall(less, other, from) > _progression.LowerTierShortfall(build, other, from))
            .ToList();
    }

    // Why one more point from this class is not allowed, or nothing when it is.
    private AddOption Option(CharacterBuild build, SkillDef skill, ClassId from)
    {
        if (build.LevelOf(skill.Id) >= skill.MaxLevel)
        {
            return new AddOption(from, "เลเวลสูงสุดแล้ว", null);
        }

        var more = build with
        {
            SpentPoints = (build.SpentPoints ?? Array.Empty<SpentPoint>())
                .Append(new SpentPoint(skill.Id, from, 1)).ToList(),
        };
        var overspent = $"{from} points spent";
        var problem = _validator.Validate(more).FirstOrDefault(e =>
            // An awake or element still to be picked does not stop the point.
            e.Code != BuildErrorCodes.AwakeChoiceMissing && e.Code != BuildErrorCodes.ElementMissing
            && (e.SkillId == skill.Id
                || (e.Code == BuildErrorCodes.PointsExceeded && e.Message.Contains(overspent))));
        return new AddOption(from, problem?.Message, problem?.Code);
    }
}
