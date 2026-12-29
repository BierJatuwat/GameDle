using System.Text.Json;
using IdleRpg.Core;
using IdleRpg.Data;

namespace IdleRpg.Web;

/// <summary>A piece as a build stores it.</summary>
public sealed record PreviewRow(string Row, int Position);

public sealed record PreviewPiece(string Item, int Tier, IReadOnlyList<int> Base, IReadOnlyList<PreviewRow> Rows);

/// <summary>What is struck: a game enemy at a stage, or numbers of one's own.</summary>
public sealed record PreviewTarget(
    string? Enemy = null, int Level = 1, int Hp = 1000, int Armor = 0, int MagicResist = 0, int EvasionBp = 0);

public sealed record PreviewAttack(string? Skill = null, PreviewTarget? Target = null);

/// <summary>Who strikes back: a game enemy at a stage, or a blow of one's own.</summary>
public sealed record PreviewDefence(
    string? Enemy = null, int Level = 1, string? Skill = null, int Damage = 100, string Type = "P");

/// <summary>
/// Position is the slot the piece goes to; with no piece the build stands as it is. Draft is an item that is not
/// in the game yet. Assume takes every "only while" as holding.
/// </summary>
public sealed record ItemPreviewRequest(
    JsonElement Build, string? Position = null, PreviewPiece? Piece = null, ItemDraft? Draft = null,
    PreviewAttack? Attack = null, PreviewDefence? Defence = null, bool Assume = false);

public sealed record Share(string Id, string Name, int Value);

/// <summary>Where the attack in a blow comes from.</summary>
public sealed record AtkSources(
    string Type, int Class, IReadOnlyList<Share> Items, string Stat, int StatPoints, int StatBp, int BeforeFight,
    IReadOnlyList<Share> FightFlat, IReadOnlyList<Share> FightPercent, int Total);

public sealed record Blow(
    string Source, string Name, bool OffHand, bool Periodic, int HitChanceBp, int CritChanceBp, DamageSteps Steps,
    int Low, int High, int Crit, long Average, AtkSources Atk, IReadOnlyList<Share> Dealt,
    IReadOnlyList<Share> Taken, IReadOnlyList<Share> CritChanceFrom, IReadOnlyList<Share> CritDamageFrom);

/// <summary>Average counts hit and critical chance. PerSecond is an estimate: no walking, no changing target.</summary>
public sealed record AttackReport(
    IReadOnlyList<Blow> Blows, long Average, long Least, long Most, int WaitMs, long PerSecond, ProbeUnit Target);

/// <summary>
/// One blow taken, from before armor to what is lost. Other is what bonuses take off before the roll; Rolled and
/// Armor are at the top of the roll; Taken is over the middle of it.
/// </summary>
public sealed record DefenceReport(
    IReadOnlyList<Blow> Blows, long Raw, long Other, long Rolled, long Armor, long Taken, int ReducedByArmorBp, int Points,
    int EvasionBp, int Hp, int Shield, long Hits, long EffectiveHp);

/// <summary>Counted says whether the sum above includes it; Note says why not, or when.</summary>
public sealed record EffectLine(string Source, string Text, bool Counted, string Note);

/// <summary>Something that only sometimes happens. Damage is of the times it does; Average is per use.</summary>
public sealed record ChanceLine(
    string Source, string Text, int ChanceBp, int CooldownMs, long? Damage, long? Average, string Note);

public sealed record SideReport(
    AttackReport? Attack, DefenceReport? Defence, IReadOnlyList<EffectLine> Effects,
    IReadOnlyList<ChanceLine> Chances, IReadOnlyList<string> Problems);

public sealed record ItemPreviewReport(
    SideReport Before, SideReport After, IReadOnlyList<Share> Skills, IReadOnlyList<Share> EnemySkills);

/// <summary>
/// What an item changes, worked out with the fight's own code. Nothing here has a damage formula of its own,
/// and nothing is written.
/// </summary>
public sealed class ItemPreview
{
    private static readonly string[] CountedStats =
    {
        "pAtk", "mAtk", "armor", "magicResist", "maxHp", "critChanceBp", "critDamageBp", "accuracyBp", "evasionBp",
        "attackIntervalMs", "attackSpeedBp", "cooldownBp", "damageDealtBp", "damageTakenBp",
    };

