using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>
/// Says what kind of hit, heal, shield or cast something is. Nothing in the fight reads these for
/// damage already dealt before, so they change no result.
/// </summary>
internal sealed partial class Battle
{
    private const int TagCritical = 1;
    private const int TagShielded = 2;
    private const int TagRedirected = 4;
    private const int TagSpread = 8;
    private const int TagMelee = 16;
    private const int TagSummoned = 32;

    // Looked up only, never walked.
    private readonly Dictionary<(int Unit, string Skill, string Source, AtkType? Power, string? Element, int Bits), TagSet>
        _tagCache = new Dictionary<(int, string, string, AtkType?, string?, int), TagSet>();

    private readonly Dictionary<(TagSet, int), TagSet> _flagged = new Dictionary<(TagSet, int), TagSet>();

    // Set while a trigger or an area is at work, so their hits are not taken for the skill's own.
    private string? _origin;
    private bool _blast;
    private bool _summonStrike;

    private EquippedSkill? SkillOf(BattleUnit unit, string sourceId) =>
        _casting?.Def.Id == sourceId ? _casting
            : unit.Spec.Skills.FirstOrDefault(s => s.Def.Id == sourceId);

    /// <summary>The tags of one strike, before what only its outcome tells.</summary>
    private TagSet StrikeTags(BattleUnit unit, SkillDef? skill, string sourceId, AtkType type, string? element)
    {
        var summoned = _summonStrike || unit.Summon is not null;
        var source = sourceId == BasicAttackSource ? "basic"
            : summoned && skill is null ? "skill"
            : skill is null ? "proc"
            : _origin ?? "skill";
        // A weapon with a pattern is one that strikes many, however many stand there.
        var spread = _blast || source == "area" || TagRules.IsSpread(skill)
            || (source == "basic" && unit.Spec.BasicPattern is not null);
        var range = skill?.Targeting is { } targeting
            ? (skill.UsesWeaponRange ? System.Math.Max(targeting.Range, unit.Stats.AttackRange) : targeting.Range)
            : unit.Stats.AttackRange;
        return DamageTags(unit, skill, sourceId, source, type, element, spread, TagRules.IsMelee(range), summoned);
    }

    private TagSet DamageTags(
        BattleUnit unit, SkillDef? def, string sourceId, string source, AtkType type, string? element,
        bool spread, bool melee, bool summoned)
    {
        var bits = (spread ? TagSpread : 0) | (melee ? TagMelee : 0) | (summoned ? TagSummoned : 0);
        var key = (unit.Id, sourceId, source, (AtkType?)type, element, bits);
        if (_tagCache.TryGetValue(key, out var found))
        {
            return found;
        }

        var tags = _config.Tags;
        var indices = Common(unit, def ?? SkillOf(unit, sourceId)?.Def, source, summoned);
        var own = element is null ? -1 : tags.Written(element);
        if (own >= 0)
        {
            indices.RemoveAll(i => tags.Tags[i].Axis == "element");
            indices.Add(own);
        }

        if (indices.All(i => tags.Tags[i].Axis != "element"))
        {
            indices.Add(tags.IndexOf("element", "untyped"));
        }

        if (indices.All(i => tags.Tags[i].Axis != "kind"))
        {
            indices.Add(tags.IndexOf("kind", type == AtkType.M ? "spell" : "physical"));
        }

        indices.Add(tags.IndexOf("power", type == AtkType.M ? "mAtk" : "pAtk"));
        indices.Add(tags.IndexOf("spread", spread ? "multi" : "single"));
        indices.Add(tags.IndexOf("reach", melee ? "melee" : "ranged"));
        return _tagCache[key] = tags.Combine(indices);
    }

    // The status says what element it is, whatever skill put it there.
    private TagSet OverTimeTags(BattleUnit unit, string sourceId, StatusId? status, AtkType type, SkillDef? skill)
    {
        var def = skill ?? SkillOf(unit, sourceId)?.Def;
        var element = status switch
        {
            StatusId.Burn => "fire",
            StatusId.Poison => "poison",
            StatusId.Bleed => "untyped",
            StatusId.Phantasm => "psychic",
            _ => null,
        };
        var range = def?.Targeting?.Range ?? unit.Stats.AttackRange;
        var chosen = DamageFormula.SelectAtk(type, unit.Atk(AtkType.P), unit.Atk(AtkType.M)).Type;
        return DamageTags(
            unit, def, sourceId, "overTime", chosen, element, TagRules.IsSpread(def), TagRules.IsMelee(range),
            unit.Summon is not null);
    }

