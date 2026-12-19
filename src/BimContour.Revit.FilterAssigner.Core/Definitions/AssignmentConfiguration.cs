using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Definitions;

/// <summary>
///     A complete assignment configuration: which elements the filter selects, which categories to
///     skip, and which constant values to write to which parameters. This is the unit a preset stores
///     and the document remembers.
/// </summary>
public sealed class AssignmentConfiguration
{
    public AssignmentConfiguration(
        string name,
        AssignmentScope scope,
        ElementFilterDefinition filter,
        IReadOnlyList<string> excludedCategories,
        IReadOnlyList<AssignmentRule> rules)
    {
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Name is required", nameof(name))
            : name;
        Scope = scope;
        Filter = filter ?? throw new ArgumentNullException(nameof(filter));
        ExcludedCategories = excludedCategories ?? throw new ArgumentNullException(nameof(excludedCategories));
        Rules = rules ?? throw new ArgumentNullException(nameof(rules));

        if (ExcludedCategories.Any(category => category is null))
            throw new ArgumentException("Excluded categories cannot contain null entries", nameof(excludedCategories));
        if (Rules.Any(rule => rule is null))
            throw new ArgumentException("Rules cannot contain null entries", nameof(rules));
        if (Rules.Count == 0)
            throw new ArgumentException("At least one assignment rule is required", nameof(rules));

        ExcludedCategories = excludedCategories.ToArray();
        Rules = rules.ToArray();
    }

    /// <summary>The user-visible name of the configuration.</summary>
    public string Name { get; }

    /// <summary>The part of the model the filter searches.</summary>
    public AssignmentScope Scope { get; }

    /// <summary>
    ///     The portable element filter; <see cref="ElementFilterDefinition.Empty" /> selects every
    ///     model element.
    /// </summary>
    public ElementFilterDefinition Filter { get; }

    /// <summary>
    ///     <c>BuiltInCategory</c> names skipped even when the filter matches them; empty means no
    ///     category is excluded.
    /// </summary>
    public IReadOnlyList<string> ExcludedCategories { get; }

    /// <summary>The constant values to write; at least one.</summary>
    public IReadOnlyList<AssignmentRule> Rules { get; }

    /// <summary>
    ///     The categories skipped by default: linked models, grids, levels and imported CAD.
    /// </summary>
    public static IReadOnlyList<string> DefaultExcludedCategories { get; } =
        Array.AsReadOnly(new[]
        {
            "OST_RvtLinks",
            "OST_Grids",
            "OST_Levels",
            "OST_ImportObjectStyles"
        });

    /// <summary>Creates an independent copy: new collections, cloned filter and rules.</summary>
    public AssignmentConfiguration Clone()
    {
        var clonedRules = Rules.Select(rule => rule.Clone()).ToArray();
        return new AssignmentConfiguration(Name, Scope, Filter.Clone(), ExcludedCategories.ToArray(), clonedRules);
    }
}
