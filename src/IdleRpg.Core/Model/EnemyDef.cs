using System.Collections.Generic;

namespace IdleRpg.Core;

public sealed record EnemySkillDef(
    string Id, int CooldownMs, int InitialCooldownMs, int CastTimeMs, bool IsBig,
    TargetingDef Targeting, IReadOnlyList<EffectDef> Effects);

public sealed record EnemyDef(
    string Id,
    string Name,
    IReadOnlyList<UnitTag> Tags,
    int HpScaleBp,
    int AtkScaleBp,
    int AttackRange,
    int Armor,
    int MagicResist,
    int EvasionBp,
    Behavior Behavior,
    IReadOnlyList<EnemySkillDef> Skills);
