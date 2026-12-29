using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

public sealed record Choice(string Id, string Name);

public sealed record ListedRow(string Group, string GroupName, string Text);

public sealed record SetPiece(string Id, string Name);

public sealed record ListedSet(string Id, string Name, IReadOnlyList<SetPiece> Pieces, IReadOnlyList<BonusReport> Bonuses);

/// <summary>
/// One item as the list page shows and filters it. Facets maps a filter to the choices this item answers to;
/// Search is every word it can be found by, in lower case.
/// </summary>
public sealed record ListedItem(
    string Id, string Name, string Description, Choice Kind, Choice Slot, string? Weapon,
    IReadOnlyList<string> Requires, int RequiredPoints, IReadOnlyList<string> Base, IReadOnlyList<ListedRow> Rows,
    IReadOnlyList<string> Powers, ListedSet? Set, IReadOnlyDictionary<string, IReadOnlyList<string>> Facets,
    string Search);

public sealed record Facet(string Id, string Name, IReadOnlyList<Choice> Choices);

public sealed record ItemListReport(IReadOnlyList<Facet> Facets, IReadOnlyList<ListedItem> Items);

/// <summary>Every item of the game, with the choices the page may filter by. All of it is read from the data.</summary>
public sealed class ItemList
{
    private const string Kind = "kind", Slot = "slot", Weapon = "weapon", Set = "set", Need = "req", Gives = "gives",
        Skill = "skill";

    private readonly GameData _data;
    private readonly ItemText _text;

    public ItemList(GameData data)
    {
        _data = data;
        _text = new ItemText(data);
    }

    public ItemListReport All()
    {
        var names = new Dictionary<(string Facet, string Id), string>();
        var items = _data.Items.Items.Select(i => Listed(i, names)).ToList();

        // Choices stand in the order the data lists them, then by first appearance.
        var order = _data.Items.Kinds.Select(k => (Kind, k.Id))
            .Concat(_data.Items.Slots.Select(s => (Slot, s.Id)))
            .Concat(_data.Weapons.Select(w => (Weapon, w.Id)))
            .Concat(_data.Items.Sets.Select(s => (Set, s.Id)))
            .Concat(Enum.GetValues<StatId>().Select(s => (Need, s.ToString().ToLowerInvariant())))
            .ToList();
        var facets = new[]
            {
                (Kind, "ประเภท"), (Slot, "ช่อง"), (Weapon, "ชนิดอาวุธ"), (Set, "ชุด"), (Need, "stat ที่ต้องใช้"),
                (Gives, "สิ่งที่ให้"), (Skill, "สกิลที่เกี่ยวข้อง"),
            }
            .Select(f => new Facet(
                f.Item1, f.Item2,
                names.Where(n => n.Key.Facet == f.Item1)
                    .OrderBy(n => order.IndexOf((n.Key.Facet, n.Key.Id)) is var at && at < 0 ? int.MaxValue : at)
                    .ThenBy(n => n.Value, StringComparer.Ordinal)
                    .Select(n => new Choice(n.Key.Id, n.Value))
                    .ToList()))
            .Where(f => f.Choices.Count > 0)
            .ToList();

        return new ItemListReport(facets, items);
    }

    /// <summary>
    /// The items this build could put on, each tried alone in a position of its slot beside what is already worn.
    /// Asked for one position, only what could go there counts.
    /// </summary>
    public IReadOnlyList<string> Wearable(CharacterBuild build, string? position = null)
    {
        var positions = Wearing.Positions(_data.Items).Where(p => position is null || p.Key == position).ToList();
        return _data.Items.Items
            .Where(item => positions.Where(p => p.Slot.Id == item.Slot || (p.Slot.TakesSecondWeapon && item.Weapon != null)).Any(p =>
            {
                var worn = new Dictionary<string, ItemInstance>(build.Equipment, StringComparer.Ordinal)
                {
                    [p.Key] = ItemRoller.Roll(_data.Items, item, new Pcg32(1), "try"),
                };
                return Wearing.Of(_data.Items, build with { Equipment = worn }, _data.Skills).Problems.All(x => x.Key != p.Key);
            }))
            .Select(i => i.Id)
            .ToList();
    }