    /// <summary>For a heal, a shield or a cast: who did it, how, and what the skill is.</summary>
    private TagSet EffectTags(BattleUnit unit, string sourceId, string source)
    {
        var summoned = unit.Summon is not null;
        var key = (unit.Id, sourceId, source, (AtkType?)null, (string?)null, summoned ? TagSummoned : 0);
        if (_tagCache.TryGetValue(key, out var found))
        {
            return found;
        }

        var def = SkillOf(unit, sourceId)?.Def;
        var indices = Common(unit, def, source, summoned);
        indices.RemoveAll(i => _config.Tags.Tags[i].Axis == "element");
        return _tagCache[key] = _config.Tags.Combine(indices);
    }

    // The kind of weapon held, which is inside its group; the group for a weapon the registry has no tag for.
    private int WeaponTag(BattleUnit unit)
    {
        var own = unit.Spec.WeaponId is { } id ? _config.Tags.IndexOf("weapon", id) : -1;
        return own >= 0
            ? own
            : _config.Tags.IndexOf(
                "weapon", unit.Spec.WeaponGroup ?? (unit.Stats.AttackRange > 1 ? "ranged" : "melee"));
    }

    // What the skill writes down, its role and classes, who acts, and what is held.
    private List<int> Common(BattleUnit unit, SkillDef? def, string source, bool summoned)
    {
        var tags = _config.Tags;
        var actor = summoned ? "summon"
            : unit.Spec.Companion is not null ? "companion"
            : unit.Side == Side.Enemy ? "enemy" : "self";
        var indices = new List<int>
        {
            tags.IndexOf("actor", actor),
            tags.IndexOf("source", source),
            WeaponTag(unit),
        };
        if (def is null)
        {
            return indices;
        }

        foreach (var written in def.Tags)
        {
            indices.Add(tags.Written(written));
        }

        if (def.Category is { } category)
        {
            var name = category.ToString();
            indices.Add(tags.IndexOf("role", char.ToLowerInvariant(name[0]) + name.Substring(1)));
        }

        foreach (var classDef in def.Classes)
        {
            indices.Add(tags.IndexOf("class", TagRegistry.ClassTag(classDef.Class)));
        }

        indices.RemoveAll(i => i < 0);
        return indices;
    }

    // Flags are added to the tags of the hit once it is known how it went.
    private TagSet Flagged(TagSet tags, bool critical, bool shielded, bool redirected)
    {
        if (!critical && !shielded && !redirected)
        {
            return tags;
        }

        var bits = (critical ? TagCritical : 0) | (shielded ? TagShielded : 0) | (redirected ? TagRedirected : 0);
        var plain = tags;
        if (!_flagged.TryGetValue((plain, bits), out var found))
        {
            if (critical)
            {
                tags = tags.Union(_config.Tags.With("flag", "critical"));
            }

            if (shielded)
            {
                tags = tags.Union(_config.Tags.With("flag", "shielded"));
            }

            found = redirected ? tags.Union(_config.Tags.With("flag", "redirected")) : tags;
            _flagged[(plain, bits)] = found;
        }

        return found;
    }

    // What comes back keeps the hit's tags, but it is a reflection and the one reflecting does it.
    private TagSet Reflected(BattleUnit reflector, TagSet tags)
    {
        var registry = _config.Tags;
        var kept = new List<int>();
        for (var i = 0; i < registry.Tags.Count; i++)
        {
            var axis = registry.Tags[i].Axis;
            if (tags.Contains(i) && axis != "actor" && axis != "source" && axis != "weapon" && axis != "flag")
            {
                kept.Add(i);
            }
        }

        kept.AddRange(Common(reflector, null, "reflect", reflector.Summon is not null));
        return registry.Combine(kept);
    }
}
