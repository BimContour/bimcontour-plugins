using System;

namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     A portable reference to a parameter. Built-in parameters are stored by enum name
///     (e.g. <c>ROOM_NUMBER</c>); shared parameters are stored by GUID. Element ids never leave the model.
/// </summary>
public sealed class ParameterKey
{
    /// <summary>
    ///     Creates the key. Fails fast on an empty value.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="value" /> is null or whitespace.</exception>
    public ParameterKey(ParameterKind kind, string value)
    {
        Kind = kind;
        Value = string.IsNullOrWhiteSpace(value)
            ? throw new ArgumentException("Parameter value is required", nameof(value))
            : value;
    }

    public ParameterKind Kind { get; }

    public string Value { get; }
}