    private readonly GameData _data;
    private readonly IContentSource? _content;
    private readonly object _latest = new();
    private (string Key, GameData Data) _drafted;

    public ItemPreview(GameData data, IContentSource? content = null)
    {
        _data = data;
        _content = content;
    }

    public ItemPreviewReport? Run(ItemPreviewRequest request, out string? problem)
    {
        try
        {
            problem = null;
            var after = request.Draft is null ? _data : Drafted(request.Draft);
            var build = BuildJson.Read(request.Build.GetRawText());
            var changed = Put(after, build, request);
            var usable = new List<Share>();
            var theirs = new List<Share>();
            return new ItemPreviewReport(
                Evaluate(_data, build, request, usable, theirs), Evaluate(after, changed, request, usable, theirs),
                usable.DistinctBy(s => s.Id).ToList(), theirs.DistinctBy(s => s.Id).ToList());
        }
        catch (GameDataException e)
        {
            problem = e.Message;
        }
        catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is JsonException)
        {
            problem = e.Message;
        }

        return null;
    }

    // A draft is loaded whole, so that it is checked as the game would check it; the latest one is kept.
    private GameData Drafted(ItemDraft draft)
    {
        if (_content is null)
        {
            throw new ArgumentException("drafts cannot be tried here");
        }

        var key = draft.Definition.ToJsonString() + JsonSerializer.Serialize(draft.Numbers);
        lock (_latest)
        {
            if (_drafted.Key != key)
            {
                _drafted = (key, GameData.Load(new ItemDraftContent(_content, draft)));
            }

            return _drafted.Data;
        }
    }

    private static CharacterBuild Put(GameData data, CharacterBuild build, ItemPreviewRequest request)
    {
        if (request.Position is not { } position)
        {
            return build;
        }

        var equipment = build.Equipment.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        if (request.Piece is not { } piece)
        {
            equipment.Remove(position);
        }
        else
        {
            equipment[position] = new ItemInstance("preview", piece.Item)
            {
                Tier = piece.Tier,
                Base = piece.Base,
                Rows = piece.Rows.Select(r => new ItemRowRoll(r.Row, r.Position)).ToList(),
            };
        }

        return build with { Equipment = equipment };
    }

    private SideReport Evaluate(
        GameData data, CharacterBuild build, ItemPreviewRequest request, List<Share> usable, List<Share> theirs)
    {
        var scene = new Scene(data, build);
        var text = new ItemText(data);
        var attack = request.Attack ?? new PreviewAttack();
        var skill = scene.Hero.Skills.Any(s => s.Def.Id == attack.Skill && s.Def.Kind == SkillKind.Active)
            ? attack.Skill
            : null;
        usable.AddRange(scene.Hero.Skills.Where(s => s.Def.Kind == SkillKind.Active)
            .Select(s => new Share(s.Def.Id, s.Def.Name, s.Level)));

        var target = scene.Target(attack.Target ?? new PreviewTarget());
        var struck = scene.Probe(scene.Hero, target, skill, request.Assume);
        var blows = struck.Strikes.Select(s => scene.Tell(s, struck.Attacker)).ToList();

        var defence = request.Defence ?? new PreviewDefence();
        var attacker = scene.Attacker(defence);
        theirs.AddRange(attacker.Skills.Where(s => s.Def.Kind == SkillKind.Active)
            .Select(s => new Share(s.Def.Id, s.Def.Name, s.Level)));
        var theirSkill = attacker.Skills.Any(s => s.Def.Id == defence.Skill && s.Def.Kind == SkillKind.Active)
            ? defence.Skill
            : null;
        var taken = scene.Probe(attacker, scene.Hero, theirSkill, request.Assume);

        var effects = scene.Outfit.Effects.Sources
            .SelectMany(source => source.Effects.Select(e => new EffectLine(
                source.Name, text.Describe(e, source.Hand > 0), Counted(e, request.Assume, out var note), note)))
            .ToList();
        return new SideReport(
            Attacking(struck, blows), Defending(data, scene, taken), effects,
            Chances(scene, target, text, request.Assume),
            scene.Outfit.Problems.Select(p => p.Message).ToList());
    }

    private static bool Counted(ItemEffect effect, bool assume, out string note)
    {
        var counted = true;
        note = "";
        switch (effect)
        {
            case StatBonus or StatConvert or SkillLevelBonus:
                break;
            case FlatBonus f when !CountedStats.Contains(f.Stat):
                (counted, note) = (false, "ไม่เกี่ยวกับตัวเลขในแผงนี้");
                break;
            case FlatBonus:
                break;
            case ModifierBonus m when !CountedStats.Contains(m.Stat) && !m.Stat.StartsWith("elementDamageBp", StringComparison.Ordinal):
                (counted, note) = (false, "ยังคิดในแผงนี้ไม่ได้");
                break;
            case ModifierBonus m:
                note = m.Filter is null ? "" : "นับเมื่อท่าที่เลือกเข้าเงื่อนไขนี้";
                break;
            case ItemTrigger:
                (counted, note) = (false, "เกิดเป็นครั้งคราว ดูหัวข้อโอกาสเกิด");
                break;
            case SkillGrant:
                (counted, note) = (false, "ให้สกิล: เลือกสกิลนั้นเป็นท่าโจมตีเพื่อดูตัวเลข");
                break;
            case CapacityGrant:
                (counted, note) = (false, "ความจุไม่เปลี่ยนดาเมจต่อครั้ง");
                break;
            default:
                (counted, note) = (false, "ยังคิดในแผงนี้ไม่ได้");
                break;
        }

        if (effect.While is not null && effect is not ItemTrigger)
        {
            note = assume ? "สมมติว่าเข้าเงื่อนไข" : "นับเมื่อเข้าเงื่อนไข (หรือเปิด \"สมมติว่าจริง\")";
        }

        return counted;
    }

    private static AttackReport Attacking(ProbeResult result, IReadOnlyList<Blow> blows)
    {
        var direct = blows.Where(b => !b.Periodic).ToList();
        var average = blows.Sum(b => b.Average);
        return new AttackReport(
            blows, average, direct.Sum(b => (long)b.Low) + blows.Where(b => b.Periodic).Sum(b => (long)b.Low),
            blows.Sum(b => (long)b.Crit), result.WaitMs, result.WaitMs > 0 ? average * 1000 / result.WaitMs : 0,
            result.Target);
    }

    private static DefenceReport Defending(GameData data, Scene scene, ProbeResult result)
    {
        var blows = result.Strikes.Select(s => scene.Tell(s, result.Attacker)).ToList();
        var me = result.Target;
        var first = result.Strikes.Count > 0 ? result.Strikes[0] : null;
        var points = first is null ? me.Armor : first.Steps.Defense;
        var constant = data.Combat.ArmorConstant;
        long raw = result.Strikes.Sum(s => s.Steps.AfterSkill);
        long other = raw - result.Strikes.Sum(s => s.Steps.AfterTaken);
        long rolled = result.Strikes.Sum(s => s.Steps.AfterVariance);
        long armor = result.Strikes.Sum(s => s.Steps.AfterVariance - s.Steps.Result);
        long taken = result.Strikes.Sum(s => ((long)s.Low + s.High) / 2);
        return new DefenceReport(
            blows, raw, other, rolled, armor, taken,
            (int)((long)points * Bp.One / (constant + points)), points, me.EvasionBp, me.MaxHp, me.Shield,
            taken > 0 ? (me.MaxHp + (long)me.Shield + taken - 1) / taken : 0,
            (long)me.MaxHp * (constant + points) / constant);
    }

    private IReadOnlyList<ChanceLine> Chances(Scene scene, UnitSpec target, ItemText text, bool assume)
    {
        var lines = new List<ChanceLine>();
        foreach (var source in scene.Outfit.Effects.Sources)
        {
            foreach (var item in source.Effects.OfType<ItemTrigger>())
            {
                var trigger = item.Trigger;
                var chance = trigger.ChanceBp > 0 ? trigger.ChanceBp : item.Value > 0 ? item.Value : Bp.One;
                long? damage = null;
                var note = "ผลนี้ยังคิดเป็นตัวเลขไม่ได้";
                if (trigger.Effects.OfType<CastSkillEffect>().FirstOrDefault() is { } cast
                    && cast.Skill.Kind == SkillKind.Active && cast.Skill.Targeting is not null)
                {
                    var caster = scene.Hero with
                    {
                        Skills = scene.Hero.Skills.Where(s => s.Def.Id != cast.Skill.Id)
                            .Append(new EquippedSkill(cast.Skill, cast.Level)).ToList(),
                    };
                    var strikes = scene.Probe(caster, target, cast.Skill.Id, assume).Strikes;
                    damage = strikes.Sum(s => Expected(s));
                    note = strikes.Count == 0 ? "ไม่ทำดาเมจ" : "ค่าประมาณ: ความแรงเมื่อติด และเฉลี่ยต่อการตี";
                }

                lines.Add(new ChanceLine(
                    source.Name, text.Describe(item, source.Hand > 0), chance, trigger.InternalCooldownMs, damage,
                    damage * chance / Bp.One, note));
            }
        }

        foreach (var passive in scene.Hero.Skills.Where(s => s.Def.Kind == SkillKind.Passive
            && s.Def.Effects.OfType<TriggerEffect>().Any()))
        {
            var trigger = passive.Def.Effects.OfType<TriggerEffect>().First();
            lines.Add(new ChanceLine(
                passive.Def.Name, SkillText.Describe(passive.Def, passive.Level), trigger.ChanceBp,
                trigger.InternalCooldownMs, null, null, "ทำงานเป็นครั้งคราว ไม่รวมในดาเมจหลัก"));
        }

        // What a class's gauge adds comes once it fills, which one blow tried alone never does.
        foreach (var gauge in scene.Hero.Gauges)
        {
            lines.Add(new ChanceLine(
                gauge.Def.Class.ToString(), "กลไกเกจของอาชีพ (ผลเสริมเมื่อเกจเต็ม)", 0, 0, null, null,
                "ทำงานเมื่อเกจเต็ม ไม่รวมในดาเมจหลัก ในสนามจริงบางครั้งจึงแรงกว่านี้"));
        }

        return lines;
    }

    // Hit and critical chance over the middle of the roll. The middle of a critical is scaled from its top.
    private static long Expected(ProbeStrike s)
    {
        var normal = ((long)s.Low + s.High) / 2;
        var crit = s.Steps.Result > 0 ? s.Crit * normal / s.Steps.Result : s.Crit;
        var landed = (normal * (Bp.One - s.CritChanceBp) + crit * s.CritChanceBp) / Bp.One;
        return (landed * s.HitChanceBp + Bp.One / 2) / Bp.One;
    }

    /// <summary>A build, what it wears, and the board it is tried on.</summary>
    private sealed class Scene
    {
        private readonly GameData _data;
        private readonly CharacterBuild _build;
        private readonly IReadOnlyList<UnitSpec> _party;
        private readonly StageFactory _stages;
        private readonly Dictionary<string, string> _names;

        public Scene(GameData data, CharacterBuild build)
        {
            _data = data;
            _build = build;
            Outfit = Wearing.Of(data.Items, build, data.Skills);
            var units = new UnitFactory(
                data.Skills, data.ClassStats, data.ClassTiers, data.Combat, new BaseStatCalculator(data.ClassStats),
                data.Companions, data.Stats, data.Weapons);
            var cell = build.StartCell ?? HexCell.FromOffset(3, 1);
            var named = string.IsNullOrWhiteSpace(build.Name) ? build with { Name = "hero" } : build;
            _party = units.CreateParty(named, cell, Outfit.Effects);
            _stages = new StageFactory(data.Stage, data.Enemies, data.ClassStats.Common, data.Combat);
            _names = data.Skills.Concat(data.ItemSkills).ToDictionary(s => s.Id, s => s.Name);
        }

        public Outfit Outfit { get; }

        public UnitSpec Hero => _party[0];

        public UnitSpec Target(PreviewTarget target) => target.Enemy is { } id
            ? _stages.EnemyAtLevel(id, StageFactory.ClampLevel(target.Level))
            : Dummy("เป้า", Math.Max(1, target.Hp), 0, target.Armor, target.MagicResist, target.EvasionBp, AtkType.P);

        public UnitSpec Attacker(PreviewDefence defence) => defence.Enemy is { } id
            ? _stages.EnemyAtLevel(id, StageFactory.ClampLevel(defence.Level))
            // The number asked for is the blow before armor, and a basic attack is only a share of the attack.
            : Dummy(
                "ผู้โจมตี", 1000,
                (int)((Math.Clamp(defence.Damage, 0, 1_000_000) * (long)Bp.One + _data.Combat.BasicAttackBp - 1)
                    / _data.Combat.BasicAttackBp),
                0, 0, 0, defence.Type == "M" ? AtkType.M : AtkType.P);

        /// <summary>The first strikes the second, a few hexes apart, with the rest of the party beside.</summary>
        public ProbeResult Probe(UnitSpec striker, UnitSpec struck, string? skill, bool assume)
        {
            var ally = striker.Side == Side.Player ? striker : struck;
            var home = ally.StartCell!.Value;
            var others = _party.Skip(1).ToList();
            var reach = Math.Clamp(striker.Stats.AttackRange, 1, 3);
            var cells =
                from row in Enumerable.Range(0, _data.Combat.Board.Rows)
                from col in Enumerable.Range(0, _data.Combat.Board.Cols)
                let cell = HexCell.FromOffset(col, row)
                where cell != home && others.All(o => o.StartCell != cell)
                orderby Math.Abs(cell.DistanceTo(home) - reach), row descending, col
                select cell;
            var away = cells.First();
            var first = striker.Side == Side.Player ? striker with { StartCell = home } : striker with { StartCell = away };
            var second = struck.Side == Side.Player ? struck with { StartCell = home } : struck with { StartCell = away };
            var input = new BattleInput(
                _data.Combat, new[] { first, second }.Concat(others).ToList(), Array.Empty<UnitSpec>(),
                _data.Stage.SpawnRows, _data.Stage.MaxEnemiesOnBoard, 1);
            return DamageProbe.Run(input, skill, assume);
        }

        public Blow Tell(ProbeStrike strike, ProbeUnit striker) => new(
            strike.SourceId, Name(strike.SourceId), strike.OffHand, strike.Periodic, strike.HitChanceBp,
            strike.CritChanceBp, strike.Steps, strike.Low, strike.High, strike.Crit, Expected(strike), Atk(strike),
            Shares(strike.Dealt), Shares(strike.Taken), Shares(strike.CritChance), Shares(strike.CritDamage));

        // Only the hero's attack has parts to tell; an enemy's is its own number.
        private AtkSources Atk(ProbeStrike strike)
        {
            var magic = strike.Type == AtkType.M;
            var name = magic ? ItemStats.MAtk : ItemStats.PAtk;
            var worn = EquipmentRules.Worn(_build, Outfit.Effects);
            var classStats = new BaseStatCalculator(_data.ClassStats).Calculate(worn.ClassLevels);
            var from = EquipmentRules.Attack(
                Outfit.Effects, name, magic ? StatId.Int : WeaponRules.Held(_data.Weapons, worn)?.PAtkStat ?? StatId.Str);
            var items = Outfit.Effects.Sources
                .SelectMany(s => s.Effects.OfType<FlatBonus>()
                    .Where(f => f.Stat == name && f.While is null)
                    .Select(f => new Share(s.Id, s.Name, f.Value)))
                .ToList();
            return new AtkSources(
                magic ? "M" : "P", magic ? classStats.MAtk : classStats.PAtk, items,
                from.ToString().ToUpperInvariant(), worn.Stats.Of(from),
                StatRules.AtkBp(_data.Stats, worn.Stats, name, from), magic ? Hero.Stats.MAtk : Hero.Stats.PAtk,
                Shares(strike.AtkFlat), Shares(strike.AtkPercent), strike.Steps.Atk);
        }

        private IReadOnlyList<Share> Shares(IReadOnlyList<ProbeBonus> bonuses) =>
            bonuses.Select(b => new Share(b.SourceId, Name(b.SourceId), b.ValueBp)).ToList();

        private string Name(string source) =>
            _names.TryGetValue(source, out var name) ? name
            : Outfit.Effects.Sources.FirstOrDefault(s => s.Id == source) is { } worn ? worn.Name
            : source == "basic" ? "ตีธรรมดา"
            : source;

        private static UnitSpec Dummy(
            string name, int hp, int attack, int armor, int resist, int evasion, AtkType type) => new(
            Side.Enemy, name,
            new UnitStats(hp, attack, attack, Bp.One, evasion, armor, resist, 0, Bp.One, 1, 1000, 500),
            Behavior.Frontline, type, Array.Empty<UnitTag>());
    }
}
