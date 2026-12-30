using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>One Inspiration charge; a charge made from all four note types also heals.</summary>
internal sealed record Charge(int StrengthBp, bool AllTypes);

internal sealed record RecentSkill(string Id, int At, int Weight);

/// <summary>Bard tiers: notes and charges, songs and Harmony.</summary>
internal sealed partial class Battle
{
    private const string BattleSong = "songBattle";
    private const string HealSong = "songHeal";
    private const string CharmSong = "songCharm";
    private const string SongGauge = "song";
    private const string ChargeGauge = "charges";
    private const string NoteHealSource = "inspiration";

    private static int NoteGauge(BattleUnit unit)
    {
        for (var i = 0; i < unit.Spec.Gauges.Count; i++)
        {
            if (unit.Spec.Gauges[i].Def.CountsOn == GaugeCount.Note)
            {
                return i;
            }
        }

        return -1;
    }

    private void StartCharges(BattleUnit unit)
    {
        var index = NoteGauge(unit);
        if (index >= 0 && unit.Passive("notes") is { } notes)
        {
            AddCharge(unit, unit.Spec.Gauges[index], new Charge(notes.Def.Param("startStrengthBp"), false));
        }
    }

    private void AddCharge(BattleUnit unit, EquippedGauge gauge, Charge charge)
    {
        var max = gauge.Def.MaxCharges[gauge.Tier - 1];
        if (unit.Charges.Count < max)
        {
            unit.Charges.Add(charge);
            _events.Add(new GaugeChangeEvent(_now, unit.Id, ChargeGauge, unit.Charges.Count, max));
        }
    }

    // Every cast counts for Harmony; a skill unlike the last one also plays a note.
    private void RecordSkill(BattleUnit unit, SkillDef skill)
    {
        if (unit.Passive("harmony") is { } harmony)
        {
            unit.Recent.RemoveAll(r => r.Id == skill.Id || r.At <= _now - harmony.Def.Param("windowMs"));
            var own = skill.Classes.Any(c => c.Class == harmony.Def.Class);
            unit.Recent.Add(new RecentSkill(skill.Id, _now, own ? 1 : harmony.Def.Param("otherClassWeight")));
        }

        var index = NoteGauge(unit);
        var fresh = skill.Id != unit.LastSkill;
        unit.LastSkill = skill.Id;
        if (index < 0 || !fresh || unit.Passive("notes") is not { } notes)
        {
            return;
        }

        AddNote(unit, unit.Spec.Gauges[index], notes, skill.NoteType ?? NoteType.Attack);
    }

    private void AddNote(BattleUnit unit, EquippedGauge gauge, (TierPassiveDef Def, int Tier) notes, NoteType note)
    {
        var full = gauge.Def.FullAtTier(gauge.Tier);
        unit.Notes.Add(note);
        _events.Add(new GaugeChangeEvent(_now, unit.Id, gauge.Def.Id, unit.Notes.Count % full, full));
        if (unit.Notes.Count >= full)
        {
            var types = unit.Notes.Distinct().Count();
            unit.Notes.Clear();
            AddCharge(unit, gauge, new Charge(notes.Def.ValueBp[types - 1], types == notes.Def.ValueBp.Count));
        }
    }

    private int HarmonyBp(BattleUnit unit)
    {
        if (unit.Passive("harmony") is not { } harmony)
        {
            return 0;
        }

        var since = _now - harmony.Def.Param("windowMs");
        var weight = unit.Recent.Where(r => r.At > since).Sum(r => r.Weight);
        return Math.Min(harmony.Def.Param("maxBp"), weight * harmony.Def.Param("perSkillBp"));
    }

    // At most one charge per unit per tick: the first use, in the player's order, that is wanted.
    private void SpendCharges()
    {
        foreach (var unit in _units)
        {
            var index = NoteGauge(unit);
            if (index < 0 || !unit.Alive || unit.Immobilized || unit.Charges.Count == 0)
            {
                continue;
            }

            SpendCharge(unit, index);
        }
    }

