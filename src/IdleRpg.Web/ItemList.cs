using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record ListOption(string Id, string Name);

/// <summary>One filter of the items page. Options come out in the order the data writes them.</summary>
public sealed record ListFilter(string Key, string Name, IReadOnlyList<ListOption> Options);

public sealed record ListRowGroup(string Id, string Name, IReadOnlyList<string> Text);

public sealed record ListBonus(int Count, IReadOnlyList<string> Text);

public sealed record ListSet(string Name, IReadOnlyList<string> Pieces, IReadOnlyList<ListBonus> Bonuses);

public sealed record ListSkill(string Name, string Text);

/// <summary>A card. Values holds, for each filter key, the options this item answers to.</summary>
public sealed record ListItem(
    string Id, string Name, string Description, string Kind, string Slot, string? Weapon,
    IReadOnlyList<string> Requires, int Required, IReadOnlyList<string> Base, IReadOnlyList<ListRowGroup> Rows,
    IReadOnlyList<string> Powers, ListSet? Set, IReadOnlyList<ListSkill> OwnSkills,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Values, string Search);

public sealed record ItemListReport(IReadOnlyList<ListFilter> Filters, IReadOnlyList<ListItem> Items);

/// <summary>Everything the items page shows, built from the data so that a new item needs nothing here.</summary>
public sealed class ItemList
{
    private const string NoStat = "none";

    private static readonly ListOption[] Gives =
    {
        new("stat", "stat"), new("tagDamage", "ดาเมจตาม tag"), new("skillLevel", "+เลเวลสกิล"),
        new("skill", "ให้หรือเปลี่ยนสกิล"), new("proc", "ผลที่ติดเอง"), new("capacity", "ความจุ"),
    };

    private readonly GameData _data;
    private readonly ItemText _text;
    private readonly IReadOnlyList<SkillDef> _skills;

    public ItemList(GameData data)
    {
        _data = data;
        _text = new ItemText(data);
        _skills = data.Skills.Concat(data.ItemSkills).ToList();
    }

    public ItemListReport Report()
    {
        var items = _data.Items.Items.Select(Card).ToList();
        ListFilter Filter(string key, string name, IEnumerable<ListOption> options) => new(
            key, name, options.Where(o => items.Any(i => i.Values[key].Contains(o.Id))).ToList());

        var catalog = _data.Items;
        return new ItemListReport(
            new[]
            {
                Filter("kind", "ประเภท", catalog.Kinds.Select(k => new ListOption(k.Id, k.Name))),
                Filter("slot", "ช่อง", catalog.Slots.Select(s => new ListOption(s.Id, s.Name))),
                Filter("weapon", "ชนิดอาวุธ", _data.Weapons.Select(w => new ListOption(w.Id, w.Name))),
                Filter("set", "ชุด", catalog.Sets.Select(s => new ListOption(s.Id, s.Name))),
                Filter("stat", "stat ที่ต้องใช้", Enum.GetValues<StatId>()
                    .Select(s => new ListOption(Id(s), Id(s).ToUpperInvariant()))
                    .Append(new ListOption(NoStat, "ไม่ต้องใช้"))),
                Filter("gives", "สิ่งที่ให้", Gives),
                Filter("skill", "สกิลที่เกี่ยวข้อง", _skills.Select(s => new ListOption(s.Id, s.Name))),
            },
            items);
    }

    /// <summary>
    /// The items the build can wear in a position, or in any position when none is named. Wearing decides;
    /// the piece is tried on over what the build already wears.
    /// </summary>
    public IReadOnlyList<string> Wearable(CharacterBuild build, string? position)
    {
        var positions = Wearing.Positions(_data.Items).Select(p => p.Key)
            .Where(k => position is null || k == position)
            .ToList();
        return _data.Items.Items
            .Where(item => positions.Any(key =>
            {
                var piece = ItemRoller.Roll(_data.Items, item, new Pcg32(0), "try-" + item.Id);
                var worn = build.Equipment.ToDictionary(e => e.Key, e => e.Value);
                worn[key] = piece;
                // The same piece already worn elsewhere would answer for this one.
                foreach (var other in worn.Where(e => e.Key != key && e.Value.DefId == item.Id).Select(e => e.Key).ToList())
                {
                    worn.Remove(other);
                }

                return Wearing.Of(_data.Items, build with { Equipment = worn }).Items.Any(w => w.Key == key && w.Usable);
            }))
            .Select(i => i.Id)
            .ToList();
    }

