namespace IdleRpg.Core;

/// <summary>How spread and reach are read off a move, for the fight and for whoever shows a skill.</summary>
public static class TagRules
{
    /// <summary>Whether the move is aimed at more than one.</summary>
    public static bool IsSpread(SkillDef? skill) =>
        skill?.ExtraTargets != null
        || (skill?.Targeting?.Shape.Type is { } shape && shape != ShapeType.Single);

    /// <summary>A reach of 0 or 1 is melee.</summary>
    public static bool IsMelee(int range) => range <= 1;
}
