using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Tests;

public class GameDataTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    [Fact]
    public void Real_data_loads_with_119_skills()
    {
        Assert.Equal(119, Data.Skills.Count);
        Assert.Equal(new[] { "grunt", "brute" }, Data.Enemies.Select(e => e.Id));
        Assert.Equal(5, Data.Stage.Presets.Count);
        Assert.Equal(5, Data.ClassStats.Classes.Count);
        Assert.Equal(new BoardConfig(7, 8, 4), Data.Combat.Board);
    }

    [Fact]
    public void Effects_are_parsed_into_their_types()
    {
        var burningHands = Data.Skills.Single(s => s.Id == "burning-hands");
        Assert.Equal(new ShapeDef(ShapeType.Cone, Depth: 2), burningHands.Targeting!.Shape);
        var damage = Assert.IsType<DamageEffect>(Assert.Single(burningHands.Effects));
        Assert.Equal((AtkType.M, new ScaledValue(10500, 3500), 1), (damage.Atk, damage.Value, damage.Hits));

        var secondWind = Data.Skills.Single(s => s.Id == "second-wind");
        Assert.Null(Assert.IsType<HealEffect>(secondWind.Effects[0]).Atk);

        var armor = Data.Skills.Single(s => s.Id == "heavy-armor");
        Assert.Null(Assert.IsType<ModifierEffect>(armor.Effects[0]).DurationMs);

        var slam = Data.Enemies.Single(e => e.Id == "brute").Skills.Single();
        Assert.True(slam.Targeting.LockCellAtCastStart);
        Assert.Equal(StatusId.Knockdown, Assert.IsType<StatusEffect>(slam.Effects[1]).Status);
    }

    [Fact]
    public void Loaded_collections_cannot_be_modified()
    {
        Assert.Throws<NotSupportedException>(() => ((IList<SkillDef>)Data.Skills).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<EffectDef>)Data.Skills[0].Effects).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<SkillClassDef>)Data.Skills[0].Classes).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<EnemyDef>)Data.Enemies).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<int>)Data.Stage.SpawnRows).Clear());
        Assert.Throws<NotSupportedException>(
            () => ((IDictionary<ClassId, ClassStats>)Data.ClassStats.Classes).Clear());
    }
}
