using System;
using System.Collections.Generic;

namespace BimContour.Revit.RoomPurpose.Core.Rules;

/// <summary>
///     One adjacent room of the processed element: the room name, the parameter values the rules read
///     from it and the linked model the room belongs to. A missing parameter key means the room has no
///     value for that parameter.
/// </summary>
public sealed class PurposeRoom
{
    public PurposeRoom(string? name, IReadOnlyDictionary<string, string?> parameterValues, string? source = null)
    {
        Name = name;
        ParameterValues = parameterValues ?? throw new ArgumentNullException(nameof(parameterValues));
        Source = source;
    }

    /// <summary>
    ///     The room name read from the configured name parameter, falling back to the built-in Revit
    ///     room name; <see langword="null" /> when it cannot be read.
    /// </summary>
    public string? Name { get; }

    /// <summary>The room's parameter values, by parameter name; <see langword="null" /> = no value.</summary>
    public IReadOnlyDictionary<string, string?> ParameterValues { get; }

    /// <summary>
    ///     The name of the linked model the room belongs to; <see langword="null" /> for a room of the
    ///     host document. A room of a linked model is never copied into the host document: the source
    ///     marks it in the results and in the journal instead.
    /// </summary>
    public string? Source { get; }
}
