namespace IdleRpg.Core;

/// <summary>What a gauge use may see and do.</summary>
public sealed class GaugeContext
{
    private readonly Battle _battle;
    private readonly BattleUnit _unit;
    private readonly BattleUnit? _target;
    private readonly string _useId;

    internal Battle Battle => _battle;

    internal BattleUnit Owner => _unit;

    /// <summary>The enemy the action was aimed at, if any.</summary>
    internal BattleUnit? ActionTarget => _target;

    internal GaugeUseDef Use { get; init; } = null!;

    internal int Tier { get; init; }

    internal string UseId => _useId;

    /// <summary>Strength of the Inspiration charge being spent.</summary>
    internal int StrengthBp { get; init; } = Bp.One;

    /// <summary>How many units one charge reaches.</summary>
    internal int Reach { get; init; } = 1;

    internal GaugeContext(Battle battle, BattleUnit unit, BattleUnit? target, string useId)
    {
        _battle = battle;
        _unit = unit;
        _target = target;
        _useId = useId;
    }

    /// <summary>The spell being cast, for uses that change it.</summary>
    internal SkillDef? Spell => _battle.CurrentSpell;

    public IUnitView Unit => _unit;

    public bool HasAttackTarget => _target is not null;

    public void FreeAttack(int skillBp)
    {
        if (_target is not null)
        {
            _battle.Strike(
                _unit, _target, AtkType.P, skillBp, _useId, damageDealtBp: _unit.Sum(Stat.FreeAttack));
        }
    }

    public void BoostSpellDamage(int bonusBp) => _battle.BoostAction(_unit, bonusBp);
}
