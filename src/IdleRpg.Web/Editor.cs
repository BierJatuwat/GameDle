using System.Text.Json;
using System.Text.Json.Serialization;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>The two things the build editor asks the server: what exists, and what a build is.</summary>
public sealed class Editor
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        // Class names stay as the build JSON spells them; the first converter that fits wins.
        Converters =
        {
            new ClassIdName(), new JsonStringEnumConverter(JsonNamingPolicy.CamelCase),
        },
    };

    private sealed class ClassIdName : JsonConverter<ClassId>
    {
        public override ClassId Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            new(reader.GetString()!);

        public override void Write(Utf8JsonWriter writer, ClassId value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.Name);
    }

    private readonly GameData _data;
    private readonly BuildAdvisor _advisor;
    private readonly ItemEditor _items;

    public Editor(GameData data)
    {
        _data = data;
        _advisor = new BuildAdvisor(data);
        _items = new ItemEditor(data);
    }

    public BuildReport? Check(string json, out string? problem)
    {
        try
        {
            problem = null;
            return _advisor.Check(BuildJson.Read(json));
        }
        catch (GameDataException e)
        {
            problem = e.Message;
            return null;
        }
    }

    public object? Roll(string item, long seed, int? tier) => _items.Roll(item, seed, tier);

    /// <summary>Class names are sent as the build JSON spells them.</summary>
    public IResult Data() => Results.Json(new
    {
        buildFormat = BuildFormat.Current,
        classes = _data.ClassStats.Order.Select(c => c.Name),
        maxClassLevel = _data.Combat.Progression.MaxClassLevel,
        maxJobLevel = _data.Combat.Progression.JobLevelsPerClassLevel,
        maxActive = _data.Combat.MaxActiveSlots,
        maxGaugeUses = _data.Combat.MaxGaugeUses,
        board = _data.Combat.Board,
        maxCharacterLevel = _data.Stats.MaxCharacterLevel,
        statCap = _data.Stats.StatCap,
        evasionCapBp = _data.Combat.EvasionCapBp,
        stats = Enum.GetValues<StatId>().Select(s => new
        {
            id = s.ToString().ToLowerInvariant(),
            name = s.ToString().ToUpperInvariant(),
            text = SkillText.Stat(_data.Stats, _data.Capacity, s),
        }),
        equipment = _items.Catalog(),
        skills = _data.Skills.Concat(_data.ItemSkills).Select(s => new
        {
            id = s.Id,
            name = s.Name,
            passive = s.Kind == SkillKind.Passive,
            tags = TagText.Card(_data.Combat.Tags, s),
            // What each kind of weapon adds to it; only skills that attack with the weapon have any.
            byWeapon = _data.Weapons
                .Where(w => w.Trait is not null)
                .Select(w => (w.Id, w.Name, Text: SkillText.WeaponEffect(s, w.Trait!)))
                .Where(x => x.Text is not null)
                .ToDictionary(x => x.Id, x => $"ถือ{x.Name}: {x.Text}"),
            withWeapon = s.WeaponAttack is not (null or "none"),
            trees = s.Classes.Select(c => new
            {
                classId = c.Class.ToString(),
                unlock = c.UnlockLevel,
                requires = c.Requires.Select(r => new { skill = r.SkillId, anyOfUnlock = r.AnyOfUnlockLevel, level = r.Level }),
            }),
        }),
        companions = _data.Companions.Types.Select(t => new
        {
            id = t.Id,
            name = t.Name,
            skills = t.Skills.Select(k => new
            {
                id = k.Id,
                name = k.Name,
                text = SkillText.Describe(
                    new SkillDef(
                        k.Id, k.Name, SkillKind.Active, Array.Empty<SkillClassDef>(), 1, k.Category, null,
                        Array.Empty<string>(), k.CooldownMs, 0, false, k.Targeting, k.Effects),
                    1),
            }),
        }),
        maxCompanionSkills = _data.Companions.MaxSkills,
        // A weapon only an item gives is worn, not chosen.
        weapons = _data.Weapons.Where(w => !w.ItemOnly).Select(w => new { id = w.Id, name = w.Name, text = SkillText.Weapon(w) }),
        behaviors = new[] { "frontline", "keepDistance", "flanker", "guardBack" },
        elements = _data.Combat.Tags.Tags.Where(t => t.Axis == "element" && t.Selectable).Select(t => t.Id).ToList(),
        statuses = Enum.GetValues<StatusId>().Select(s =>
            s == StatusId.DeathMark ? "death-mark" : JsonNamingPolicy.CamelCase.ConvertName(s.ToString())),
    });
}
