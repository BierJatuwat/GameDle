using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A real fight in which one item is sure to do its work, for looking at its effect.</summary>
public sealed record ItemDemoResponse(string ItemId, string Source, int CasterId, int AtMs, BattleResponse Replay);

/// <summary>An item for the page to list. Problem says why there is nothing to see of it, or is null.</summary>
public sealed record ItemDemoEntry(string Id, string Name, string Slot, string? Problem);

/// <summary>
/// Dresses a character in the item as it could really be found, gives it what sets the item off, and tries
/// fights and seeds until the item works. No chance and no number of the item is touched.
/// </summary>
public sealed class ItemDemo
{
    private const ulong Seeds = 8;

    // Enough of it going off in one fight that there is something to watch.
    private const int Plenty = 2;

    private const string NothingToSee = "มีแต่ค่าพลังที่ติดตัว ไม่มีผลที่เกิดเป็นครั้งระหว่างสู้";

    private const string NeverWorked = "ไม่มีการจัดไฟต์ใดที่ทำให้ไอเทมนี้ทำงาน";

    // Weak ones to be killed, ones that last and hit gently, and ones that hit hard.
    private static readonly (string Enemy, int Count, int Hp, int Atk)[] Foes =
    {
        ("grunt", 6, 300000, 20000), ("grunt", 9, 6000, 10000), ("grunt", 6, 300000, 60000), ("brute", 3, 300000, 20000),
    };

    private readonly GameData _data;
    private readonly BattleService _battles;
    private readonly SkillDemo _skills;

    public ItemDemo(GameData data, BattleService battles)
    {
        _data = data;
        _battles = battles;
        _skills = new SkillDemo(data, battles);
    }

    public IEnumerable<ItemDemoEntry> Items =>
        _data.Items.Items.Select(i => new ItemDemoEntry(i.Id, i.Name, i.Slot, Works(i) ? null : NothingToSee));

    /// <summary>Whether it does something at a moment of the fight, by itself or as a full set.</summary>
    private bool Works(ItemDef item) =>
        item.Rows.Select(r => r.Effect).Concat(item.Powers).Any(Acts) || SetOf(item) is { } set && SetActs(set);

    private static bool Acts(ItemEffect effect) => effect is ItemTrigger or SkillGrant
        || effect is SkillPatchBonus { Patch.Copies: not null };

    private static bool SetActs(ItemSetDef set) => set.Bonuses.SelectMany(b => b.Effects)
        .Any(e => Acts(e) || e is RuleGrant { Rule: ItemRules.DetonateBurn });

    private ItemSetDef? SetOf(ItemDef item) => _data.Items.Sets.FirstOrDefault(s => s.Id == item.Set || s.Pieces.Contains(item.Id));

    public ItemDemoResponse? Run(string itemId, out string? problem)
    {
        var item = _data.Items.Find(itemId);
        problem = item is null ? "ไม่มีไอเทมนี้" : Works(item) ? null : NothingToSee;
        if (problem is not null)
        {
            return null;
        }

        var set = item!.Rows.Select(r => r.Effect).Concat(item.Powers).Any(Acts) ? null : SetOf(item);
        var worn = Dress(set is null ? new[] { item } : set.Pieces.Select(p => _data.Items.Find(p)!).ToArray());
        ItemDemoResponse? best = null;
        var most = 0;
        foreach (var build in Builds(item, set, worn))
        {
            // An enemy the game no longer has is passed over, not asked for.
            foreach (var (enemy, count, hp, atk) in Foes.Where(f => _data.Enemies.Any(e => e.Id == f.Enemy)))
            {
                for (ulong seed = 1; seed <= Seeds; seed++)
                {
                    if (Fight(build, enemy, count, hp, atk, seed, out problem) is not { } fought)
                    {
                        // The build itself will not do; no seed changes that.
                        goto next;
                    }

                    var at = Moments(item, set, fought.Result).ToList();
                    if (at.Count > most)
                    {
                        most = at.Count;
                        best = new ItemDemoResponse(
                            item.Id, at[0].Source, 1, at[0].T, _battles.Respond(fought.Input, fought.Result, fought.Party));
                    }

                    if (most >= Plenty)
                    {
                        problem = null;
                        return best;
                    }
                }
            }

            next: ;
        }

        problem = best is null ? NeverWorked : null;
        return best;
    }

