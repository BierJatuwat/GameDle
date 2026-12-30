using IdleRpg.Core;

namespace IdleRpg.Tests;

/// <summary>
/// The classes the tests are written about, by name. The game has no list of them in code: what there is
/// comes from the class data.
/// </summary>
internal static class ClassIds
{
    extension(ClassId)
    {
        public static ClassId Fighter => new("Fighter");

        public static ClassId Rogue => new("Rogue");

        public static ClassId Sorcerer => new("Sorcerer");

        public static ClassId Cleric => new("Cleric");

        public static ClassId Bard => new("Bard");
    }
}
