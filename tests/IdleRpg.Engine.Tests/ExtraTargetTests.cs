using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>A skill that takes more targets around the one it aimed at.</summary>
public class ExtraTargetTests
{
    private static UnitStats Still() => Stats(hp: 1_000_000, atk: 1, range: 20, intervalMs: 1_000_000);

    private static EquippedSkill Grip(int extra) =>
        new(
            new SkillDef(
                "grip", "grip", SkillKind.Active, Array.Empty<SkillClassDef>(), 20, SkillCategory.Control,
                NoteType.Control, new[] { SkillTag.Spell }, 600_000, 0, false,
                new TargetingDef(20, new ShapeDef(ShapeType.Single), Affects.Enemies, false, UnitTag.Humanoid),
                new EffectDef[] { new StatusEffect(StatusId.Hold, 3000, 0, new ScaledValue(100000, 0)) })
            {
                Traits = extra > 0 ? new[] { new SkillTrait(SkillTrait.ExtraTargets, extra, 2) } : Array.Empty<SkillTrait>(),
            },
            1);

    private static UnitSpec Person(HexCell cell) =>
        Enemy(cell, Still()) with { Tags = new[] { UnitTag.Humanoid } };

    private static List<int> Held(BattleResult result) =>
        result.Events.OfType<StatusApplyEvent>().Where(s => s.T == 0).Select(s => s.TargetId).OrderBy(i => i).ToList();

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    public void Each_extra_takes_one_more(int extra, int held)
    {
        var hero = Player(At(3, 3), Still()) with { Skills = new[] { Grip(extra) } };
        var units = new[] { At(3, 4), At(2, 4), At(4, 4), At(3, 5) }.Select(Person).Prepend(hero).ToArray();

        Assert.Equal(held, Held(Run(units)).Count);
    }

    [Fact]
    public void Only_the_tagged_and_only_those_close_to_the_target_are_taken()
    {
        var hero = Player(At(3, 3), Still()) with { Skills = new[] { Grip(3) } };

        // Unit 2 is aimed at; 3 is no humanoid, 4 is three cells from it and 5 is beside it.
        var held = Held(Run(
            hero, Person(At(3, 4)), Enemy(At(2, 4), Still()), Person(At(3, 7)), Person(At(4, 4))));

        Assert.Equal(2, held.Count);
        Assert.DoesNotContain(3, held);
        Assert.DoesNotContain(4, held);
    }
}
