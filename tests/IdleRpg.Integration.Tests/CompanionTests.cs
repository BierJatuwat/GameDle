using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;
using static IdleRpg.Tests.TierSetup;

namespace IdleRpg.Tests;

/// <summary>Task 17: the companion that comes along (docs/04).</summary>
public class CompanionTests
{
    private static readonly UnitFactory Factory = new(
        Game.Skills, Game.ClassStats, Game.ClassTiers, Game.Combat,
        new BaseStatCalculator(Game.ClassStats), Game.Companions);

    private static CharacterBuild Build(CompanionChoice? companion) =>
        new("owner", new[] { ClassId.Fighter }, Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
        {
            Companion = companion,
        };

    // A Fighter with 1000 hp and 100 attack, without the gauge.
    private static UnitSpec Owner(int hp = 1000) =>
        TierSetup.Hero(ClassId.Fighter, 1) with
        {
            Gauges = Array.Empty<EquippedGauge>(),
            Stats = TierSetup.Hero(ClassId.Fighter, 1).Stats with { MaxHp = hp, CritChanceBp = 0 },
        };

    private static UnitSpec Pet(string type, HexCell at, params string[] skills) =>
        Factory.CreateParty(Build(new CompanionChoice(type, skills)), At(3, 3))[1] with { StartCell = at };

    private static UnitSpec Delay(UnitSpec unit, int delayMs) =>
        unit with { Skills = unit.Skills.Select(s => s with { InitialCooldownMs = delayMs }).ToArray() };

    // Hits for 100 every time, never critting.
    private static UnitSpec Brawler(HexCell at, int intervalMs = 1000, int hp = Huge) =>
        Enemy(at, Stats(hp: hp, atk: 100, intervalMs: intervalMs, accuracyBp: 10000) with { CritChanceBp = 0 });

    private static List<DamageEvent> Hits(IReadOnlyList<BattleEvent> events, int attacker) =>
        events.OfType<DamageEvent>().Where(d => d.UnitId == attacker).ToList();

    private static HexCell Between =>
        Enumerable.Range(0, HexCell.DirectionCount).Select(At(3, 3).Neighbor).First(c => c.DistanceTo(Front()) == 1);

    [Theory]
    [InlineData("guardian", 800, 15)]
    [InlineData("helper", 400, 25)]
    public void A_companion_takes_its_hp_and_attack_from_the_owner(string type, int hp, int atk)
    {
        var events = Fight(Owner(), Pet(type, Between), Dummy(Front()));

        var spawn = events.OfType<SpawnEvent>().Single(s => s.UnitId == 2);
        Assert.Equal((type, hp, hp), (spawn.Name, spawn.Hp, spawn.MaxHp));
        // A basic attack is a share of the attack value.
        var owner = events.OfType<DamageEvent>().First(d => d.UnitId == 1).Amount;
        Assert.Equal(owner * atk / 100, events.OfType<DamageEvent>().First(d => d.UnitId == 2).Amount);
    }

    [Fact]
    public void The_fight_is_lost_when_the_owner_falls_though_the_companion_stands()
    {
        var result = BattleEngine.Run(Input(
            new[] { Owner(hp: 30), Pet("guardian", At(1, 3)), Brawler(Front()) }) with { Config = Exact });

        Assert.Equal(BattleOutcome.Defeat, result.Outcome);
        Assert.Equal(EndReason.Elimination, result.Reason);
        Assert.Equal(0, result.Stats[0].HpLeft);
        Assert.True(result.Stats[1].HpLeft > 0);
    }

    [Fact]
    public void Roar_turns_an_enemy_onto_the_companion()
    {
        // Adjacent to both and the owner is the weaker, so the enemy takes the owner until told otherwise.
        var enemy = Enemy(Front(), Stats(hp: Huge, atk: 10, intervalMs: 1000, accuracyBp: 10000));
        var pet = Delay(Pet("guardian", Between, "roar"), 3000);

        var events = Fight(Owner() with { StartHp = 500 }, pet, enemy);

        var cast = events.OfType<CastEvent>().First(c => c.SkillId == "roar").T;
        Assert.All(Hits(events, 3).Where(h => h.T < cast), h => Assert.Equal(1, h.TargetId));
        Assert.Contains(Hits(events, 3), h => h.T < cast);
        var after = Hits(events, 3).Where(h => h.T > cast && h.T <= cast + 2000).ToList();
        Assert.NotEmpty(after);
        Assert.All(after, h => Assert.Equal(2, h.TargetId));
    }

    [Fact]
    public void Take_the_Hit_splits_30_percent_off_and_never_passes_it_back()
    {
        var events = Fight(Owner(), Pet("guardian", At(2, 3), "take-hit"), Brawler(Front()));

        var whole = Hits(events, 3)[0].Amount + Hits(events, 3)[1].Amount;
        var first = Hits(events, 3).Where(h => h.T == Hits(events, 3)[0].T).ToList();
        Assert.Equal(new[] { 2, 1 }, first.Select(h => h.TargetId));
        var total = first.Sum(h => h.Amount);
        Assert.Equal(total * 30 / 100, first[0].Amount);
        Assert.Equal(total - total * 30 / 100, first[1].Amount);
        Assert.True(whole > 0);

        // The guard lasts 4 seconds; after that the owner takes it all again.
        var cast = events.OfType<CastEvent>().First(c => c.SkillId == "take-hit").T;
        var later = Hits(events, 3).Where(h => h.T >= cast + 4000 && h.T < cast + 16000).ToList();
        Assert.NotEmpty(later);
        Assert.All(later, h => Assert.Equal((1, total), (h.TargetId, h.Amount)));
    }

    [Fact]
    public void Damage_on_the_guard_itself_is_not_shared_with_the_owner()
    {
        var pet = Pet("guardian", At(2, 3), "take-hit");
        // Only the companion is in reach.
        var events = Fight(Owner(), pet, Brawler(At(3, 3).Offset(3, 2), intervalMs: 1000));

        Assert.All(Hits(events, 3).Take(3), h => Assert.Equal(2, h.TargetId));
    }

    [Fact]
    public void A_fallen_companion_comes_back_beside_its_owner_after_15_seconds()
    {
        var events = Fight(
            Owner(hp: 50), Pet("guardian", Front()), Brawler(Front(2), intervalMs: 1_000_000));

        var death = events.OfType<DeathEvent>().Single(d => d.UnitId == 2);
        var back = events.OfType<SpawnEvent>().Where(s => s.UnitId == 2).ElementAt(1);
        Assert.Equal(death.T + 15_000, back.T);
        Assert.Equal((40, 40), (back.Hp, back.MaxHp));
        Assert.Equal(1, back.Cell.DistanceTo(At(3, 3)));
    }

    [Fact]
    public void Curl_Up_takes_40_percent_off()
    {
        var events = Fight(Owner(), Delay(Pet("guardian", Front(), "curl-up"), 2000), Brawler(Front(2)));

        var cast = events.OfType<CastEvent>().First(c => c.SkillId == "curl-up").T;
        var before = Hits(events, 3).First(h => h.TargetId == 2 && h.T < cast).Amount;
        var during = Hits(events, 3).First(h => h.TargetId == 2 && h.T > cast && h.T < cast + 3000).Amount;
        Assert.Equal(before * 60 / 100, during);
    }

    [Fact]
    public void Guard_Master_jumps_in_front_of_an_enemy_at_the_owners_side()
    {
        var events = Fight(Owner(), Pet("guardian", At(1, 0), "guard-master"), Brawler(Front()));

        var jump = events.OfType<JumpEvent>().First(j => j.UnitId == 2);
        Assert.Equal(1, jump.To.DistanceTo(Front()));
        Assert.Equal(2, Hits(events, 3).First(h => h.T > jump.T).TargetId);
    }

    [Fact]
    public void Lick_Wounds_heals_the_owner_for_a_tenth()
    {
        var events = Fight(Owner() with { StartHp = 200 }, Pet("helper", At(2, 3), "lick-wounds"), Dummy(Front()));

        var heal = events.OfType<HealEvent>().First(h => h.UnitId == 2);
        Assert.Equal((1, 100), (heal.TargetId, heal.Amount));
    }

    [Theory]
    [InlineData(6000, 4500)]
    [InlineData(1000, 1000)]
    public void Gather_Mana_takes_a_second_and_a_half_off_the_owners_cooldowns(int cooldownMs, int soonest)
    {
        var strike = TierSetup.Stand("jab", ClassId.Fighter, cooldownMs: cooldownMs, range: 1);
        var owner = Owner() with { Skills = new[] { new EquippedSkill(strike, 1) } };

        int Second(UnitSpec pet) => Fight(owner, pet, Dummy(Front()))
            .OfType<CastEvent>().Where(c => c.UnitId == 1).ElementAt(1).T;

        var alone = Second(Pet("helper", At(2, 3)));
        var quickened = Second(Pet("helper", At(2, 3), "gather-mana"));

        Assert.Equal(cooldownMs, alone);
        Assert.InRange(quickened, 1, soonest);
    }

    [Fact]
    public void Cheer_makes_the_owner_attack_faster()
    {
        var quiet = Fight(Owner(), Pet("helper", At(2, 3)), Dummy(Front()));
        var cheered = Fight(Owner(), Pet("helper", At(2, 3), "cheer"), Dummy(Front()));

        static int FourthAttack(IReadOnlyList<BattleEvent> e) =>
            e.OfType<BasicAttackEvent>().Where(a => a.UnitId == 1).ElementAt(3).T;

        Assert.True(FourthAttack(cheered) < FourthAttack(quiet));
    }

    [Fact]
    public void Shake_Fur_takes_a_status_off_the_owner()
    {
        var curse = Stand(
            "curse", ClassId.Fighter, effects: new StatusEffect(StatusId.Slow, 20_000, 3000, new ScaledValue(10000, 0)));
        var enemy = Dummy(Front()) with { Skills = new[] { new EquippedSkill(curse, 1) } };

        var events = Fight(Owner(), Delay(Pet("helper", At(2, 3), "shake-fur"), 1000), enemy);

        var expire = events.OfType<StatusExpireEvent>().First(s => s.UnitId == 1 && s.Status == StatusId.Slow);
        Assert.Equal(events.OfType<CastEvent>().First(c => c.SkillId == "shake-fur").T, expire.T);
    }

    [Fact]
    public void A_helper_walks_back_to_its_owner()
    {
        var events = Fight(Owner(), Pet("helper", At(0, 0)), Dummy(Front()));

        var last = events.OfType<MoveEvent>().Last(m => m.UnitId == 2);
        Assert.Equal(1, last.To.DistanceTo(At(3, 3)));
    }

    [Fact]
    public void A_heal_aimed_at_one_ally_is_not_spent_on_the_companion()
    {
        var mend = Stand(
            "mend", ClassId.Cleric, category: SkillCategory.Heal, affects: Affects.Allies,
            effects: new HealEffect(AtkType.M, new ScaledValue(10000, 0)));
        var owner = TierSetup.Hero(ClassId.Cleric, 1, skills: new[] { mend });
        var pet = Pet("guardian", At(2, 3)) with { StartHp = 10 };

        var events = Fight(owner, pet, Dummy(Front()));

        Assert.DoesNotContain(events.OfType<HealEvent>(), h => h.SourceId == "mend" && h.TargetId == 2);
    }

    [Fact]
    public void Twin_Soul_shares_with_the_companion()
    {
        var owner = TierSetup.Hero(ClassId.Sorcerer, 3) with
        {
            Skills = new[] { new EquippedSkill(Game.Skills.Single(s => s.Id == "shield"), 1) },
        };

        var events = Fight(owner, Pet("guardian", At(2, 3)), Dummy(Front()));

        Assert.Contains(events.OfType<ShieldGainEvent>(), s => s.TargetId == 2 && s.SourceId == "shield");
    }

    [Fact]
    public void Companion_skills_come_in_the_order_chosen_and_the_cell_has_a_default()
    {
        var party = Factory.CreateParty(Build(new CompanionChoice("guardian", new[] { "curl-up", "roar" })), At(3, 2));

        Assert.Equal(new[] { "curl-up", "roar" }, party[1].Skills.Select(s => s.Def.Id));
        Assert.Equal(At(3, 2).Neighbor(1), party[1].StartCell);
        Assert.Contains(UnitTag.Companion, party[1].Tags);
        Assert.Single(Factory.CreateParty(Build(null), At(3, 2)));
    }

    [Theory]
    [InlineData("dragon", "roar", 0, BuildErrorCodes.UnknownCompanion)]
    [InlineData("guardian", "cheer", 0, BuildErrorCodes.UnknownCompanionSkill)]
    [InlineData("guardian", "roar,roar", 0, BuildErrorCodes.DuplicateSkill)]
    [InlineData("guardian", "roar,curl-up,take-hit", 0, BuildErrorCodes.TooManyCompanionSkills)]
    [InlineData("guardian", "roar", 6, BuildErrorCodes.CompanionCellInvalid)]
    public void The_validator_checks_the_companion(string type, string skills, int row, string code)
    {
        var validator = new BuildValidator(Game.Skills, Game.ClassTiers, Game.Combat, Game.Companions);

        var errors = validator.Validate(Build(new CompanionChoice(type, skills.Split(','), At(1, row))));

        Assert.Contains(errors, e => e.Code == code);
    }

    [Fact]
    public void A_companion_survives_a_round_trip_through_json()
    {
        var build = Build(new CompanionChoice("helper", new[] { "cheer", "shake-fur" }, At(2, 1)));

        var back = BuildJson.Read(BuildJson.Write(build)).Companion!;

        Assert.Equal(("helper", At(2, 1)), (back.Type, back.StartCell!.Value));
        Assert.Equal(new[] { "cheer", "shake-fur" }, back.Skills);
    }

    [Fact]
    public void The_data_has_three_lines_of_four_skills()
    {
        Assert.Equal(new[] { "guardian", "helper", "striker" }, Game.Companions.Types.Select(t => t.Id));
        Assert.All(Game.Companions.Types, t => Assert.Equal(4, t.Skills.Count));
        Assert.Equal((2, 15_000), (Game.Companions.MaxSkills, Game.Companions.ReturnMs));
    }
}
