using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>What an effect handler may see and do during one cast.</summary>
public sealed class EffectContext
{
    private readonly Battle _battle;
    private readonly BattleUnit _caster;
    private BattleUnit _target;
    private int _hits;
    private int _misses;

    private readonly IReadOnlyList<HexCell> _cells;

    internal EffectContext(
        Battle battle, BattleUnit caster, BattleUnit target, EquippedSkill skill, IReadOnlyList<HexCell> cells)
    {
        _cells = cells;
        _battle = battle;
        _caster = caster;
        _target = target;
        Skill = skill;
    }

    public EquippedSkill Skill { get; }

    public int Level => Skill.Level;

    public string SourceId => Skill.Def.Id;

    public IUnitView Caster => _caster;

    public IUnitView Target => _target;

    /// <summary>Every hit so far missed; later effects on the target are then skipped.</summary>
    public bool Missed => _misses > 0 && _hits == 0;

    /// <summary>Whether any strike of this cast landed on the target.</summary>
    internal bool Struck => _hits > 0;

    /// <summary>Added to the damage of each strike on this target.</summary>
    internal int BonusBp { get; init; }

    /// <summary>A target the weapon reaches beyond the skill's own: the damage alone, without finishing bonuses.</summary>
    internal bool Collateral { get; init; }

    /// <summary>One hit on the current target.</summary>
    public void Strike(AtkType atk, int skillBp, bool neverMiss = false, int damageDealtBp = 0, int hit = 0)
    {
        if (!Collateral && Skill.Def.Trait(SkillTrait.DoubleBelowHp) is { } execute
            && (long)_target.Hp * Bp.One < (long)_target.MaxHp * execute.Value)
        {
            skillBp *= 2;
        }

        if (_battle.Strike(
            _caster, _target, atk, Scaled(skillBp), SourceId, neverMiss, damageDealtBp + Skill.SynergyBp + BonusBp, Skill.Def, hit, Element,
            collateral: Collateral))
        {
            _hits++;
        }
        else
        {
            _misses++;
        }
    }

    /// <summary>The element of the damage effect being applied, when it names one.</summary>
    internal string? Element { get; set; }

    /// <summary>Strength of the effects on this target.</summary>
    internal int ScaleBp { get; init; } = Bp.One;

    /// <summary>A copy of the caster's own buff, given to a friend.</summary>
    internal bool Shared { get; init; }

    private int Scaled(int value) => (int)Bp.Mul(value, ScaleBp);

    /// <summary>This target's place among the cast's targets, for skills that share hits out.</summary>
    internal int TargetIndex { get; init; }

    internal int TargetCount { get; init; } = 1;

    /// <summary>Allies next to the target get a share of the same heal.</summary>
    internal void SplashHeal(int amount, int bp) =>
        _battle.SplashHeal(_caster, _target, SourceId, (int)Bp.Mul(WithHealPower(amount), bp));

    public bool TargetHasTag(UnitTag tag) => _target.Spec.Tags.Contains(tag);

    /// <summary>Moves to another living target in skill range, if the current one has fallen.</summary>
    public bool Retarget()
    {
        // A target the weapon reached is not swapped for another.
        var next = Collateral ? null : _battle.NextTargetInRange(_caster, Skill);
        if (next is null)
        {
            return false;
        }

        _target = next;
        return true;
    }

