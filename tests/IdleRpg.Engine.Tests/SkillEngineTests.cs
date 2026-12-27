using IdleRpg.Core;
using IdleRpg.Data;
using static IdleRpg.Tests.BattleSetup;

namespace IdleRpg.Tests;

public class SkillEngineTests
{
    private static readonly GameData Data = GameData.Load(TestPaths.Data);

    // No variance and certain hits, so damage numbers are exact.
    private static readonly CombatConfig Exact = Config with
    {
        VarianceMinBp = 10000, VarianceMaxBp = 10000, HitMaxBp = 10000,
    };

    private static SkillDef Skill(string id) => Data.Skills.Single(s => s.Id == id);

    private static UnitStats Caster(int atk = 100, int mp = 100, int regenBp = 0, int hp = 1000) =>
        Stats(hp: hp, atk: atk, range: 4, accuracyBp: 10000) with
        {
            CritChanceBp = 0, MaxMp = mp, MpRegenBpPerSec = regenBp,
        };

    // Sturdy, harmless and unable to move: it reaches everywhere and attacks once.
    private static UnitSpec Dummy(HexCell cell, int hp = 100000) =>
        Enemy(cell, Stats(hp: hp, atk: 1, range: 20, intervalMs: 1_000_000));

    private static UnitSpec Hero(HexCell cell, UnitStats stats, params EquippedSkill[] skills) =>
        Player(cell, stats) with { Skills = skills };

    private static EquippedSkill Equip(string id, int level = 1, SkillConditions? conditions = null) =>
        new(Skill(id), level, conditions);

    private static SkillDef Custom(
        string id, IReadOnlyList<EffectDef> effects, SkillCategory category = SkillCategory.SingleDamage,
        int range = 4, Affects affects = Affects.Enemies, int castMs = 0, int cooldownMs = 4000,
        int mpCost = 0, bool isBig = false) =>
        new(id, id, SkillKind.Active, Array.Empty<SkillClassDef>(), 20, category, NoteType.Attack,
            new[] { SkillTag.Spell }, cooldownMs, mpCost, castMs, isBig,
            new TargetingDef(range, new ShapeDef(ShapeType.Single), affects, false), effects);

    private static EffectDef Hit(int bp = 10000) =>
        new DamageEffect(AtkType.P, new ScaledValue(bp, 0), 1, 0, false, null, false);

    private static BattleResult Run(params UnitSpec[] units) => Run(Input(units) with { Config = Exact });

    private static BattleResult Run(BattleInput input) => BattleEngine.Run(input);

    private static List<CastEvent> Casts(BattleResult result, int unit = 1) =>
        result.Events.OfType<CastEvent>().Where(c => c.UnitId == unit).ToList();

    [Fact]
    public void Burning_Hands_level_5_does_245_to_each_target()
    {
        var at = At(3, 3);
        var result = Run(
            Hero(at, Caster(), Equip("burning-hands", 5)),
            Dummy(at.Neighbor(1)), Dummy(at.Offset(1, 2)));

        var hits = result.Events.OfType<DamageEvent>()
            .Where(d => d.T == 0 && d.SourceId == "burning-hands").ToList();
        Assert.Equal(new[] { 2, 3 }, hits.Select(h => h.TargetId));
        Assert.All(hits, h => Assert.Equal(245, h.Amount));
    }

    [Fact]
    public void Magic_Missile_level_5_fires_7_missiles_for_315_without_missing()
    {
        // Heavy evasion would make anything that rolls to hit miss almost always.
        var target = Dummy(At(3, 6));
        target = target with { Stats = target.Stats with { EvasionBp = 100000 } };
        var result = Run(Hero(At(3, 2), Caster(), Equip("magic-missile", 5)), target);

        var first = result.Events.Where(e => e.T == 0).ToList();
        var missiles = first.OfType<DamageEvent>().Where(d => d.SourceId == "magic-missile").ToList();
        Assert.Equal(7, missiles.Count);
        Assert.Equal(315, missiles.Sum(m => m.Amount));
        Assert.DoesNotContain(result.Events.OfType<MissEvent>(), m => m.SourceId == "magic-missile");
    }

