using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     One unit the AI classifies. The assigned code is written into a type parameter, so with
///     type-level classification the unit is an element type: only the representative descriptor is
///     sent to the model and its code is expanded onto every element of the type. Without type-level
///     classification the unit is one element and <see cref="Elements" /> holds exactly it.
/// </summary>
public sealed class ClassificationUnit
{
    public ClassificationUnit(
        string key,
        ElementDescriptor representative,
        IReadOnlyList<ElementDescriptor> elements)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        if (key.Length == 0) throw new ArgumentException("A unit needs a key", nameof(key));

        Representative = representative ?? throw new ArgumentNullException(nameof(representative));
        Elements = elements ?? throw new ArgumentNullException(nameof(elements));
        if (elements.Count == 0) throw new ArgumentException("A unit carries at least one element", nameof(elements));

        Key = key;
    }

    /// <summary>
    ///     The grouping key: the type id in type-level mode, the element id otherwise. The expansion
    ///     map is built on it, so it must be unique among the run's units.
    /// </summary>
    public string Key { get; }

    /// <summary>The descriptor sent to the AI for this unit.</summary>
    public ElementDescriptor Representative { get; }

    /// <summary>The elements the unit's code covers, in the collected order.</summary>
    public IReadOnlyList<ElementDescriptor> Elements { get; }

    /// <summary>How many elements the unit's code covers.</summary>
    public int ElementCount => Elements.Count;
}
