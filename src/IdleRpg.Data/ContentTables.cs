using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Data;

/// <summary>The only types a column has, each one of PostgreSQL's.</summary>
public enum ColumnType { Text, Integer, Bigint, Boolean, Jsonb }

public sealed class Column
{
    public Column(string name, ColumnType type)
    {
        Name = name;
        Type = type;
    }

    public string Name { get; }

    public ColumnType Type { get; }
}

/// <summary>One table: its columns and its rows, each row's values in column order. Null is no value.</summary>
public sealed class Table
{
    private readonly List<object?[]> _rows = new List<object?[]>();

    internal Table(string name, IReadOnlyList<Column> columns)
    {
        Name = name;
        Columns = columns;
    }

    public string Name { get; }

    public IReadOnlyList<Column> Columns { get; }

    public IReadOnlyList<object?[]> Rows => _rows;

    public object? Value(object?[] row, string column)
    {
        for (var i = 0; i < Columns.Count; i++)
        {
            if (Columns[i].Name == column)
            {
                return row[i];
            }
        }

        throw new ArgumentException($"{Name} has no column {column}");
    }

    internal void Add(params object?[] values)
    {
        if (values.Length != Columns.Count)
        {
            throw new ArgumentException($"{Name} takes {Columns.Count} values");
        }

        _rows.Add(values);
    }
}

/// <summary>
/// The game data as database tables. Every table starts with content_version. A document's whole text is
/// rebuilt from the jsonb bodies (docs/shared/11-database-plan.md); the other columns and the child tables
/// are there to be searched.
/// </summary>
public sealed class ContentTables
{
    private const ColumnType Text = ColumnType.Text;
    private const ColumnType Number = ColumnType.Integer;
    private const ColumnType Flag = ColumnType.Boolean;
    private const ColumnType Json = ColumnType.Jsonb;

    private readonly List<Table> _tables = new List<Table>();

    internal ContentTables(string contentVersion)
    {
        ContentVersion = contentVersion;

        // shape says where the text of a document is: "object" in body here, "entity" in the one row of its
        // table, "list" in the rows of its table by position, "balance" in balance_numbers.
        Make("documents", ("document", Text), ("shape", Text), ("body", Json));
        Make("balance_numbers", ("document", Text), ("position", Number), ("id", Text), ("param", Text),
            ("base", Number), ("per_level", Number), ("unit", Text));

        Entity("skills", ("name", Text), ("kind", Text), ("category", Text), ("max_level", Number));
        Make("skill_classes", ("skill_id", Text), ("class", Text), ("unlock_level", Number));
        Make("skill_tags", ("skill_id", Text), ("tag", Text));

        Entity("items", ("name", Text), ("kind", Text), ("slot", Text), ("weapon", Text), ("set_id", Text));
        Make("item_requirements", ("item_id", Text), ("stat", Text), ("value", Number));
        Make("item_rows", ("item_id", Text), ("row_id", Text), ("group_id", Text));
        Make("item_skills", ("item_id", Text), ("skill_id", Text));
        Make("item_tags", ("item_id", Text), ("tag", Text));

        Entity("item_sets", ("name", Text));
        Make("item_set_pieces", ("set_id", Text), ("item_id", Text));
        Entity("item_slots", ("name", Text), ("positions", Number));
        Entity("item_kinds", ("name", Text));
        Entity("item_tiers", ("row_count", Number), ("chance_bp", Number));
        Entity("item_groups", ("name", Text), ("weight", Number));

        Entity("weapons", ("name", Text), ("group_id", Text), ("two_handed", Flag), ("item_only", Flag));
        Entity("enemies", ("name", Text), ("behavior", Text));
        Make("enemy_tags", ("enemy_id", Text), ("tag", Text));
        Entity("events", ("name", Text), ("view", Text));
        Make("tags", ("id", Text), ("axis", Text), ("name", Text));
        Make("companions", ("id", Text), ("name", Text));
        Entity("retired_ids", ("kind", Text), ("reason", Text), ("replacement", Text));
        Entity("builds");
        Entity("encounters", ("name", Text));
        Entity("campaigns", ("name", Text), ("status", Text), ("author", Text));
    }

    public string ContentVersion { get; }

    public IReadOnlyList<Table> All => _tables;

    public Table this[string name] => _tables.First(t => t.Name == name);

    // Every row of a table that holds documents: where it came from, its own id and its whole self.
    private void Entity(string name, params (string Name, ColumnType Type)[] columns) =>
        Make(name, new[] { ("document", Text), ("position", Number), ("id", Text) }
            .Concat(columns).Concat(new[] { ("body", Json) }).ToArray());

    private void Make(string name, params (string Name, ColumnType Type)[] columns) =>
        _tables.Add(new Table(
            name,
            new[] { new Column("content_version", Text) }
                .Concat(columns.Select(c => new Column(c.Name, c.Type))).ToList()));
}