    [Fact]
    public void Area_skill_is_held_back_for_one_target_while_other_enemies_remain()
    {
        var at = At(3, 3);
        var result = Run(
            Hero(at, Caster(), Equip("burning-hands")),
            Dummy(at.Neighbor(1)), Dummy(At(0, 7)));

        Assert.DoesNotContain(Casts(result), c => c.T < 1000);
    }

    [Fact]
    public void Area_skill_is_used_on_the_last_enemy()
    {
        var at = At(3, 3);

        var result = Run(Hero(at, Caster(), Equip("burning-hands")), Dummy(at.Neighbor(1)));

        Assert.Equal(0, Casts(result)[0].T);
    }

    [Fact]
    public void Unaffordable_or_cooling_skills_fall_through_to_the_next_one()
    {
        var expensive = new EquippedSkill(Custom("expensive", new[] { Hit() }, mpCost: 50), 1);
        var first = new EquippedSkill(Custom("first", new[] { Hit() }, mpCost: 5), 1);
        var second = new EquippedSkill(Custom("second", new[] { Hit() }), 1);

        var result = Run(Hero(At(3, 3), Caster(mp: 20), expensive, first, second), Dummy(At(3, 4)));

        var casts = Casts(result);
        Assert.Equal(("first", 0, 15), (casts[0].SkillId, casts[0].T, casts[0].Mp));
        // "first" is cooling down, so after the 500 ms action lock "second" is next.
        Assert.Equal(("second", 500), (casts[1].SkillId, casts[1].T));
        Assert.DoesNotContain(casts, c => c.SkillId == "expensive");
    }

    [Fact]
    public void Initial_cooldown_delays_the_first_use()
    {
        var skill = new EquippedSkill(Custom("late", new[] { Hit() }), 1, InitialCooldownMs: 2000);

        var result = Run(Hero(At(3, 3), Caster(), skill), Dummy(At(3, 4)));

        Assert.Equal(2000, Casts(result)[0].T);
    }

    [Fact]
    public void Mp_regenerates_once_a_second_keeping_fractions()
    {
        // 1% of 60 MP per second is 0.6, so 5 MP takes 9 seconds to come back.
        var skill = new EquippedSkill(Custom("bolt", new[] { Hit() }, mpCost: 5, cooldownMs: 100), 1);
        var stats = Caster(mp: 60, regenBp: 100);
        var hero = Hero(At(3, 3), stats, skill) with { StartMp = 5 };

        var casts = Casts(Run(hero, Dummy(At(3, 4))));

        Assert.Equal(new[] { 0, 9000 }, casts.Take(2).Select(c => c.T));
    }

    [Fact]
    public void Cast_time_delays_the_effect_and_is_followed_by_an_action_lock()
    {
        var slow = new EquippedSkill(Custom("slow", new[] { Hit() }, castMs: 1000), 1);
        var fast = new EquippedSkill(Custom("fast", new[] { Hit() }), 1);

        var result = Run(Hero(At(3, 3), Caster(), slow, fast), Dummy(At(3, 4)));

        var start = Assert.IsType<CastStartEvent>(result.Events.First(e => e is CastStartEvent));
        Assert.Equal((0, 1000, 2), (start.T, start.CastMs, start.TargetId));
        var casts = Casts(result);
        Assert.Equal(("slow", 1000), (casts[0].SkillId, casts[0].T));
        Assert.Equal(("fast", 1500), (casts[1].SkillId, casts[1].T));
    }

    [Fact]
    public void Big_player_skills_take_600_ms_to_cast()
    {
        var big = new EquippedSkill(Custom("big", new[] { Hit() }, isBig: true), 1);

        var result = Run(Hero(At(3, 3), Caster(), big), Dummy(At(3, 4)));

        Assert.Equal(600, Casts(result)[0].T);
    }

    /// <summary>Stands in for the stun statuses until they exist.</summary>
    private sealed class InterruptHandler : IEffectHandler
    {
        public bool PerCast(EffectDef effect) => false;

        public bool CanUse(EffectContext context, EffectDef effect) => true;

        public void Apply(EffectContext context, EffectDef effect) => context.Interrupt();
    }

