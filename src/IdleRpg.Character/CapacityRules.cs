using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>What one equipped skill or learned passive costs, after its discount.</summary>
public sealed record CapacityLine(string SkillId, int Rank, int Full, int DiscountBp, int Cost);

/// <summary>The pool of a build and what takes it up.</summary>
public sealed record CapacityUse(CapacityPool Sources, IReadOnlyList<CapacityLine> Lines)
{
    public int Pool => Sources.Total;

    public int Used => Lines.Sum(l => l.Cost);
}

/// <summary>Where the pool comes from (task 28).</summary>
public sealed record CapacityPool(int Base, int FromLevel, int FromInt, int FromPassives)
{
    public int Total => Base + FromLevel + FromInt + FromPassives;
}

/// <summary>What a build can carry (task 23): loadout skills and learned passives against the pool.</summary>
public static class CapacityRules
{
    public static CapacityPool Pool(CapacityConfig rules, IReadOnlyList<SkillDef> skills, CharacterBuild build) =>
        new CapacityPool(
            rules.Base,
            (int)Bp.Mul(build.CharacterLevel, rules.PerCharacterLevelBp),
            // Every point is summed before the one rounding down.
            (int)Bp.Mul(Math.Max(0, build.Stats.Int), rules.IntPoolBp),
            skills.Where(s => s.CapacityBonus != null && build.LevelOf(s.Id) > 0)
                .Sum(s => s.CapacityBonus!.At(build.LevelOf(s.Id))));

    /// <summary>The share taken off this skill's cost: passives and stats add up, then stop at the cap.</summary>
    public static int DiscountBp(
        CapacityConfig rules, IReadOnlyList<SkillDef> skills, CharacterBuild build, SkillDef skill)
    {
        long discount = 0;
        foreach (var passive in skills.Where(s => s.CapacityDiscountBp != null))
        {
            var level = build.LevelOf(passive.Id);
            var outside = !skill.Classes.Any(c => passive.Classes.Any(p => p.Class == c.Class));
            if (level > 0 && outside)
            {
                discount += passive.CapacityDiscountBp!.At(level);
            }
        }

        if (skill.Classes.Count > 0 && skill.Classes.Min(c => c.UnlockLevel) >= rules.StatDiscountFromUnlock
            && skill.Tags.Contains(SkillTag.Physical))
        {
            discount += (long)Math.Max(0, build.Stats.Str) * rules.StrDiscountBp;
        }

        return (int)Math.Min(discount, rules.DiscountCapBp);
    }

    public static CapacityLine Line(
        CapacityConfig rules, IReadOnlyList<SkillDef> skills, CharacterBuild build, SkillDef skill, int rank)
    {
        var full = skill.Capacity + (rank * skill.CapacityPerRank);
        var discount = DiscountBp(rules, skills, build, skill);
        // Rounded up: a discount never gives more than it says.
        var cost = (int)(((long)full * (Bp.One - discount) + Bp.One - 1) / Bp.One);
        return new CapacityLine(skill.Id, rank, full, discount, cost);
    }

    /// <summary>
    /// The loadout in order, then every learned passive. Entries the other rules refuse (unknown,
    /// unlearned, repeated, a rank not opened) are counted as far as they can be, or left out.
    /// </summary>
    public static CapacityUse Use(
        CapacityConfig rules, IReadOnlyList<SkillDef> skills, IReadOnlyList<int> awakeLevels, CharacterBuild build)
    {
        var lines = new List<CapacityLine>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in build.Loadout)
        {
            var skill = skills.FirstOrDefault(s => s.Id == entry.SkillId);
            var level = skill == null ? 0 : build.LevelOf(skill.Id);
            if (skill == null || skill.Kind != SkillKind.Active || level < 1 || !seen.Add(skill.Id))
            {
                continue;
            }

            var unlocked = Awakening.UnlockedRank(level, awakeLevels);
            var rank = Math.Max(0, Math.Min(entry.Rank ?? unlocked, unlocked));
            lines.Add(Line(rules, skills, build, skill, rank));
        }

        foreach (var passive in skills.Where(s => s.Kind == SkillKind.Passive && build.LevelOf(s.Id) > 0))
        {
            lines.Add(Line(rules, skills, build, passive, 0));
        }

        return new CapacityUse(Pool(rules, skills, build), lines);
    }
}