    private void SpendCharge(BattleUnit unit, int index)
    {
        var gauge = unit.Spec.Gauges[index];
        var charge = unit.Charges[0];
        foreach (var choice in gauge.Uses.OrderBy(c => gauge.Def.Uses.First(u => u.Id == c.UseId).IsBase ? 1 : 0))
        {
            var use = gauge.Def.Uses.First(u => u.Id == choice.UseId);
            var context = new GaugeContext(this, unit, null, use.Id)
            {
                Use = use,
                Tier = gauge.Tier,
                StrengthBp = charge.StrengthBp,
                Reach = unit.Passive("twoTargets") is not null ? 2 : 1,
            };
            if (_gaugeUses.Find(use.Effect) is not { } handler || !handler.CanUse(context)
                || !(choice.Condition is null
                    ? handler.Wants(context)
                    : _conditions.CasterAllows(unit, choice.Condition, _units)))
            {
                continue;
            }

            unit.Charges.RemoveAt(0);
            _events.Add(new GaugeUseEvent(_now, unit.Id, gauge.Def.Id, use.Id));
            _events.Add(new GaugeChangeEvent(
                _now, unit.Id, ChargeGauge, unit.Charges.Count, gauge.Def.MaxCharges[gauge.Tier - 1]));
            handler.Apply(context, (int)Bp.Mul(use.ValueAt(gauge.Tier), charge.StrengthBp));
            ChargeSpent(unit);
            if (charge.AllTypes && unit.Passive("notes") is { } notes)
            {
                var amount = Bp.Mul(HigherAtk(unit), notes.Def.Param("allTypesHealBp"));
                Heal(unit, HealFirst(unit, NoteHealSource), NoteHealSource, (int)amount);
            }

            break;
        }
    }

    internal static int HigherAtk(BattleUnit unit) => Math.Max(unit.Atk(AtkType.P), unit.Atk(AtkType.M));

    // ---- Who a charge can reach ----

    internal List<BattleUnit> FriendsAboutToStrike(BattleUnit unit, int bigCooldownMs, string sourceId)
    {
        var choosing = ChoosesAllies(unit);
        var about = Friends(unit)
            .Where(f => !f.Modifiers.Any(m => m.SourceId == sourceId) && AboutToUseBig(f, bigCooldownMs, choosing));
        return choosing ? Ranked(unit, BuffPurpose.Damage, sourceId, about) : about.ToList();
    }

    /// <summary>
    /// Who Inspire reaches, best first: those about to strike, then, where it has more targets than that or
    /// the player's own condition found nobody, the best of the rest.
    /// </summary>
    internal List<BattleUnit> InspireTargets(BattleUnit unit, int bigCooldownMs, string sourceId, int reach)
    {
        var targets = FriendsAboutToStrike(unit, bigCooldownMs, sourceId);
        if (!ChoosesAllies(unit))
        {
            if (targets.Count == 0)
            {
                targets.Add(unit);
            }
        }
        else if (targets.Count < reach)
        {
            targets.AddRange(Ranked(unit, BuffPurpose.Damage, sourceId, Friends(unit).Where(f => !targets.Contains(f))));
        }

        return targets.Take(reach).ToList();
    }

    // With a choice to make, only a skill that does damage counts as the big one worth strengthening.
    private bool AboutToUseBig(BattleUnit unit, int bigCooldownMs, bool damageOnly) =>
        (unit.Casting is { } cast && (!damageOnly || Damages(cast.Skill.Def)))
        || (unit.Casting is null && !unit.Immobilized && unit.BusyUntil <= _now
            && unit.Spec.Skills.Select((s, i) => (Skill: s.Def, Index: i)).Any(x =>
                x.Skill.Kind == SkillKind.Active
                // Grand Finale wants the charges themselves, so it does not call for Inspire.
                && !IsGrandFinale(x.Skill)
                && (x.Skill.IsBig || x.Skill.CooldownMs >= bigCooldownMs)
                && (!damageOnly || Damages(x.Skill))
                && unit.SkillReadyAt[x.Index] <= _now));

    private bool Damages(SkillDef skill) => skill.Effects.Any(e =>
        DealsDamage(e) || e is CustomEffect { Handler: WordKillHandler.Name or RuptureHandler.Name });

    internal List<BattleUnit> BigCastersOpenToCutting(BattleUnit unit) =>
        Enemies(unit).Where(e => e.Casting?.Skill.Def.IsBig == true && e.CutImmuneUntil <= _now).ToList();

    internal void MarkCut(BattleUnit target, int immuneMs) => target.CutImmuneUntil = _now + immuneMs;

    internal List<BattleUnit> FriendsInDanger(BattleUnit unit, int hpBelowBp, string sourceId)
    {
        var low = Friends(unit)
            .Where(f => (long)f.Hp * Bp.One < (long)f.MaxHp * hpBelowBp
                && !f.Shields.Any(s => s.SourceId == sourceId));
        if (!ChoosesAllies(unit))
        {
            return low.ToList();
        }

        // Characters first; a companion can be the second target, but not the reason to spend the charge.
        return Ranked(unit, BuffPurpose.Protect, sourceId, low).OrderByDescending(WorthATurn).ToList();
    }

