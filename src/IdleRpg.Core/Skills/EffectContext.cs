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

    internal EffectContext(Battle battle, BattleUnit caster, BattleUnit target, EquippedSkill skill)
    {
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

    /// <summary>One hit on the current target.</summary>
    public void Strike(AtkType atk, int skillBp, bool neverMiss = false, int damageDealtBp = 0)
    {
        if (_battle.Strike(_caster, _target, atk, skillBp, SourceId, neverMiss, damageDealtBp))
        {
            _hits++;
        }
        else
        {
            _misses++;
        }
    }

    public bool TargetHasTag(UnitTag tag) => _target.Spec.Tags.Contains(tag);

    /// <summary>Moves to another living target in skill range, if the current one has fallen.</summary>
    public bool Retarget()
    {
        var next = _battle.NextTargetInRange(_caster, Skill);
        if (next is null)
        {
            return false;
        }

        _target = next;
        return true;
    }

    /// <summary>A share of the caster's attack, or of the target's max HP when atk is null.</summary>
    public int ScaleAmount(AtkType? atk, int bp)
    {
        var value = atk is { } type
            ? DamageFormula.SelectAtk(type, _caster.Stats.PAtk, _caster.Stats.MAtk).Atk
            : _target.MaxHp;
        return (int)Bp.Mul(value, bp);
    }

    public void Heal(int amount) => _battle.Heal(_caster, _target, SourceId, amount);

    public void AddShield(int amount, int durationMs) =>
        _battle.AddShield(_caster, _target, SourceId, amount, durationMs);

    public void Push(int distance, bool pull) => _battle.Push(_caster, _target, distance, pull);

    public bool CanJump(DisplaceMode mode) => _battle.JumpDestination(_caster, _target, mode) is not null;

    public void Jump(DisplaceMode mode) => _battle.Jump(_caster, _target, mode);

    public void Interrupt() => _battle.CancelCast(_target, CastInterruptReason.Interrupted);

    public void Debug(string message) => _battle.Debug(message);
}