    [Fact]
    public void Interrupted_cast_keeps_the_mp_spent_and_halves_the_remaining_cooldown()
    {
        var registry = EffectRegistry.CreateDefault();
        registry.RegisterCustom("interrupt", new InterruptHandler());
        var kick = Custom("kick", new EffectDef[] { new CustomEffect("interrupt", new Dictionary<string, string>()) });
        var channel = Custom("channel", new[] { Hit() }, castMs: 1000, cooldownMs: 4000, mpCost: 10);
        var enemy = Dummy(At(3, 4)) with
        {
            Skills = new[] { new EquippedSkill(kick, 1, InitialCooldownMs: 500) },
        };

        var result = Run(Input(new[] { Hero(At(3, 3), Caster(mp: 30), new EquippedSkill(channel, 1)), enemy })
            with { Config = Exact, Effects = registry });

        var interrupted = result.Events.OfType<CastInterruptedEvent>().First();
        Assert.Equal((500, 1, CastInterruptReason.Interrupted), (interrupted.T, interrupted.UnitId, interrupted.Reason));
        // 3500 ms were left at t=500, so the skill is ready again at 500 + 1750.
        var starts = result.Events.OfType<CastStartEvent>().Where(s => s.UnitId == 1).ToList();
        Assert.Equal(new[] { 0, 2300 }, starts.Take(2).Select(s => s.T));
        Assert.Equal(10, Casts(result)[0].Mp);
    }

    [Fact]
    public void Target_dying_during_a_cast_moves_it_to_another_target()
    {
        var slow = new EquippedSkill(Custom("slow", new[] { Hit() }, castMs: 1000), 1);
        // The ally's attack finishes off the 1 hp enemy while the cast is running.
        var result = Run(
            Hero(At(3, 3), Caster(), slow),
            Player(At(2, 3), Stats(hp: 1000, atk: 100, range: 20, accuracyBp: 20000)),
            Dummy(At(3, 4), hp: 100000),
            Dummy(At(3, 5), hp: 1));

        var cast = Casts(result)[0];
        Assert.Equal((1000, 3), (cast.T, cast.TargetId));
    }

    [Fact]
    public void Cast_with_no_target_left_is_cancelled_and_refunded()
    {
        var slow = new EquippedSkill(Custom("slow", new[] { Hit() }, range: 1, castMs: 1000, mpCost: 10), 1);
        var ally = Player(At(2, 3), Stats(hp: 1000, atk: 100, range: 20, accuracyBp: 20000));

        var result = Run(Input(
            new[] { Hero(At(3, 3), Caster(mp: 30), slow), ally, Dummy(At(3, 4), hp: 1), Dummy(At(3, 7)) })
            with { Config = Exact });

        var interrupted = result.Events.OfType<CastInterruptedEvent>().First();
        Assert.Equal((1000, CastInterruptReason.NoTarget), (interrupted.T, interrupted.Reason));
        Assert.All(Casts(result), c => Assert.Equal(20, c.Mp));
    }

    [Fact]
    public void Shield_takes_damage_before_hp_soonest_expiry_first()
    {
        var longer = Custom(
            "long", new EffectDef[] { new ShieldEffect(AtkType.P, new ScaledValue(3000, 0), 8000) },
            SkillCategory.Defense, 0, Affects.Self, cooldownMs: 60000);
        var shorter = Custom(
            "short", new EffectDef[] { new ShieldEffect(AtkType.P, new ScaledValue(2000, 0), 4000) },
            SkillCategory.Defense, 0, Affects.Self, cooldownMs: 60000);
        // The striker's basic attack uses M atk 0, so it only ever does 1 damage.
        var striker = Enemy(At(3, 4), Stats(hp: 100000, atk: 60, range: 20, intervalMs: 1_000_000, accuracyBp: 20000)
            with { MAtk = 0 }) with
        {
            BasicAttackAtk = AtkType.M,
            Skills = new[] { new EquippedSkill(Custom("poke", new[] { Hit() }, range: 20), 1, InitialCooldownMs: 1000) },
        };

        // Shields: 30 (8 s, put up first, 1 used at once) and 20 (4 s). The poke at 1000 ms does 60.
        var result = Run(Hero(At(3, 1), Caster(), new(longer, 1), new(shorter, 1)), striker);

        var poke = result.Events.OfType<DamageEvent>().Single(d => d.SourceId == "poke" && d.T == 1000);
        Assert.Equal((60, 49, 989), (poke.Amount, poke.Absorbed, poke.HpLeft));
        var broken = result.Events.OfType<ShieldBreakEvent>().Where(b => b.T == 1000).ToList();
        Assert.Equal(new[] { "short", "long" }, broken.Select(b => b.SourceId));
        Assert.All(broken, b => Assert.False(b.Expired));
    }