    /// <summary>
    /// With every charge held, one more note is lost: the best damage dealer of late is worth strengthening
    /// even with no big skill coming. Grand Finale wants the charges kept.
    /// </summary>
    internal bool ChargesWouldBeLost(BattleUnit unit, string sourceId)
    {
        var index = NoteGauge(unit);
        var gauge = unit.Spec.Gauges[index];
        if (!ChoosesAllies(unit) || unit.Charges.Count < gauge.Def.MaxCharges[gauge.Tier - 1]
            || unit.Spec.Skills.Any(s => IsGrandFinale(s.Def)))
        {
            return false;
        }

        var since = _now - _config.SkillConditions.DamageWindowMs;
        var best = Friends(unit).OrderByDescending(f => f.DamageSince(since)).ThenBy(f => f.Id).First();
        return best.DamageSince(since) > 0 && !best.Modifiers.Any(m => m.SourceId == sourceId);
    }

    private static bool IsGrandFinale(SkillDef skill) =>
        skill.Effects.OfType<CustomEffect>().Any(e => e.Handler == GrandFinaleHandler.Name);

    internal void Rally(BattleUnit unit, BattleUnit target, int skillBp, int durationMs, string sourceId) =>
        AddShield(unit, target, sourceId, (int)Bp.Mul(HigherAtk(unit), skillBp), durationMs, NoTraits);

    /// <summary>The unit, then the friend who makes the most of a damage buff.</summary>
    internal List<BattleUnit> SelfAndBest(BattleUnit unit, string sourceId)
    {
        var all = new List<BattleUnit> { unit };
        var others = Friends(unit).Where(f => f != unit);
        all.AddRange(ChoosesAllies(unit)
            ? Ranked(unit, BuffPurpose.Damage, sourceId, others)
            : others.OrderBy(f => f.Spec.Tags.Contains(UnitTag.Companion) ? 0 : 1)
                .ThenBy(f => f.Cell.DistanceTo(unit.Cell))
                .ThenBy(f => f.Id));
        return all;
    }

    private int AttackInterval(BattleUnit unit)
    {
        var ms = unit.Slowed(unit.Stats.AttackIntervalMs);
        var speed = unit.Sum(Stat.AttackSpeed);
        if (speed == 0)
        {
            return ms;
        }

        var faster = (int)((long)ms * Bp.One / (Bp.One + speed));
        return Math.Max(_config.TickMs, (faster + _config.TickMs - 1) / _config.TickMs * _config.TickMs);
    }

    // ---- Songs ----

    // One song at a time: healing when someone is hurt, then charming, else the battle song.
    private void SingSongs()
    {
        foreach (var unit in _units)
        {
            if (!unit.Alive || unit.SongChangeAt > _now || unit.Passive("songs") is not { } songs)
            {
                continue;
            }

            ChooseSong(unit, songs.Def);
        }
    }

    private void ChooseSong(BattleUnit unit, TierPassiveDef songs)
    {
        var song = SongHolds(unit, HealSong, () => Friends(unit).Any(f =>
                (long)f.Hp * Bp.One < (long)f.MaxHp * songs.Param("healHpBelowBp"))) ? HealSong
            : SongHolds(unit, CharmSong, () => Enemies(unit).Any(e =>
                (e.IsBoss || e.Casting?.Skill.Def.IsBig == true) && e.Statuses.Count == 0)) ? CharmSong
            : BattleSong;
        if (song != unit.Song)
        {
            unit.Song = song;
            unit.SongChangeAt = _now + songs.Param("switchMs");
            _events.Add(new GaugeUseEvent(_now, unit.Id, SongGauge, song));
        }
    }

    private bool SongHolds(BattleUnit unit, string song, Func<bool> usual)
    {
        foreach (var gauge in unit.Spec.Gauges)
        {
            if (gauge.SongConditions.TryGetValue(song, out var own))
            {
                return _conditions.CasterAllows(unit, own, _units);
            }
        }

        return usual();
    }

    private int SongBp(BattleUnit unit, string song)
    {
        var best = 0;
        foreach (var bard in _units)
        {
            if (bard.Alive && bard.Side == unit.Side && (bard.Song == song || bard.Sum(Stat.AllSongs) > 0) && bard.Passive("songs") is { } songs
                && (unit == bard || unit.Spec.Tags.Contains(UnitTag.Companion)
                    || unit.Cell.DistanceTo(bard.Cell) <= songs.Def.Param("radius")))
            {
                var name = song == BattleSong ? "battleBp" : song == HealSong ? "healBp" : "charmBp";
                best = Math.Max(best, songs.Def.Param(name));
            }
        }

        return best;
    }
}
