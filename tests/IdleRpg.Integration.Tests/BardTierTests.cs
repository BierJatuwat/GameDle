using IdleRpg.Core;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

public class BardTierTests
{
    private static readonly ClassId Bard = ClassId.Bard;
    private static readonly ClassId Fighter = ClassId.Fighter;

    private static SkillDef Song(string id, NoteType note = NoteType.Attack, ClassId? classId = null,
        int cooldownMs = 1000) =>
        Stand(id, classId ?? Bard, note, cooldownMs: cooldownMs, effects: Damage());

    private static SkillDef[] FourSkills(params NoteType[] notes) =>
        notes.Select((n, i) => Song("s" + i, n, cooldownMs: 60_000)).ToArray();

    private static List<ModifierApplyEvent> Modifiers(IReadOnlyList<BattleEvent> events, string source) =>
        events.OfType<ModifierApplyEvent>().Where(m => m.SourceId == source).ToList();

    private static List<GaugeChangeEvent> Charges(IReadOnlyList<BattleEvent> events) =>
        events.OfType<GaugeChangeEvent>().Where(g => g.GaugeId == "charges").ToList();

    [Theory]
    [InlineData(1, 1100, 600)]
    [InlineData(5, 3500, 2000)]
    public void Inspire_goes_to_whoever_is_about_to_use_a_big_skill(int tier, int damage, int accuracy)
    {
        var big = Song("big", cooldownMs: 12_000);

        var events = Fight(Hero(Bard, tier, skills: new[] { big }), Dummy(Front()));

        var given = Modifiers(events, "inspire").Where(m => m.T == 0).ToList();
        Assert.Equal(new[] { damage, accuracy }, given.Select(m => m.ValueBp));
        Assert.All(given, m => Assert.Equal(4000, m.DurationMs));
    }

    [Theory]
    [InlineData(2, 1800, 900)]
    [InlineData(5, 4000, 2000)]
    public void Cutting_Words_weakens_a_big_cast(int tier, int damage, int accuracy)
    {
        var events = Fight(Hero(Bard, tier, new[] { "lore" }), BigCaster(Front()));

        var cut = Modifiers(events, "lore");
        Assert.Equal(new[] { -damage, -accuracy }, cut.Select(m => m.ValueBp));
        Assert.All(cut, m => Assert.Equal((2, 3000), (m.TargetId, m.DurationMs)));
    }

    [Fact]
    public void Cutting_Words_from_two_bards_does_not_stack_or_repeat_within_6_seconds()
    {
        // Two skills swapped back and forth give a steady supply of charges.
        var skills = new[] { Song("a", cooldownMs: 1000), Song("b", cooldownMs: 1500) };
        var first = Hero(Bard, 5, new[] { "lore" }, skills);
        var second = Hero(Bard, 5, new[] { "lore" }, skills, at: At(2, 3));

        var events = Fight(first, second, BigCaster(Front(), castMs: 110_000));

        var times = events.OfType<ModifierApplyEvent>()
            .Where(m => m.SourceId == "lore" && m.Stat == "damageDealtBp").Select(m => m.T).ToList();
        Assert.True(times.Count >= 2);
        Assert.All(times.Zip(times.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 6000));
    }

    [Theory]
    [InlineData(2, 68)]
    [InlineData(5, 150)]
    public void Rally_shields_someone_near_death(int tier, int amount)
    {
        var hero = Hero(Bard, tier, new[] { "valor" }) with { StartHp = 200 };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal(amount, events.OfType<ShieldGainEvent>().First(s => s.SourceId == "valor").Amount);
    }