    internal int Param(CustomEffect effect, string name) =>
        int.Parse(effect.Params[name], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    internal bool PickRandomEnemy()
    {
        var next = _battle.RandomEnemyInRange(_caster, Skill);
        _target = next ?? _target;
        return next is not null;
    }

    internal bool AnyPoisonInArea() => _battle.AnyPoisonIn(_caster, _cells);

    internal int ConsumePoison() => _battle.ConsumePoison(_target);

    internal void StopTime(int durationMs, int bossDurationMs) =>
        _battle.StopTime(_caster, durationMs, bossDurationMs);

    internal bool HasSummon() => _battle.HasSummon(_caster, SourceId);

    internal void Summon(SummonEffect effect) => _battle.QueueSummon(_caster, Skill, effect);

    internal void Guide(int bp, int hits)
    {
        _target.GuidedBp = bp;
        _target.GuidedHits = Skill.Def.Trait(SkillTrait.GuideHits)?.Value ?? hits;
        _target.GuidedRadiantBp = Skill.Def.Trait(SkillTrait.GuideRadiant)?.Value ?? 0;
    }

    internal void SetBurnStacks(int stacks) => _caster.BurnStacks = System.Math.Max(_caster.BurnStacks, stacks);

    internal void DetonateBurns() => _caster.DetonateSource = SourceId;

    internal void CutMaxHp(int bp) => _battle.CutMaxHp(_caster, _target, SourceId, bp);

    internal void MassHeal() => _battle.MassHeal(_caster, _target, SourceId);

    internal bool AnyOtherSkillCooling() => _battle.AnyOtherSkillCooling(_caster, SourceId);

    internal void ResetOtherCooldowns() => _battle.ResetOtherCooldowns(_caster, SourceId);

    internal void AfterHeal() => _battle.AfterHeal(_caster, _target, Skill);

    internal bool CanGuardOwner => _battle.OwnerThreat(_caster) is not null;

    internal void GuardOwner() => _battle.GuardOwner(_caster);

    internal void StackingStrike(int bp, int stepBp, int maxStacks) =>
        _battle.StackingStrike(_caster, _target, Skill.Def, bp, stepBp, maxStacks);

    internal void Rend(int bp, int durationMs) => _battle.Rend(_caster, _target, bp, durationMs);

    internal bool HasPrey(int range) => _battle.HasPrey(_caster, range);

    internal void Hunt(int range, int bp, int killCooldownMs) =>
        _battle.Hunt(_caster, Skill.Def, range, bp, killCooldownMs);

    internal void TakeHits(int shareBp, int durationMs) => _battle.TakeHits(_caster, _target, shareBp, durationMs);

    internal bool TargetWaitsOnCooldown => _battle.WaitsOnCooldown(_target);

    internal void CutCooldowns(int ms) => _battle.CutCooldowns(_target, ms);

    internal bool CanCleanse => _battle.HasHarm(_target);

    internal void CleanseTargetOf(int count) => _battle.CleanseStatuses(_target, count);

    internal void ShieldPerHit(int bp, int durationMs) => _battle.ShieldPerHit(_caster, SourceId, bp, durationMs);

    internal void HpShieldPerHit(int bp, int durationMs) => _battle.HpShieldPerHit(_caster, SourceId, bp, durationMs);

    internal int Charges => _caster.Charges.Count;

    internal int TakeCharges() => _battle.TakeCharges(_caster);

    internal int Roll(int sides) => _battle.RollOneOf(sides);

    internal bool TargetBelow(int bp) => (long)_target.Hp * Bp.One < (long)_target.MaxHp * bp;

    internal void Slay() => _battle.Slay(_caster, _target, SourceId);

    internal void EmpowerNextHit(int damageBp, bool crit)
    {
        _caster.NextHitBp = System.Math.Max(_caster.NextHitBp, damageBp);
        _caster.NextHitCrit |= crit;
    }

    /// <summary>A share of the caster's attack, or of the target's max HP when atk is null.</summary>
    public int ScaleAmount(AtkType? atk, int bp)
    {
        var value = _target.MaxHp;
        if (atk is { } wanted)
        {
            var chosen = DamageFormula.SelectAtk(wanted, _caster.Atk(AtkType.P), _caster.Atk(AtkType.M));
            value = chosen.Atk + _battle.CrossAtkBonus(_caster, Skill.Def, chosen.Type);
        }

        return (int)Bp.Mul(value, bp);
    }

    public void Heal(int amount) => _battle.Heal(_caster, _target, SourceId, Scaled(WithHealPower(amount)));

    public void AddShield(int amount, int durationMs) =>
        _battle.AddShield(_caster, _target, SourceId, Scaled(amount), durationMs, Skill.Def.Traits);

    public void Push(int distance, bool pull) => _battle.Push(_caster, _target, distance, pull);

    public bool CanJump(DisplaceEffect jump) => _battle.JumpDestination(_caster, _target, jump) is not null;

    public void Jump(DisplaceEffect jump) => _battle.Jump(_caster, _target, jump);

    public void Interrupt() => _battle.CancelCast(_target, CastInterruptReason.Interrupted);

    public void Debug(string message) => _battle.Debug(message);

    public void ApplyStatus(StatusId status, int durationMs, int valueBp, int chanceBp) =>
        _battle.TryApplyStatus(
            _caster, _target, status, SourceId, durationMs, valueBp, chanceBp,
            Skill.Def.Trait(SkillTrait.SleepWakeBonus)?.Value ?? 0,
            Skill.Def.Trait(SkillTrait.SleepDrain)?.Value ?? 0,
            _battle.ActionStatusBonusBp(_caster), Skill.Def);

    /// <summary>On the caster when toCaster, else on the current target.</summary>
    public void ApplyModifier(bool toCaster, string stat, int valueBp, int? durationMs) =>
        _battle.AddModifier(
            _caster, toCaster && !Shared ? _caster : _target, SourceId, stat, Scaled(valueBp), durationMs);

    /// <summary>The attack value is locked now; bp is the total over the whole duration.</summary>
    public void ApplyOverTime(OverTimeKind kind, StatusId? status, AtkType? atk, int bp, int durationMs)
    {
        var type = atk is { } wanted
            ? DamageFormula.SelectAtk(wanted, _caster.Atk(AtkType.P), _caster.Atk(AtkType.M)).Type
            : AtkType.P;
        var cross = kind == OverTimeKind.Heal ? _battle.CrossAtkBonus(_caster, Skill.Def, type) : 0;
        var total = (int)Bp.Mul(atk is null ? _target.MaxHp : _caster.Atk(type) + cross, Scaled(bp));
        _battle.AddOverTime(
            _caster, _target, SourceId, kind, status, type,
            kind == OverTimeKind.Heal ? WithHealPower(total) : total,
            durationMs, _battle.DamageDealtBp(_caster, Skill.Def) + (kind == OverTimeKind.Damage ? Skill.SynergyBp : 0),
            Skill.Def);
    }

    public void CreateArea(AreaEffect area) => _battle.CreateArea(_caster, Skill, area, _cells);

    /// <summary>The target holds it if it is on the caster's side, else the caster does.</summary>
    public void AddTrigger(TriggerEffect trigger) =>
        _battle.AddTrigger(_caster, _target.Side == _caster.Side ? _target : _caster, Skill, trigger);

    private int WithHealPower(int amount) =>
        (int)Bp.Mul(
            amount,
            Bp.One + _caster.HealPowerBp + Skill.SynergyBp + _battle.ClassHealBp(_caster)
                + _battle.FilteredHealBp(_caster, SourceId));
}
