using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Core;

/// <summary>Puts 1–4 characters, each alone or with a companion, into one side of a fight.</summary>
public static class PartySetup
{
    /// <summary>The most characters that may still bring companions (docs/shared/01).</summary>
    public const int MaxPartyWithCompanions = 2;

    /// <summary>
    /// Each member is a character's units as the character node builds them: the character first,
    /// then its companion if any.
    /// </summary>
    public static IReadOnlyList<UnitSpec> Combine(
        IReadOnlyList<IReadOnlyList<UnitSpec>> members, BoardConfig board)
    {
        if (members.Count < 1 || members.Count > ContentValidator.MaxParty)
        {
            throw new ArgumentException($"ปาร์ตี้ต้องมี 1–{ContentValidator.MaxParty} ตัว");
        }

        if (members.Count > MaxPartyWithCompanions && members.Any(m => m.Count > 1))
        {
            throw new ArgumentException($"ปาร์ตี้เกิน {MaxPartyWithCompanions} ตัว พาคู่หูไม่ได้");
        }

        var taken = new List<HexCell>();
        var party = new List<UnitSpec>();
        foreach (var member in members)
        {
            var cell = member[0].StartCell
                ?? throw new ArgumentException("ตัวละครทุกตัวต้องมีช่องยืน");
            if (!Inside(cell, board))
            {
                throw new ArgumentException($"ช่อง ({cell.Col},{cell.Row}) อยู่นอกฝั่งผู้เล่น");
            }

            if (taken.Contains(cell))
            {
                throw new ArgumentException($"ช่อง ({cell.Col},{cell.Row}) มีตัวละครยืนซ้ำ");
            }

            taken.Add(cell);
            party.Add(member[0]);
        }

        for (var owner = 0; owner < members.Count; owner++)
        {
            foreach (var companion in members[owner].Skip(1))
            {
                var wanted = companion.StartCell ?? members[owner][0].StartCell!.Value;
                var cell = !taken.Contains(wanted) && Inside(wanted, board) ? wanted : Nearest(wanted, taken, board);
                taken.Add(cell);
                party.Add(companion with
                {
                    StartCell = cell,
                    Companion = companion.Companion is { } link ? link with { Owner = owner } : null,
                });
            }
        }

        return party;
    }

    private static bool Inside(HexCell cell, BoardConfig board) =>
        cell.Col >= 0 && cell.Col < board.Cols && cell.Row >= 0 && cell.Row < board.PlayerRows;

    private static HexCell Nearest(HexCell wanted, List<HexCell> taken, BoardConfig board) =>
        Enumerable.Range(0, board.PlayerRows)
            .SelectMany(row => Enumerable.Range(0, board.Cols).Select(col => HexCell.FromOffset(col, row)))
            .Where(c => !taken.Contains(c))
            .OrderBy(c => c.DistanceTo(wanted))
            .First();
}