    // Every time it worked, under the name the log and the page have for it.
    private static IEnumerable<(int T, string Source)> Moments(ItemDef item, ItemSetDef? set, BattleResult result)
    {
        var own = set is null ? "item:" + item.Id : "set:" + set.Id;
        var granted = item.Powers.OfType<SkillGrant>().Select(g => g.Skill.Id).ToHashSet();
        var copies = item.Powers.Concat(item.Rows.Select(r => r.Effect)).Any(e => e is SkillPatchBonus { Patch.Copies: not null });
        foreach (var e in result.Events)
        {
            switch (e)
            {
                case AutoCastEvent a when a.UnitId == 1 && (a.SkillId == own || a.SkillId.StartsWith(own + "/", StringComparison.Ordinal)
                    || copies && a.Reason == AutoCastReason.Copy):
                    yield return (a.T, a.SkillId);
                    break;
                case CastEvent c when c.UnitId == 1 && granted.Contains(c.SkillId):
                    yield return (c.T, c.SkillId);
                    break;
                case HealEvent h when h.UnitId == 1 && h.SourceId == own && granted.Count == 0:
                    yield return (h.T, h.SourceId);
                    break;
            }
        }
    }

    private IReadOnlyDictionary<string, ItemInstance> Dress(IEnumerable<ItemDef> items) => items.ToDictionary(
        item => Wearing.Positions(_data.Items).First(p => p.Slot.Id == item.Slot).Key, Piece);

    // As it would drop, drawn again until what there is to see is on it.
    private ItemInstance Piece(ItemDef item)
    {
        var wanted = item.Rows.Where(r => Acts(r.Effect)).Select(r => r.Id).ToList();
        for (ulong seed = 1; ; seed++)
        {
            var piece = ItemRoller.Roll(_data.Items, item, new Pcg32(seed), $"{item.Id}-{seed}");
            if (wanted.Count == 0 || piece.Rows.Any(r => wanted.Contains(r.RowId)) || seed > 200)
            {
                return piece;
            }
        }
    }

