using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

/// <summary>The items the game ships with (task 31). Their numbers are drafts; only the shape is checked.</summary>
public class ItemContentTests
{
    private static readonly GameData Game = GameData.Load(TestPaths.GameData);

    [Fact]
    public void Every_item_rolls_and_is_worn_by_a_character_that_meets_it()
    {
        var rng = new Pcg32(1);
        Assert.NotEmpty(Game.Items.Items);
        foreach (var item in Game.Items.Items)
        {
            var slot = Game.Items.Slots.Single(s => s.Id == item.Slot);
            var piece = ItemRoller.Roll(Game.Items, item, rng, item.Id);
            var build = new CharacterBuild(
                "w", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
            {
                CharacterLevel = 100,
                // Exactly what the item asks for.
                Stats = new StatAllocation(
                    Need(item, StatId.Str), Need(item, StatId.Agi), Need(item, StatId.Vit),
                    Need(item, StatId.Int), Need(item, StatId.Dex), Need(item, StatId.Luk)),
                Equipment = new Dictionary<string, ItemInstance> { [slot.Key(0)] = piece },
            };

            var outfit = Wearing.Of(Game.Items, build, Game.Skills);
            var spec = new UnitFactory(
                    Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat,
                    new BaseStatCalculator(Game.ClassStats), Game.Companions, Game.Stats, Game.Weapons)
                .Create(build, At(3, 3), outfit.Effects);

            Assert.Empty(outfit.Problems);
            Assert.Contains(outfit.Effects.Sources, s => s.Id == "item:" + item.Id);
            Assert.True(spec.Stats.MaxHp > 0);
        }
    }

    private static int Need(ItemDef item, StatId stat) => item.Requires.TryGetValue(stat, out var need) ? need : 0;

    [Fact]
    public void Item_skills_belong_to_no_class()
    {
        Assert.NotEmpty(Game.ItemSkills);
        Assert.All(Game.ItemSkills, s => Assert.Empty(s.Classes));
        Assert.All(Game.ItemSkills, s => Assert.DoesNotContain(Game.Skills, k => k.Id == s.Id));
    }

    // The code knows kinds of effect, never a particular item.
    [Fact]
    public void No_item_set_or_item_skill_is_named_in_the_code()
    {
        var ids = Game.Items.Items.Select(i => i.Id)
            .Concat(Game.Items.Sets.Select(s => s.Id))
            .Concat(Game.ItemSkills.Select(s => s.Id))
            .ToList();
        var code = Directory.GetFiles(Path.Combine(TestPaths.Root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".js", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

        foreach (var file in code)
        {
            var text = File.ReadAllText(file);
            foreach (var id in ids)
            {
                Assert.False(
                    text.Contains($"\"{id}\"") || text.Contains($"'{id}'"), $"{Path.GetFileName(file)} names '{id}'");
            }
        }
    }
}
