using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Turns a build into a unit for a fight, rejecting builds the rules do not allow.</summary>
public sealed class UnitFactory
{
    private readonly IReadOnlyList<SkillDef> _skills;
    private readonly ClassBaseStats _classes;
    private readonly ClassTiers _tiers;
    private readonly CombatConfig _config;
    private readonly IUnitStatCalculator _stats;
    private readonly BuildValidator _validator;
    private readonly Progression _progression;
    private readonly CompanionRules _companions;
    private readonly StatConfig? _statRules;
    private readonly IReadOnlyList<WeaponDef> _weapons;

    public UnitFactory(
        IReadOnlyList<SkillDef> skills, ClassBaseStats classes, ClassTiers tiers, CombatConfig config,
        IUnitStatCalculator stats, CompanionRules? companions = null, StatConfig? statRules = null,
        IReadOnlyList<WeaponDef>? weapons = null)
    {
        _weapons = weapons ?? Array.Empty<WeaponDef>();
        _statRules = statRules;
        _companions = companions ?? CompanionRules.None;
        _skills = skills;
        _classes = classes;
        _tiers = tiers;
        _config = config;
        _stats = stats;
        _validator = new BuildValidator(skills, tiers, config, companions, statRules, _weapons);
        _progression = new Progression(skills, config.Progression, tiers);
    }

    /// <param name="equipment">What the build wears comes to; null or None is nothing worn.</param>
    public UnitSpec Create(CharacterBuild build, HexCell startCell, EquipmentEffects? equipment = null)
    {
        var worn = equipment ?? EquipmentEffects.None;
        var errors = _validator.Validate(build, worn);
        if (errors.Count > 0)
        {
            throw new ArgumentException(
                "Invalid build: " + string.Join("; ", errors.Select(e => e.Code + ": " + e.Message)) + ".");
        }

        build = EquipmentRules.Worn(build, worn);
        var stats = _stats.Calculate(build.ClassLevels);
        var weapon = WeaponRules.Held(_weapons, build);
        if (weapon is not null)
        {
            stats = stats with { AttackRange = weapon.AttackRange };
        }
        stats = EquipmentRules.Attacks(worn, stats);
        var (before, grows) = (stats, Growth(build, worn, weapon));
        if (build.Stats != StatAllocation.None || EquipmentRules.Converts(worn))
        {
            // The validator above has refused a build with stats when there are no rules for them.
            stats = StatRules.Apply(
                _statRules!, stats, build.Stats,
                EquipmentRules.Attack(worn, ItemStats.PAtk, weapon?.PAtkStat ?? StatId.Str),
                EquipmentRules.Attack(worn, ItemStats.MAtk, StatId.Int));
        }

        stats = EquipmentRules.Flats(worn, stats);
        var first = _classes.Classes[build.ClassLevels[0]];
        return new UnitSpec(
            Side.Player, build.Name, stats, build.Behavior ?? weapon?.DefaultBehavior ?? first.DefaultBehavior,
            weapon?.BasicAttackAtk ?? first.BasicAttackAtk, Array.Empty<UnitTag>(), startCell)
        {
            CrowdedPenaltyBp = weapon?.CrowdedPenaltyBp ?? 0,
            WeaponGroup = weapon?.Group,
            WeaponId = weapon?.Id,
            BasicPattern = weapon?.Pattern,
            BasicPierceBp = weapon?.ArmorPierceBp ?? 0,
            OffHand = OffHand(build, worn, (stat, extra) => Grown(before, grows, stat, extra)),
            Skills = Skills(build, worn, (stat, extra) => Grown(before, grows, stat, extra)),
            Gauges = Gauges(build),
        };
    }

    // The share the points put in add to each attack; none when there are no rules for them.
    private (int PAtk, int MAtk) Growth(CharacterBuild build, EquipmentEffects worn, WeaponDef? weapon) =>
        _statRules is null
            ? (0, 0)
            : (StatRules.AtkBp(
                    _statRules, build.Stats, ItemStats.PAtk,
                    EquipmentRules.Attack(worn, ItemStats.PAtk, weapon?.PAtkStat ?? StatId.Str)),
                StatRules.AtkBp(
                    _statRules, build.Stats, ItemStats.MAtk,
                    EquipmentRules.Attack(worn, ItemStats.MAtk, StatId.Int)));

    // What "extra" more of an attack stat adds after the stats: the sum is multiplied and rounded once, so
    // this is the difference between the two rounded totals. Other stats do not grow.
    private static int Grown(UnitStats before, (int PAtk, int MAtk) growth, string stat, int extra)
    {
        if (stat != ItemStats.PAtk && stat != ItemStats.MAtk)
        {
            return extra;
        }

        var (value, bp) = stat == ItemStats.PAtk ? (before.PAtk, growth.PAtk) : (before.MAtk, growth.MAtk);
        return (int)(Bp.Mul(Math.Max(0, value + extra), Bp.One + bp) - Bp.Mul(value, Bp.One + bp));
    }

