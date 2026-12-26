using System;
using System.Collections.Generic;
using System.Linq;

namespace IdleRpg.Data;

/// <summary>One problem in a data file. Id and Field are empty when they do not apply.</summary>
public sealed class DataError
{
    public DataError(string file, string id, string field, string message)
    {
        File = file;
        Id = id;
        Field = field;
        Message = message;
    }

    public string File { get; }

    public string Id { get; }

    public string Field { get; }

    public string Message { get; }

    public override string ToString() =>
        File + (Id.Length > 0 ? " [" + Id + "]" : "") + (Field.Length > 0 ? " " + Field : "") + ": " + Message;
}

public sealed class GameDataException : Exception
{
    public GameDataException(IReadOnlyList<DataError> errors)
        : base($"Game data has {errors.Count} error(s):\n" + string.Join("\n", errors.Select(e => e.ToString())))
    {
        Errors = errors.ToArray();
    }

    public IReadOnlyList<DataError> Errors { get; }
}
