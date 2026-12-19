using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelComparer.Core.Parameters;

/// <summary>
///     The parameter values of one element, keyed by the parameter name: the snapshot the required
///     parameters of a code are compared from. Every value is trimmed.
/// </summary>
public sealed class ElementParameterValues
{
    private readonly Dictionary<string, string> _values;

    /// <summary>Creates the value snapshot of one element.</summary>
    /// <param name="elementId">The document-local element id.</param>
    /// <param name="values">The parameter name to value map; a <see langword="null" /> value is stored as empty.</param>
    /// <exception cref="ArgumentNullException">The value map is <see langword="null" />.</exception>
    public ElementParameterValues(long elementId, IReadOnlyDictionary<string, string> values)
    {
        if (values is null) throw new ArgumentNullException(nameof(values));

        ElementId = elementId;
        _values = new Dictionary<string, string>(values.Count, StringComparer.Ordinal);
        foreach (var pair in values)
            _values[pair.Key] = pair.Value?.Trim() ?? string.Empty;
    }

    /// <summary>The document-local element id.</summary>
    public long ElementId { get; }

    /// <summary>
    ///     The trimmed value of a parameter; empty when the map has no such parameter or the name is
    ///     <see langword="null" />.
    /// </summary>
    /// <param name="parameterName">The parameter name.</param>
    public string ValueOf(string? parameterName)
    {
        if (parameterName is null) return string.Empty;

        return _values.TryGetValue(parameterName, out var value) ? value : string.Empty;
    }
}