    // The hardest the learned passives let the other hand strike with what it holds; they do not add up.
    private OffHandSpec? OffHand(CharacterBuild build, EquipmentEffects worn, Func<string, int, int> grown)
    {
        if (worn.OffHandWeapon is not { } held)
        {
            return null;
        }

        var scale = 0;
        foreach (var skill in _skills.Where(s => s.OffHand is { } o && o.Weapons.Contains(held)))
        {
            var level = build.LevelOf(skill.Id);
            if (level > 0)
            {
                var bonus = EquipmentRules.LevelBonus(_config.Tags, worn, build, skill);
                scale = Math.Max(scale, skill.OffHand!.ScaleBp.At(level + bonus));
            }
        }

        return scale == 0 ? null : new OffHandSpec(held, scale, grown(ItemStats.PAtk, EquipmentRules.OffHandPAtkDelta(worn)));
    }

    /// <summary>The character and, when the build brings one, its companion.</summary>
    public IReadOnlyList<UnitSpec> CreateParty(
        CharacterBuild build, HexCell startCell, EquipmentEffects? equipment = null)
    {
        var owner = Create(build, startCell, equipment);
        return build.Companion is null ? new[] { owner } : new[] { owner, Companion(build.Companion, owner, build.CharacterLevel) };
    }

    private UnitSpec Companion(CompanionChoice choice, UnitSpec owner, int characterLevel)
    {
        var def = _companions.Types.First(t => t.Id == choice.Type);
        var cell = choice.StartCell ?? Beside(owner.StartCell!.Value, def.Behavior);
        if (cell == owner.StartCell!.Value)
        {
            throw new ArgumentException("A companion cannot start in its owner's cell.");
        }

        var own = owner.Stats;
        // The fight redoes these from the owner once passives are on, with the same share from the link.
        var atkBp = StatRules.CompanionAtkBp(def, characterLevel);
        var atk = (int)Bp.Mul(Math.Max(own.PAtk, own.MAtk), atkBp);
        var common = _classes.Common;
        // An attacker carries only the attack its owner is stronger in, so that Max picks that one.
        var follows = def.Attack == AtkType.Max;
        var stats = new UnitStats(
            (int)Math.Max(1, Bp.Mul(own.MaxHp, def.HpBp)),
            follows && own.MAtk > own.PAtk ? 0 : atk, follows && own.MAtk <= own.PAtk ? 0 : atk, common.AccuracyBp, 0,
            (int)Bp.Mul(own.Armor, def.ArmorBp), (int)Bp.Mul(own.MagicResist, def.MagicResistBp),
            common.CritChanceBp, common.CritDamageBp, def.AttackRange, common.AttackIntervalMs, common.MoveMsPerHex,
            StatusPowerBp: common.StatusPowerBp, StatusResistBp: common.StatusResistBp);
        return new UnitSpec(
            Side.Player, def.Id, stats, def.Behavior, def.Attack, new[] { UnitTag.Companion }, cell)
        {
            // In the order the player listed them.
            Skills = choice.Skills.Select(id => Equipped(def.Skills.First(s => s.Id == id))).ToList(),
            Companion = new CompanionLink(
                0, def.HpBp, atkBp, def.ArmorBp, def.MagicResistBp, _companions.ReturnMs)
            {
                Attack = def.Attack,
            },
        };
    }

    private static EquippedSkill Equipped(CompanionSkillDef skill) =>
        new EquippedSkill(
            new SkillDef(
                skill.Id, skill.Name, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, skill.Category, null,
                skill.Tags, skill.CooldownMs, 0, false, skill.Targeting, skill.Effects),
            1);

    // A tank steps in front where the player's rows allow; a helper stands at the side.
    private HexCell Beside(HexCell owner, Behavior behavior)
    {
        var order = behavior is Behavior.Frontline or Behavior.OwnerTarget ? new[] { 1, 2, 0, 3, 5, 4 } : new[] { 0, 3, 5, 4, 1, 2 };
        return order.Select(owner.Neighbor).First(c =>
            c.Col >= 0 && c.Col < _config.Board.Cols && c.Row >= 0 && c.Row < _config.Board.PlayerRows);
    }

