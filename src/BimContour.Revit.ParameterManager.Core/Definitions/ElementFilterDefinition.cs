using System;
using System.Collections.Generic;

namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     A portable element filter built by the user: an optional category restriction plus a list of
///     parameter-value rules, all combined with AND. Categories are stored as <c>BuiltInCategory</c>
///     names, never as ids, so presets stay valid across documents. An empty definition (no categories
///     and no rules) imposes no restriction and therefore matches every element.
/// </summary>
public sealed class ElementFilterDefinition
{
    public ElementFilterDefinition(IReadOnlyList<string> categories, IReadOnlyList<ElementFilterRule> rules)
    {
        Categories = categories ?? throw new ArgumentNullException(nameof(categories));
        Rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    public IReadOnlyList<string> Categories { get; }

    public IReadOnlyList<ElementFilterRule> Rules { get; }

    public bool IsEmpty => Categories.Count == 0 && Rules.Count == 0;

    public static ElementFilterDefinition Empty { get; } = new(Array.Empty<string>(), Array.Empty<ElementFilterRule>());
}
