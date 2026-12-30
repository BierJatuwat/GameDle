using IdleRpg.Core;

namespace IdleRpg.Sim;

/// <summary>
/// The classes the older balance studies are written about. A study that names one is an experiment on
/// it; nothing else of the simulator asks for a class by name.
/// </summary>
internal static class StudyClasses
{
    public static readonly ClassId Fighter = new("Fighter");

    public static readonly ClassId Rogue = new("Rogue");

    public static readonly ClassId Sorcerer = new("Sorcerer");

    public static readonly ClassId Cleric = new("Cleric");

    public static readonly ClassId Bard = new("Bard");
}