    private IReadOnlyList<EquippedSkill> Skills(
        CharacterBuild build, EquipmentEffects worn, Func<string, int, int> grown)
    {
        var tags = _config.Tags;
        var granted = EquipmentRules.Granted(worn);
        var equipped = new List<EquippedSkill>();
        foreach (var entry in build.Loadout)
        {
            var skill = granted.FirstOrDefault(s => s.Id == entry.SkillId) ?? Find(entry.SkillId);
            // The rank caps everything the skill does; synergy still counts what was learned.
            var awakeLevels = _config.Progression.AwakeLevels;
            // Awakes and upcast ranks go by what was learned; what the skill does, by the items too.
            var level = EquipmentRules.OwnLevel(build, worn, skill, entry.Rank, awakeLevels);
            var choice = build.AwakeChoices.TryGetValue(skill.Id, out var picked) ? picked : (int?)null;
            var held = WeaponRules.Held(_weapons, build);
            var awake = WeaponRules.Resolve(skill, held, level, choice, awakeLevels);
            if (skill.Classes.Any(c => build.ClassLevels.Contains(c.Class)
                && _classes.Classes[c.Class].BasicAttackAtk == AtkType.Max))
            {
                awake = awake with { Effects = awake.Effects.Select(HigherAttack).ToList() };
            }

            awake = WeaponRules.Reach(awake, held);
            var rank = Awakening.UnlockedRank(level, awakeLevels);
            if (skill.ExtraTargets is { } extra && rank > 0)
            {
                var trait = new SkillTrait(SkillTrait.ExtraTargets, extra.PerRank * rank, extra.Radius);
                awake = awake with { Traits = awake.Traits.Append(trait).ToList() };
            }

            awake = EquipmentRules.Patch(tags, worn, awake);
            var fought = level + EquipmentRules.LevelBonus(tags, worn, build, skill);
            equipped.Add(new EquippedSkill(awake, fought, entry.Conditions) { SynergyBp = Synergy(build, skill) });
        }

        // Every learned passive is always on, in data order.
        foreach (var skill in _skills.Where(s => s.Kind == SkillKind.Passive))
        {
            var level = build.LevelOf(skill.Id);
            if (level < 1)
            {
                continue;
            }

            var needsElement = skill.Effects.Any(e => e is ModifierEffect { Choice: "element" });
            equipped.Add(new EquippedSkill(skill, level + EquipmentRules.LevelBonus(tags, worn, build, skill))
            {
                Element = needsElement ? build.Element : null,
            });
        }

        equipped.AddRange(EquipmentRules.Passives(tags, worn, WeaponRules.Held(_weapons, build), grown));

        return equipped;
    }

    // The skills of a class that attacks with the higher atk do so too (docs/character/04).
    private static EffectDef HigherAttack(EffectDef effect) => effect switch
    {
        DamageEffect d => d with { Atk = AtkType.Max },
        HealEffect { Atk: not null } h => h with { Atk = AtkType.Max },
        ShieldEffect { Atk: not null } s => s with { Atk = AtkType.Max },
        OverTimeEffect { Atk: not null } o => o with { Atk = AtkType.Max },
        AreaEffect a => a with { Effects = a.Effects.Select(HigherAttack).ToList() },
        _ => effect,
    };

    private int Synergy(CharacterBuild build, SkillDef skill) =>
        _progression.SynergyBp(build, skill, _config.TreeSynergyBpPerLevel);

    private IReadOnlyList<EquippedGauge> Gauges(CharacterBuild build)
    {
        var owned = new List<(GaugeDef Def, int Tier)>();
        foreach (var classId in build.ClassLevels.Distinct())
        {
            var tier = _tiers.TierFor(build.ClassLevels.Count(c => c == classId));
            owned.AddRange(_tiers.Gauges.Where(g => g.Class == classId && tier > 0).Select(g => (g, tier)));
        }

        // By default: each class's base mechanic and the chosen subclasses.
        var choices = build.GaugeUses
            ?? owned.SelectMany(g => g.Def.Uses.Where(u => u.IsBase || (u.MinTier <= g.Tier && Chosen(build, g.Def, u))))
                .OrderBy(u => u.IsBase ? 1 : 0)
                .Select(u => new GaugeUseChoice(u.Id))
                .Take(_config.MaxGaugeUses)
                .ToList();

        return owned
            .Select(g => new EquippedGauge(
                g.Def, g.Tier, choices.Where(c => g.Def.Uses.Any(u => u.Id == c.UseId)).ToList())
            {
                Passives = _tiers.Passives.Where(p => p.Class == g.Def.Class && p.MinTier <= g.Tier).ToList(),
                SongConditions = build.SongConditions,
            })
            .ToList();
    }

    private static bool Chosen(CharacterBuild build, GaugeDef gauge, GaugeUseDef use) =>
        build.Subclasses.TryGetValue(gauge.Class, out var picked) && picked.Contains(use.Id);

    private SkillDef Find(string id) => _skills.First(s => s.Id == id);
}
