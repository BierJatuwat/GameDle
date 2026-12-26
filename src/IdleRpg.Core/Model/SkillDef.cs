using System.Collections.Generic;

namespace IdleRpg.Core;

/// <summary>Only the size property matching Type is non-zero.</summary>
public sealed record ShapeDef(
    ShapeType Type, int Radius = 0, int Depth = 0, int Length = 0, int Width = 0, int Count = 0);

/// <summary>RequiresTag, when set, limits the skill to units with that tag.</summary>
public sealed record TargetingDef(
    int Range, ShapeDef Shape, Affects Affects, bool LockCellAtCastStart, UnitTag? RequiresTag = null);

/// <summary>Either a named skill, or any skill of the class with the given unlock level.</summary>
public sealed record SkillRequirement(string? SkillId, int? AnyOfUnlockLevel, int Level);

public sealed record SkillClassDef(
    ClassId Class, int UnlockLevel, IReadOnlyList<SkillRequirement> Requires);

/// <summary>Passives have no category, note type or targeting.</summary>
public sealed record SkillDef(
    string Id,
    string Name,
    SkillKind Kind,
    IReadOnlyList<SkillClassDef> Classes,
    int MaxLevel,
    SkillCategory? Category,
    NoteType? NoteType,
    IReadOnlyList<SkillTag> Tags,
    int CooldownMs,
    int MpCost,
    int CastTimeMs,
    bool IsBig,
    TargetingDef? Targeting,
    IReadOnlyList<EffectDef> Effects);