    [Theory]
    [InlineData(2, 1400, 700)]
    [InlineData(5, 3000, 1500)]
    public void Bravado_speeds_attacks_and_evasion_in_melee(int tier, int speed, int evasion)
    {
        var events = Fight(Hero(Bard, tier, new[] { "swords" }), Dummy(Front()));

        var given = Modifiers(events, "swords").Where(m => m.T == 0).ToList();
        Assert.Equal(new[] { speed, evasion }, given.Select(m => m.ValueBp));
        var attacks = events.OfType<BasicAttackEvent>().Where(a => a.UnitId == 1).Select(a => a.T).Take(2).ToList();
        var usual = Hero(Bard, tier).Stats.AttackIntervalMs;
        Assert.True(attacks[1] - attacks[0] < usual);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 2)]
    [InlineData(4, 3)]
    [InlineData(5, 3)]
    public void Charges_held_and_the_one_at_the_start(int tier, int max)
    {
        var events = Fight(Hero(Bard, tier), Dummy(Front()));

        var first = Charges(events)[0];
        Assert.Equal((0, 1, max), (first.T, first.Value, first.Max));
    }

    [Theory]
    [InlineData(1, 660)] // 1100 x 60%
    [InlineData(2, 825)]
    [InlineData(3, 990)]
    [InlineData(4, 1100)]
    public void A_charge_is_stronger_with_more_kinds_of_note(int kinds, int damage)
    {
        var all = new[] { NoteType.Attack, NoteType.Heal, NoteType.Control, NoteType.Buff };
        var skills = FourSkills(Enumerable.Range(0, 4).Select(i => all[i % kinds]).ToArray());
        var big = Song("big", cooldownMs: 12_000);
        // The starting charge goes on the first big skill; the next one is made of the four notes.
        var later = big with { Id = "later", Name = "later" };
        var hero = Hero(Bard, 1, skills: skills.Append(big).Append(later).ToArray());
        hero = hero with
        {
            Skills = hero.Skills.Select(s => s.Def.Id == "later" ? s with { InitialCooldownMs = 20_000 } : s)
                .ToList(),
        };

        var events = Fight(hero, Dummy(Front()));

        var given = Modifiers(events, "inspire").Where(m => m.Stat == "damageDealtBp").ToList();
        Assert.Equal(1100, given[0].ValueBp);
        Assert.Equal(damage, given[1].ValueBp);
        Assert.Equal(
            kinds == 4, events.OfType<HealEvent>().Any(h => h.SourceId == "inspiration"));
    }

    [Theory]
    [InlineData(4, 1)]
    [InlineData(5, 2)]
    public void At_tier_5_one_charge_reaches_two(int tier, int targets)
    {
        var big = Song("big", cooldownMs: 12_000);
        var friend = Player(At(2, 3), Stats(hp: Huge, atk: 1)) with
        {
            Skills = new[] { new EquippedSkill(big, 1) },
        };

        var events = Fight(Hero(Bard, tier, skills: new[] { big }), friend, Dummy(Front()));

        var reached = Modifiers(events, "inspire").Where(m => m.T == 0).Select(m => m.TargetId).Distinct();
        Assert.Equal(targets, reached.Count());
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 300)]
    [InlineData(5, 300)]
    public void A_pure_Bard_gets_Harmony_from_tier_3(int tier, int bonus)
    {
        var events = Fight(
            Hero(Bard, tier, skills: new[] { Song("a", cooldownMs: 11_000) }, at: At(3, 3)), Dummy(Front()));

        // Battle song +15%, plus Harmony for the one skill; Inspire needs a big skill and stays unused.
        var hit = events.OfType<DamageEvent>().First(d => d.SourceId == "a");
        Assert.Equal((100 * (11500 + bonus) + 5000) / 10000, hit.Amount);
    }

    [Fact]
    public void A_skill_of_another_class_counts_twice_for_Harmony()
    {
        var history = new[] { Bard, Bard, Bard, Bard, Bard, Fighter };
        var own = Song("own", cooldownMs: 11_000);
        var other = Song("other", classId: Fighter, cooldownMs: 11_000);

        var events = Fight(Hero(history, skills: new[] { own, other }), Dummy(Front()));

        var hits = events.OfType<DamageEvent>().Where(d => d.SourceId is "own" or "other").Take(2).ToList();
        Assert.Equal(new[] { 118, 124 }, hits.Select(d => d.Amount)); // +3%, then +9%
    }

    [Fact]
    public void Songs_follow_their_conditions_and_change_at_most_every_4_seconds()
    {
        // Hurt at first, healed at once: the healing song has to last its 4 seconds.
        var mend = Stand(
            "mend", Bard, NoteType.Heal, SkillCategory.Heal, cooldownMs: 60_000, affects: Affects.Self,
            effects: new HealEffect(AtkType.M, new ScaledValue(100_000, 0)));
        var hero = Hero(Bard, 1, skills: new[] { mend }) with { StartHp = 100 };

        var events = Fight(hero, Dummy(Front()));

        var songs = events.OfType<GaugeUseEvent>().Where(g => g.GaugeId == "song").Take(2).ToList();
        Assert.Equal(new[] { (0, "songHeal"), (4000, "songBattle") }, songs.Select(s => (s.T, s.UseId)));
    }

    [Fact]
    public void A_dangerous_enemy_without_a_status_calls_for_the_charming_song()
    {
        var boss = Dummy(Front()) with { Tags = new[] { UnitTag.Boss } };

        var events = Fight(Hero(Bard, 1), boss);

        Assert.Equal("songCharm", events.OfType<GaugeUseEvent>().First(g => g.GaugeId == "song").UseId);
    }

    [Fact]
    public void A_players_own_song_condition_replaces_the_usual_one()
    {
        var hero = Hero(Bard, 1);
        hero = hero with
        {
            Gauges = hero.Gauges.Select(g => g with
            {
                SongConditions = new Dictionary<string, SkillConditions>
                {
                    ["songHeal"] = new() { SelfHpBelowBp = 10_001 },
                },
            }).ToList(),
        };

        var events = Fight(hero, Dummy(Front()));

        Assert.Equal("songHeal", events.OfType<GaugeUseEvent>().First(g => g.GaugeId == "song").UseId);
    }
}
