using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A real fight in which one skill is sure to go off, for looking at its effect.</summary>
public sealed record SkillDemoResponse(string SkillId, string Weapon, int CasterId, int AtMs, BattleResponse Replay);

/// <summary>
/// Makes up a party and an enemy that give the skill a reason to be used, and runs the engine on them. A
/// few set-ups are tried in turn; the first in which the skill goes off is the answer.
/// </summary>
public sealed class SkillDemo
{
    private const ulong Seeds = 4;

    private readonly GameData _data;
    private readonly BattleService _battles;

    public SkillDemo(GameData data, BattleService battles)
    {
        _data = data;
        _battles = battles;
    }

    /// <summary>The skills this is for: those of a class that are used in a fight by choice.</summary>
    public IEnumerable<SkillDef> Skills =>
        _data.Skills.Where(s => s.Kind == SkillKind.Active && s.Classes.Count > 0);

    public SkillDemoResponse? Run(string skillId, string weapon, out string? problem)
    {
        var skill = Skills.FirstOrDefault(s => s.Id == skillId);
        problem = skill is null ? "ไม่ใช่สกิลอาชีพแบบกดใช้"
            : weapon is not ("melee" or "ranged") && _data.Weapons.All(w => w.Id != weapon) ? "weapon ต้องเป็น melee, ranged หรือ id ของอาวุธ"
            : null;
        if (problem is not null)
        {
            return null;
        }

        if (CannotBeShown(skill!) is { } why)
        {
            problem = why;
            return null;
        }

        var shown = Try(skill!, weapon, Friend(), out problem);
        // Some skills only answer to what an ally has put on the enemy; then the friends are poisoners.
        return shown ?? (problem is NeverCast ? Try(skill!, weapon, Poisoner(), out problem) : null);
    }

    /// <summary>The skills the preview has something to play for.</summary>
    public IEnumerable<string> Shown => Skills.Where(s => CannotBeShown(s) is null).Select(s => s.Id);

    private const string NeverCast = "ไม่มีการจัดไฟต์ใดที่ทำให้สกิลนี้ออก";

    // A skill that waits for another of its owner's skills can not be shown alone.
    private static string? CannotBeShown(SkillDef skill) =>
        skill.Effects.Any(e => e is CustomEffect { Handler: "resetCooldowns" })
            ? "ออกได้เมื่อสกิลอื่นของตัวเองติด cooldown อยู่ แต่หน้าดูใช้สกิลเดียว"
            : null;

    private SkillDemoResponse? Try(SkillDef skill, string weapon, CharacterBuild ally, out string? problem)
    {
        var skillId = skill.Id;
        var build = Arm(Build(skill, weapon), weapon);
        var json = JsonDocument.Parse(BuildJson.Write(build)).RootElement.Clone();
        var friend = JsonDocument.Parse(BuildJson.Write(ally)).RootElement.Clone();
        var heals = skill.Category == SkillCategory.Heal;
        var party = _battles.Party(
            new[]
            {
                new PartyMember(null, 3, 2, json), new PartyMember(null, 2, 3, friend),
                new PartyMember(null, 4, 3, friend),
            },
            out var fielded, out problem);
        if (party is null)
        {
            return null;
        }

        var factory = new StageFactory(_data.Stage, _data.Enemies, _data.ClassStats.Common, _data.Combat);
        // Enemies that last, first hitting gently, then hard enough to leave someone hurt.
        // An enemy the game no longer has is passed over, not asked for.
        foreach (var (enemy, count, atk) in new[]
        {
            ("grunt", 6, heals ? 40000 : 10000), ("grunt", 5, 60000), ("archer", 5, 30000), ("brute", 3, 20000),
        }.Where(f => _data.Enemies.Any(e => e.Id == f.Item1)))
        {
            var encounter = new Encounter(1, "demo", "demo", "", new[]
            {
                new EncounterWave(0, new[] { new EncounterEnemy(enemy, count) { HpScaleBp = 300000, AtkScaleBp = atk } }),
            });
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                var input = factory.CreateEncounter(encounter, 1, party, seed);
                var result = BattleEngine.Run(input);
                var caster = 1;
                var used = result.Events.FirstOrDefault(e =>
                    e is CastEvent c && c.UnitId == caster && c.SkillId == skillId
                    || e is MobilityEvent m && m.UnitId == caster && m.SkillId == skillId);
                if (used is null)
                {
                    continue;
                }

                // A heal is only worth seeing when someone is healed.
                if (heals && !result.Events.OfType<HealEvent>().Any(h => h.SourceId == skillId && h.Amount > 0))
                {
                    continue;
                }

                var at = heals
                    ? result.Events.OfType<HealEvent>().First(h => h.SourceId == skillId && h.Amount > 0).T
                    : used.T;
                // The page has one name for each skill in a fight: here it is the one the caster's weapon gives it,
                // not a friend's who carries something else.
                var response = _battles.Respond(input, result, fielded!);
                return new SkillDemoResponse(
                    skillId, weapon, caster, at, response with { FormNames = _battles.FormNames(EquipmentRules.Worn(fielded![0].Build, fielded[0].Worn)) });
            }
        }