    private ListItem Card(ItemDef item)
    {
        var catalog = _data.Items;
        var kind = catalog.Kinds.First(k => k.Id == item.Kind);
        var slot = catalog.Slots.First(s => s.Id == item.Slot);
        var weapon = _data.Weapons.FirstOrDefault(w => w.Id == item.Weapon);
        var set = catalog.Sets.FirstOrDefault(s => s.Id == item.Set);
        var heavy = slot.HoldsWeapon && Wearing.TwoHanded(catalog, item);
        var last = ItemInstance.Positions - 1;

        var bases = item.Base
            .Select(e => Span(ItemValues.Base(catalog.Rolls, e, 0), ItemValues.Base(catalog.Rolls, e, last)))
            .ToList();
        var rows = catalog.Groups
            .Select(g => new ListRowGroup(g.Id, g.Name, item.Rows.Where(r => r.Group == g.Id)
                .Select(r => Span(ItemValues.Row(catalog, r, 0, heavy), ItemValues.Row(catalog, r, last, heavy)))
                .ToList()))
            .Where(g => g.Text.Count > 0)
            .ToList();
        var powers = item.Powers.Select(_text.Describe).ToList();
        var bonuses = set?.Bonuses.OrderBy(b => b.Count)
            .Select(b => new ListBonus(b.Count, b.Effects.Select(_text.Describe).ToList()))
            .ToList();
        var setReport = set is null
            ? null
            : new ListSet(set.Name, set.Pieces.Select(p => catalog.Find(p)?.Name ?? p).ToList(), bonuses!);

        var own = item.Base.Concat(item.Powers).Concat(item.Rows.Select(r => r.Effect)).ToList();
        var related = own.Concat(set?.Bonuses.SelectMany(b => b.Effects) ?? Enumerable.Empty<ItemEffect>())
            .SelectMany(Related)
            .Distinct()
            .ToList();
        var granted = own.OfType<SkillGrant>()
            .Select(g => new ListSkill(g.Skill.Name, SkillText.Describe(g.Skill, 1)))
            .ToList();
        var requires = item.Requires.OrderBy(r => r.Key).ToList();

        var values = new Dictionary<string, IReadOnlyList<string>>
        {
            ["kind"] = new[] { item.Kind },
            ["slot"] = new[] { item.Slot },
            ["weapon"] = weapon is null ? Array.Empty<string>() : new[] { weapon.Id },
            ["set"] = set is null ? Array.Empty<string>() : new[] { set.Id },
            ["stat"] = requires.Count == 0 ? new[] { NoStat } : requires.Select(r => Id(r.Key)).ToArray(),
            ["gives"] = own.Select(Given).Distinct().ToList(),
            ["skill"] = related.Select(s => s.Id).ToList(),
        };

        var search = new[] { item.Name, item.Description, kind.Name, slot.Name, weapon?.Name, set?.Name }
            .Concat(related.Select(s => s.Name))
            .Concat(bases)
            .Concat(rows.SelectMany(g => g.Text))
            .Concat(powers)
            .Concat(bonuses?.SelectMany(b => b.Text) ?? Enumerable.Empty<string>())
            .Concat(granted.Select(g => g.Text));

        return new ListItem(
            item.Id, item.Name, item.Description, kind.Name, slot.Name,
            weapon is null ? null : $"{weapon.Name} · {SkillText.Weapon(weapon)}",
            requires.Select(r => $"{Id(r.Key).ToUpperInvariant()} {r.Value}").ToList(),
            requires.Sum(r => r.Value), bases, rows, powers, setReport, granted, values,
            string.Join("\n", search.Where(s => !string.IsNullOrEmpty(s))).ToLowerInvariant());
    }

    private string Span(ItemEffect low, ItemEffect high)
    {
        var from = _text.Describe(low);
        var to = _text.Describe(high);
        return from == to ? from : $"{from} ถึง {to}";
    }

    /// <summary>The skills an effect strengthens, changes, gives or casts.</summary>
    private IEnumerable<SkillDef> Related(ItemEffect effect)
    {
        IEnumerable<SkillDef> Picked(SkillSelector selector) =>
            _skills.Where(s => EquipmentRules.Selects(_data.Combat.Tags, selector, s));

        return effect switch
        {
            SkillLevelBonus l => Picked(l.Skills),
            SkillPatchBonus p => Picked(p.Skills),
            SkillGrant g => _skills.Where(s => s.Id == g.Skill.Id),
            ItemTrigger t => t.Trigger.Effects.OfType<CastSkillEffect>()
                .SelectMany(c => _skills.Where(s => s.Id == c.Skill.Id)),
            _ => Enumerable.Empty<SkillDef>(),
        };
    }

    private static string Given(ItemEffect effect) => effect switch
    {
        ModifierBonus { Stat: "damageDealtBp", Filter: not null } => "tagDamage",
        SkillLevelBonus => "skillLevel",
        SkillGrant or SkillPatchBonus => "skill",
        ItemTrigger or RuleGrant => "proc",
        CapacityGrant => "capacity",
        _ => "stat",
    };

    private static string Id(StatId stat) => stat.ToString().ToLowerInvariant();
}