    [Fact]
    public void Shield_expires_and_is_not_recast_while_active()
    {
        var result = Run(Hero(At(3, 3), Caster(), Equip("shield")), Dummy(At(3, 4)));

        var gain = result.Events.OfType<ShieldGainEvent>().First();
        Assert.Equal((0, 80, 4000), (gain.T, gain.Amount, gain.DurationMs));
        Assert.Equal(new[] { 0, 8000 }, Casts(result).Take(2).Select(c => c.T));
    }

    [Fact]
    public void Second_Wind_heals_a_share_of_max_hp_only_when_hurt()
    {
        var hurt = Hero(At(3, 3), Caster(), Equip("second-wind")) with { StartHp = 500 };
        var fine = Hero(At(3, 3), Caster(), Equip("second-wind")) with { StartHp = 700 };

        var heal = Run(hurt, Dummy(At(3, 4))).Events.OfType<HealEvent>().First();

        Assert.Equal((150, 650), (heal.Amount, heal.Hp));
        Assert.DoesNotContain(Run(fine, Dummy(At(3, 4))).Events, e => e is HealEvent);
    }

    [Fact]
    public void Single_target_damage_picks_the_highest_current_hp()
    {
        var skill = new EquippedSkill(Custom("bolt", new[] { Hit() }), 1);

        var result = Run(Hero(At(3, 2), Caster(), skill), Dummy(At(3, 4), hp: 500), Dummy(At(3, 5), hp: 900));

        Assert.Equal(3, Casts(result)[0].TargetId);
    }

    [Theory]
    [InlineData(299, true)]
    [InlineData(300, false)]
    public void Finisher_waits_for_a_weak_target(int hp, bool used)
    {
        var skill = new EquippedSkill(Custom("finish", new[] { Hit(100) }, SkillCategory.Finisher), 1);

        var result = Run(Hero(At(3, 3), Caster(), skill), Dummy(At(3, 4), hp: 1000) with { StartHp = hp });

        Assert.Equal(used, Casts(result).Any(c => c.T == 0));
    }

    [Fact]
    public void Custom_conditions_replace_the_category_default_and_all_must_hold()
    {
        var area = Equip("burning-hands", conditions: new SkillConditions { MinTargets = 1, SelfHpBelowBp = 5000 });
        var at = At(3, 3);
        var units = new[] { Hero(at, Caster(), area), Dummy(at.Neighbor(1)), Dummy(At(0, 7)) };

        Assert.DoesNotContain(Run(units).Events.OfType<CastEvent>(), c => c.T == 0);

        units[0] = units[0] with { StartHp = 400 };
        Assert.Equal(0, Casts(Run(units))[0].T);
    }

    [Theory]
    [InlineData(nameof(SkillConditions.BossOnly), false)]
    [InlineData(nameof(SkillConditions.TargetHasStatus), false)]
    [InlineData(nameof(SkillConditions.TargetLacksStatus), true)]
    [InlineData(nameof(SkillConditions.EnemyCastingBig), false)]
    [InlineData(nameof(SkillConditions.TargetHpBelowBp), false)]
    [InlineData(nameof(SkillConditions.AllyHpBelowBp), false)]
    [InlineData(nameof(SkillConditions.MpAboveBp), true)]
    [InlineData(nameof(SkillConditions.MinTargets), false)]
    public void Each_custom_condition_is_checked(string condition, bool used)
    {
        var conditions = condition switch
        {
            nameof(SkillConditions.BossOnly) => new SkillConditions { BossOnly = true },
            nameof(SkillConditions.TargetHasStatus) => new SkillConditions { TargetHasStatus = StatusId.Stun },
            nameof(SkillConditions.TargetLacksStatus) => new SkillConditions { TargetLacksStatus = StatusId.Stun },
            nameof(SkillConditions.EnemyCastingBig) => new SkillConditions { EnemyCastingBig = true },
            nameof(SkillConditions.TargetHpBelowBp) => new SkillConditions { TargetHpBelowBp = 5000 },
            nameof(SkillConditions.AllyHpBelowBp) => new SkillConditions { AllyHpBelowBp = 5000 },
            nameof(SkillConditions.MpAboveBp) => new SkillConditions { MpAboveBp = 9000 },
            _ => new SkillConditions { MinTargets = 2 },
        };
        var skill = new EquippedSkill(Custom("bolt", new[] { Hit() }), 1, conditions);

        var result = Run(Hero(At(3, 3), Caster(), skill), Dummy(At(3, 4)));

        Assert.Equal(used, Casts(result).Any(c => c.T == 0));
    }

