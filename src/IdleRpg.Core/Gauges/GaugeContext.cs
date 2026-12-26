namespace IdleRpg.Core;

/// <summary>What a gauge use may see and do.</summary>
public sealed class GaugeContext
{
    private readonly Battle _battle;
    private readonly BattleUnit _unit;
    private readonly BattleUnit? _target;
    private readonly string _useId;

    internal GaugeContext(Battle battle, BattleUnit unit, BattleUnit? target, string useId)
    {
        _battle = battle;
        _unit = unit;
        _target = target;
        _useId = useId;
    }

    public IUnitView Unit => _unit;

    public bool HasAttackTarget => _target is not null;

    public void FreeAttack(int skillBp)
    {
        if (_target is not null)
        {
            _battle.Strike(_unit, _target, AtkType.P, skillBp, _useId);
        }
    }

    public void BoostSpellDamage(int bonusBp) => _battle.BoostAction(_unit, bonusBp);
}