        problem = NeverCast;
        return null;
    }

    private CharacterBuild Friend() =>
        new("friend", Enumerable.Repeat(_data.ClassStats.Order.First(
                c => _data.ClassStats.Classes[c].BasicAttackAtk == AtkType.P), 5).ToList(), Array.Empty<SkillLevel>(),
            Array.Empty<LoadoutEntry>())
        {
            CharacterLevel = 60,
        };

    private CharacterBuild Poisoner()
    {
        var blade = _data.Skills.First(s => s.Id == "poison-blade");
        return Build(blade, "melee") with { Name = "friend" };
    }

    /// <summary>A build of the first skill's class that uses all of these.</summary>
    internal CharacterBuild Build(IReadOnlyList<SkillDef> skills)
    {
        var builds = skills.Select(s => Build(s, "melee")).ToList();
        var levels = builds.SelectMany(b => b.SkillLevels).GroupBy(l => l.SkillId, StringComparer.Ordinal)
            .Select(g => new SkillLevel(g.Key, g.Max(l => l.Level))).OrderBy(l => l.SkillId, StringComparer.Ordinal).ToList();
        return builds[0] with { SkillLevels = levels, Loadout = builds.SelectMany(b => b.Loadout).ToList() };
    }

    private CharacterBuild Build(SkillDef skill, string weapon)
    {
        var home = skill.Classes[0];
        var levels = new SortedDictionary<string, int>(StringComparer.Ordinal) { [skill.Id] = 1 };
        Learn(skill, home.Class, levels);
        var conditions = skill.Category == SkillCategory.Heal
            ? new SkillConditions { AllyHpBelowBp = 9000 }
            : new SkillConditions();
        return new CharacterBuild(
            "demo",
            Enumerable.Repeat(home.Class, _data.Combat.Progression.MaxClassLevel).ToList(),
            levels.Select(p => new SkillLevel(p.Key, p.Value)).ToList(),
            new[] { new LoadoutEntry(skill.Id, conditions) })
        {
            CharacterLevel = _data.Stats.MaxCharacterLevel,
            Weapon = weapon == "ranged"
                ? _data.Weapons.First(w => w.Group != WeaponGroups.Melee && !w.ItemOnly).Id
                : _data.Weapons.Any(w => w.Id == weapon && !w.ItemOnly) ? weapon : null,
        };
    }

    // A weapon only an item gives is worn as one: the plainest item of that kind, at its lowest tier, with the
    // stats it asks for.
    private CharacterBuild Arm(CharacterBuild build, string weapon)
    {
        var item = _data.Items.Items.Where(i => i.Weapon == weapon)
            .OrderBy(i => i.Set is null ? 0 : 1).ThenBy(i => i.Powers.Count)
            .ThenBy(i => i.Rows.Count(r => r.Effect is ItemTrigger or SkillGrant))
            .FirstOrDefault();
        if (item is null || !_data.Weapons.Any(w => w.Id == weapon && w.ItemOnly))
        {
            return build;
        }

        var kind = _data.Items.Kinds.First(k => k.Id == item.Kind);
        var tier = kind.RollByTier ? _data.Items.Tiers.Min(t => t.Rows) : 0;
        var rows = kind.RollByTier ? item.Rows.Take(tier) : item.Rows;
        var stats = StatAllocation.None;
        foreach (var (stat, value) in item.Requires)
        {
            stats = stats.With(stat, value);
        }

        var hand = Wearing.Positions(_data.Items).First(p => p.Slot.HoldsWeapon).Key;
        return build with
        {
            Stats = stats,
            Equipment = new Dictionary<string, ItemInstance>
            {
                [hand] = new ItemInstance("demo-weapon", item.Id)
                {
                    Tier = tier,
                    Base = item.Base.Select(_ => ItemInstance.Positions / 2).ToList(),
                    Rows = rows.Select(r => new ItemRowRoll(r.Id, ItemInstance.Positions / 2)).ToList(),
                },
            },
        };
    }

    // Whatever the skill asks for first, and what those ask for.
    private void Learn(SkillDef skill, ClassId from, IDictionary<string, int> levels)
    {
        foreach (var need in skill.Classes.First(c => c.Class == from).Requires)
        {
            var other = need.SkillId is { } id
                ? _data.Skills.First(s => s.Id == id)
                : _data.Skills.First(s => s.Classes.Any(c => c.Class == from && c.UnlockLevel == need.AnyOfUnlockLevel));
            var known = levels.TryGetValue(other.Id, out var level);
            levels[other.Id] = Math.Max(level, need.Level);
            if (!known)
            {
                Learn(other, from, levels);
            }
        }
    }
}