    [Fact]
    public void Push_moves_the_target_away_but_not_a_boss()
    {
        var shove = new EquippedSkill(
            Custom("shove", new EffectDef[] { new DisplaceEffect(DisplaceMode.Push, 2) }), 1);
        var at = At(2, 3);
        var target = at.Neighbor(0);

        var result = Run(Hero(at, Caster(), shove), Dummy(target));

        var moves = result.Events.OfType<MoveEvent>().Where(m => m.T == 0 && m.UnitId == 2).ToList();
        Assert.Equal(new[] { target.Offset(0), target.Offset(0, 2) }, moves.Select(m => m.To));

        var boss = Dummy(target) with { Tags = new[] { UnitTag.Boss } };
        Assert.DoesNotContain(Run(Hero(at, Caster(), shove), boss).Events, e => e is MoveEvent);
    }

    [Fact]
    public void Jump_behind_lands_on_the_far_side_of_the_target()
    {
        var leap = new EquippedSkill(
            Custom("leap", new EffectDef[] { new DisplaceEffect(DisplaceMode.JumpBehind, 0), Hit() }), 1);
        var target = At(3, 4);

        var result = Run(Hero(At(3, 1), Caster(), leap), Dummy(target));

        var jump = Assert.IsType<JumpEvent>(result.Events.First(e => e is JumpEvent));
        var spawn = result.Events.OfType<SpawnEvent>().Single(s => s.UnitId == 2);
        Assert.Equal(target.Offset(spawn.Facing + 3), jump.To);
    }

    [Fact]
    public void Effects_without_a_handler_are_skipped_and_reported_to_the_debug_log()
    {
        var messages = new List<string>();
        var skill = new EquippedSkill(
            Custom("call-ally", new[] { Hit(), new CustomEffect("notRegistered", new Dictionary<string, string>()) }), 1);

        var result = Run(Input(new[] { Hero(At(3, 3), Caster(), skill), Dummy(At(3, 4)) })
            with { Config = Exact, DebugLog = messages.Add });

        Assert.Contains(result.Events.OfType<DamageEvent>(), d => d.SourceId == "call-ally");
        Assert.Contains(messages, m => m.Contains("call-ally") && m.Contains(nameof(CustomEffect)));
    }

    [Fact]
    public void Fights_with_skills_are_repeatable_and_cells_stay_exclusive()
    {
        var active = Data.Skills.Where(s => s.Kind == SkillKind.Active).ToList();
        var rng = new Pcg32(99);
        for (var fight = 0; fight < 100; fight++)
        {
            var units = new List<UnitSpec>();
            for (var col = 0; col < 4; col++)
            {
                var skills = Enumerable.Range(0, 3)
                    .Select(_ => new EquippedSkill(active[rng.NextInt(0, active.Count - 1)], rng.NextInt(1, 20)))
                    .ToArray();
                units.Add(Hero(At(col, 1), Caster(atk: 40, regenBp: 100, hp: 400), skills));
                units.Add(Enemy(null, Stats(hp: 400, atk: 50)));
            }

            var input = Input(units, (ulong)fight);
            var result = Run(input);
            Assert.Equal(
                EventLogSerializer.Serialize(result.Events),
                EventLogSerializer.Serialize(Run(input).Events));

            var cells = new Dictionary<int, HexCell>();
            foreach (var e in result.Events)
            {
                switch (e)
                {
                    case SpawnEvent s: cells[s.UnitId] = s.Cell; break;
                    case MoveEvent m: cells[m.UnitId] = m.To; break;
                    case JumpEvent j: cells[j.UnitId] = j.To; break;
                    case MobilityEvent m: cells[m.UnitId] = m.To; break;
                    case DeathEvent d: cells.Remove(d.UnitId); break;
                    default: continue;
                }

                Assert.Equal(cells.Count, cells.Values.Distinct().Count());
            }
        }
    }
}