    // What sets it off: plain blows for most, else one skill at a time of those that could.
    private IEnumerable<CharacterBuild> Builds(ItemDef item, ItemSetDef? set, IReadOnlyDictionary<string, ItemInstance> worn)
    {
        CharacterBuild Worn(CharacterBuild build) => build with
        {
            Name = "demo", Equipment = worn, Weapon = null,
            Stats = Needed(worn.Values.Select(p => _data.Items.Find(p.DefId)!)),
        };

        if (set is not null)
        {
            // Two fires of one class, one to keep them burning and one to set it off; the smallest first, for
            // they leave the most to be seen of the set.
            var fires = _skills.Skills.Where(s => s.Tags.Contains("fire")).ToList();
            foreach (var pair in fires.SelectMany((a, i) => fires.Skip(i + 1).Select(b => new[] { a, b }))
                .Where(p => p[0].Classes[0].Class == p[1].Classes[0].Class)
                .OrderBy(p => p.Sum(s => s.Classes[0].UnlockLevel)))
            {
                // Some fires only keep burning once they are known well.
                var build = _skills.Build(pair);
                foreach (var known in _data.Combat.Progression.AwakeLevels.Take(1).Prepend(1))
                {
                    yield return Worn(build with
                    {
                        SkillLevels = build.SkillLevels
                            .Select(l => l.SkillId == pair[0].Id ? l with { Level = Math.Max(l.Level, known) } : l).ToList(),
                    });
                }
            }

            yield break;
        }

        var granted = item.Powers.OfType<SkillGrant>().Select(g => g.Skill).ToList();
        if (granted.Count > 0)
        {
            var plain = Bare(Attacking(AtkType.M).First());
            yield return Worn(plain with { Loadout = granted.Select(s => new LoadoutEntry(s.Id)).ToList() });
            yield break;
        }

        foreach (var patch in item.Powers.Concat(item.Rows.Select(r => r.Effect)).OfType<SkillPatchBonus>()
            .Where(p => p.Patch.Copies is not null))
        {
            foreach (var skill in _skills.Skills.Where(s => EquipmentRules.Selects(_data.Combat.Tags, patch.Skills, s)))
            {
                yield return Worn(_skills.Build(new[] { skill }));
            }

            yield break;
        }

        var triggers = item.Rows.Select(r => r.Effect).Concat(item.Powers).OfType<ItemTrigger>().Select(t => t.Trigger).ToList();
        if (!triggers.Any(t => t.On is "cast" or "healed" or "statusInflicted"))
        {
            foreach (var fighter in Attacking(AtkType.P).Take(2))
            {
                yield return Worn(Bare(fighter));
            }
        }

        // Those the item waits for by their tags come first; a healer for one that waits to be healed.
        bool Fits(SkillDef skill) => triggers.Any(t => t.On == "cast" && t.Filter is { } filter
                && _data.Combat.Tags.Compile(filter).Matches(EquipmentRules.SkillTags(_data.Combat.Tags, skill))
            || t.On == "healed" && skill.Category == SkillCategory.Heal
            || t.On == "statusInflicted" && skill.Category == SkillCategory.Control);
        foreach (var skill in _skills.Skills.OrderBy(s => Fits(s) ? 0 : 1))
        {
            yield return Worn(_skills.Build(new[] { skill }));
        }
    }

    // A demo wants a kind of class, not one in particular; the data lists them.
    private IEnumerable<ClassId> Attacking(AtkType atk) =>
        _data.ClassStats.Order.Where(c => _data.ClassStats.Classes[c].BasicAttackAtk == atk);

    private CharacterBuild Bare(ClassId of) => new(
        "demo", Enumerable.Repeat(of, _data.Combat.Progression.MaxClassLevel).ToList(),
        Array.Empty<SkillLevel>(), Array.Empty<LoadoutEntry>())
    {
        CharacterLevel = _data.Stats.MaxCharacterLevel,
    };

    private static StatAllocation Needed(IEnumerable<ItemDef> items)
    {
        var asked = items.SelectMany(i => i.Requires).ToList();
        int Of(StatId stat) => asked.Where(a => a.Key == stat).Select(a => a.Value).DefaultIfEmpty(0).Max();
        return new StatAllocation(
            Of(StatId.Str), Of(StatId.Agi), Of(StatId.Vit), Of(StatId.Int), Of(StatId.Dex), Of(StatId.Luk));
    }

    private (BattleInput Input, BattleResult Result, IReadOnlyList<Fielded> Party)? Fight(
        CharacterBuild build, string enemy, int count, int hp, int atk, ulong seed, out string? problem)
    {
        PartyMember Member(CharacterBuild of, int col, int row) =>
            new(null, col, row, JsonDocument.Parse(BuildJson.Write(of)).RootElement.Clone());
        var friend = Bare(Attacking(AtkType.P).First()) with { Name = "friend" };
        var party = _battles.Party(
            new[] { Member(build, 3, 3), Member(friend, 1, 2), Member(friend, 5, 2) }, out var fielded, out problem);
        if (party is null)
        {
            return null;
        }

        var encounter = new Encounter(1, "demo", "demo", "", new[]
        {
            new EncounterWave(0, new[] { new EncounterEnemy(enemy, count) { HpScaleBp = hp, AtkScaleBp = atk } }),
        });
        var input = new StageFactory(_data.Stage, _data.Enemies, _data.ClassStats.Common, _data.Combat)
            .CreateEncounter(encounter, 1, party, seed);
        return (input, BattleEngine.Run(input), fielded!);
    }
}