    private ListedItem Listed(ItemDef item, Dictionary<(string, string), string> names)
    {
        var facets = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Answers(string facet, string id, string name)
        {
            names[(facet, id)] = name;
            if (!facets.TryGetValue(facet, out var list))
            {
                facets[facet] = list = new List<string>();
            }

            if (!list.Contains(id))
            {
                list.Add(id);
            }
        }

        var kind = _data.Items.Kinds.First(k => k.Id == item.Kind);
        var slot = _data.Items.Slots.First(s => s.Id == item.Slot);
        var weapon = _data.Weapons.FirstOrDefault(w => w.Id == item.Weapon);
        var set = _data.Items.Sets.FirstOrDefault(s => s.Id == item.Set);
        Answers(Kind, kind.Id, kind.Name);
        Answers(Slot, slot.Id, slot.Name);
        if (weapon is not null)
        {
            Answers(Weapon, weapon.Id, weapon.Name);
        }

        if (set is not null)
        {
            Answers(Set, set.Id, set.Name);
        }

        foreach (var need in item.Requires.Keys)
        {
            Answers(Need, need.ToString().ToLowerInvariant(), need.ToString().ToUpperInvariant());
        }

        if (item.Requires.Count == 0)
        {
            Answers(Need, "none", "ไม่ต้องใช้");
        }

        var effects = item.Base.Concat(item.Powers).Concat(item.Rows.Select(r => r.Effect))
            .Concat(set?.Bonuses.SelectMany(b => b.Effects) ?? Enumerable.Empty<ItemEffect>())
            .ToList();
        foreach (var effect in effects)
        {
            Sort(effect, Answers);
        }

        var rows = item.Rows
            .Select(r => new ListedRow(
                r.Group, _data.Items.Groups.First(g => g.Id == r.Group).Name, _text.Range(r, item.Weapon != null)))
            .ToList();
        var listedSet = set is null ? null : new ListedSet(
            set.Id, set.Name,
            set.Pieces.Select(id => new SetPiece(id, _data.Items.Find(id)?.Name ?? id)).ToList(),
            set.Bonuses.OrderBy(b => b.Count)
                .Select(b => new BonusReport(b.Count, false, b.Effects.Select(e => _text.Describe(e)).ToList()))
                .ToList());
        var described = item.Base.Select(e => _text.Describe(e)).ToList();
        var powers = item.Powers.Select(e => _text.Describe(e, item.Weapon != null)).ToList();
        var words = new[] { item.Name, item.Id, item.Description, set?.Name, weapon?.Name }
            .Concat(described).Concat(powers).Concat(rows.Select(r => r.Text))
            .Concat(listedSet?.Bonuses.SelectMany(b => b.Text) ?? Enumerable.Empty<string>())
            .Concat(facets.GetValueOrDefault(Skill)?.Select(id => names[(Skill, id)]) ?? Enumerable.Empty<string>())
            .Where(w => !string.IsNullOrEmpty(w));

        return new ListedItem(
            item.Id, item.Name, item.Description, new Choice(kind.Id, kind.Name), new Choice(slot.Id, slot.Name),
            weapon is null ? null : $"{weapon.Name} · {SkillText.Weapon(weapon)}",
            item.Requires.OrderBy(r => r.Key).Select(r => $"{r.Key.ToString().ToUpperInvariant()} {r.Value}").ToList(),
            item.Requires.Values.Sum(), described, rows, powers, listedSet,
            facets.ToDictionary(f => f.Key, f => (IReadOnlyList<string>)f.Value),
            string.Join(" \n ", words).ToLowerInvariant());
    }

    // What an effect counts as giving, and which skills it has to do with.
    private void Sort(ItemEffect effect, Action<string, string, string> answers)
    {
        var skills = _data.Skills.Concat(_data.ItemSkills);
        void Named(SkillDef skill) => answers(Skill, skill.Id, skill.Name);
        void Picked(SkillSelector selector)
        {
            foreach (var skill in skills.Where(s => EquipmentRules.Selects(_data.Combat.Tags, selector, s)))
            {
                Named(skill);
            }
        }

        switch (effect)
        {
            case StatBonus stat:
                var name = stat.Stat.ToString().ToUpperInvariant();
                answers(Gives, "stat-" + name, "Stat " + name);
                break;
            case ModifierBonus { Stat: "damageDealtBp" } damage:
                if (damage.Filter is null)
                {
                    answers(Gives, "damage", "ดาเมจ");
                    break;
                }

                foreach (var tag in damage.Filter.All.Concat(damage.Filter.Any))
                {
                    answers(Gives, "damage-" + tag, "ดาเมจ: " + _text.TagName(tag));
                }

                break;
            case SkillLevelBonus level:
                answers(Gives, "level", "+เลเวลสกิล");
                Picked(level.Skills);
                break;
            case SkillPatchBonus patch:
                Picked(patch.Skills);
                break;
            case SkillGrant grant:
                Named(grant.Skill);
                break;
            case CapacityGrant:
                answers(Gives, "capacity", "ความจุ");
                break;
            case ItemTrigger trigger:
                answers(Gives, "trigger", "ผลที่ติดเอง");
                foreach (var cast in trigger.Trigger.Effects.OfType<CastSkillEffect>())
                {
                    Named(cast.Skill);
                }

                break;
        }
    }
}
