using IdleRpg.Core;

namespace IdleRpg.Web;

/// <summary>Damage is the event amount: before shields, including overkill.</summary>
public sealed record SourceSummary(string Source, int Uses, int Hits, long Damage);

public sealed record DamageTakenSummary(string Attacker, string Source, int Hits, long Damage, long Absorbed);

public sealed record DeathSummary(int T, int UnitId, string Name, string? Attacker, string? Source, int Amount);

/// <summary>Reason is cooldown, condition or notReached.</summary>
public sealed record UnusedSkill(string Skill, string Reason, int Cooldown, int Condition);

public sealed record BattleSummary(
    IReadOnlyList<SourceSummary> Dealt,
    IReadOnlyList<DamageTakenSummary> Taken,
    IReadOnlyList<DeathSummary> Deaths,
    IReadOnlyList<UnusedSkill> Unused)
{
    /// <summary>Totals for the player's units, from the event log.</summary>
    public static BattleSummary From(BattleResult result)
    {
        var names = new Dictionary<int, string>();
        var players = new HashSet<int>();
        var uses = new Dictionary<string, int>(StringComparer.Ordinal);
        var hits = new Dictionary<string, (int Count, long Damage)>(StringComparer.Ordinal);
        var taken = new Dictionary<(string Attacker, string Source), (int Count, long Damage, long Absorbed)>();
        var lastHit = new Dictionary<int, DamageEvent>();
        var deaths = new List<DeathSummary>();

        void Use(string source) => uses[source] = uses.GetValueOrDefault(source) + 1;

        foreach (var e in result.Events)
        {
            switch (e)
            {
                case SpawnEvent spawn:
                    names[spawn.UnitId] = spawn.Name;
                    if (spawn.Side == Side.Player)
                    {
                        players.Add(spawn.UnitId);
                    }

                    break;
                case BasicAttackEvent attack when players.Contains(attack.UnitId):
                    Use("basic");
                    break;
                case CastEvent cast when players.Contains(cast.UnitId):
                    Use(cast.SkillId);
                    break;
                // Under the item's own name, so it is no use of the player's skill. A copy belongs to its first.
                case AutoCastEvent { Reason: AutoCastReason.Item } sent when players.Contains(sent.UnitId):
                    Use(sent.SkillId);
                    break;
                case GaugeUseEvent gauge when players.Contains(gauge.UnitId):
                    Use(gauge.UseId);
                    break;
                case DamageEvent hit:
                    if (players.Contains(hit.UnitId) && !players.Contains(hit.TargetId))
                    {
                        var dealt = hits.GetValueOrDefault(hit.SourceId);
                        hits[hit.SourceId] = (dealt.Count + 1, dealt.Damage + hit.Amount);
                    }

                    if (players.Contains(hit.TargetId))
                    {
                        lastHit[hit.TargetId] = hit;
                        var key = (names[hit.UnitId], hit.SourceId);
                        var got = taken.GetValueOrDefault(key);
                        taken[key] = (got.Count + 1, got.Damage + hit.Amount, got.Absorbed + hit.Absorbed);
                    }

                    break;
                case DeathEvent death when players.Contains(death.UnitId):
                    var last = lastHit.GetValueOrDefault(death.UnitId);
                    deaths.Add(new DeathSummary(
                        death.T, death.UnitId, names[death.UnitId], last is null ? null : names[last.UnitId],
                        last?.SourceId, last?.Amount ?? 0));
                    break;
            }
        }

        var sources = uses.Keys.Union(hits.Keys)
            .Select(s => new SourceSummary(
                s, uses.GetValueOrDefault(s), hits.GetValueOrDefault(s).Count, hits.GetValueOrDefault(s).Damage))
            .OrderByDescending(s => s.Damage).ThenBy(s => s.Source, StringComparer.Ordinal)
            .ToList();
        var received = taken
            .Select(p => new DamageTakenSummary(
                p.Key.Attacker, p.Key.Source, p.Value.Count, p.Value.Damage, p.Value.Absorbed))
            .OrderByDescending(t => t.Damage).ThenBy(t => t.Attacker, StringComparer.Ordinal)
            .ThenBy(t => t.Source, StringComparer.Ordinal)
            .ToList();
        var unused = result.SkillBlocks
            .Where(b => players.Contains(b.UnitId) && !uses.ContainsKey(b.SkillId))
            .Select(b => new UnusedSkill(b.SkillId, Reason(b), b.Cooldown, b.Condition))
            .ToList();
        return new BattleSummary(sources, received, deaths, unused);
    }

    // The most frequent reason.
    private static string Reason(SkillBlockStats b)
    {
        var most = Math.Max(b.Cooldown, b.Condition);
        return most == 0 ? "notReached" : most == b.Condition ? "condition" : "cooldown";
    }
}
