using System;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A portable element scope: how a set of elements is selected, plus an optional filter
///     definition. Filters are stored by category names and parameter rules, never by element id, so
///     presets stay valid across documents.
/// </summary>
public sealed class ElementScope
{
    public ElementScope(ScopeKind kind, ElementFilterDefinition? filter = null)
    {
        if (kind == ScopeKind.ByFilter && filter is null)
            throw new ArgumentException("A filter is required for the ByFilter scope", nameof(filter));

        Kind = kind;
        Filter = filter;
    }

    public ScopeKind Kind { get; }

    public ElementFilterDefinition? Filter { get; }
}
