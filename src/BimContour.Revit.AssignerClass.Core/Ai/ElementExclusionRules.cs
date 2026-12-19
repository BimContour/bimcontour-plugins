using System;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Determines why an element is excluded from the AI classification. An excluded element receives
///     the stub code «999» instead of a classifier code and never reaches the selection table.
/// </summary>
public enum ElementExclusionReason
{
    /// <summary>The element is classified by the AI as usual.</summary>
    None,

    /// <summary>The type already carries the stub code; the code is left untouched.</summary>
    AlreadyStub,

    /// <summary>The element is a railing support of the «Опоры» category.</summary>
    RailingSupport,

    /// <summary>The element is an opening.</summary>
    Opening,

    /// <summary>The element has neither a location nor a bounding box.</summary>
    NoGeometry,

    /// <summary>The type is a finish build-up without a load-bearing layer.</summary>
    FinishBuildUp
}

/// <summary>
///     Provides the rules that exclude elements from the AI classification. The rules run in a fixed
///     priority order and the first match wins: an already stubbed type is never reconsidered, a
///     railing support is reported before its finish layers, and an opening before its missing
///     geometry. An element that matches no rule is classified by the AI as usual.
/// </summary>
public static class ElementExclusionRules
{
    /// <summary>The code that marks an excluded type; a type already carrying it is never reclassified.</summary>
    public const string StubCode = StubCodePlanner.DefaultCode;

    private const string RailingSupportCategoryKey = "OST_RailingSupport";
    private const string MassOpeningCategoryKey = "OST_MassOpening";
    private const string OpeningMarker = "проем";
    private const string OpeningMarkerWithYo = "проём";

    /// <summary>
    ///     Evaluates the exclusion rules against the facts of one element.
    /// </summary>
    /// <param name="facts">The element facts to evaluate.</param>
    /// <returns>
    ///     The reason the element is excluded, or <see cref="ElementExclusionReason.None" /> when the
    ///     element is classified by the AI.
    /// </returns>
    public static ElementExclusionReason Evaluate(ElementExclusionFacts facts)
    {
        if (facts is null) throw new ArgumentNullException(nameof(facts));

        if (IsAlreadyStub(facts.CurrentCode)) return ElementExclusionReason.AlreadyStub;
        if (string.Equals(facts.CategoryKey, RailingSupportCategoryKey, StringComparison.Ordinal))
            return ElementExclusionReason.RailingSupport;
        if (IsOpening(facts)) return ElementExclusionReason.Opening;
        if (!facts.HasLocation && !facts.HasBoundingBox) return ElementExclusionReason.NoGeometry;
        if (IsFinishBuildUp(facts)) return ElementExclusionReason.FinishBuildUp;

        return ElementExclusionReason.None;
    }

    /// <summary>
    ///     Gets the status label of an exclusion reason.
    /// </summary>
    /// <param name="reason">The exclusion reason.</param>
    /// <returns>The Russian label, or an empty string when the element is not excluded.</returns>
    public static string Describe(ElementExclusionReason reason) => reason switch
    {
        ElementExclusionReason.AlreadyStub => "уже 999",
        ElementExclusionReason.RailingSupport => "опора ограждения",
        ElementExclusionReason.Opening => "проём",
        ElementExclusionReason.NoGeometry => "нет геометрии или положения",
        ElementExclusionReason.FinishBuildUp => "отделка",
        _ => string.Empty
    };

    private static bool IsAlreadyStub(string? currentCode) =>
        string.Equals(currentCode?.Trim(), StubCode, StringComparison.Ordinal);

    private static bool IsOpening(ElementExclusionFacts facts) =>
        string.Equals(facts.CategoryKey, MassOpeningCategoryKey, StringComparison.Ordinal)
        || ContainsOpeningMarker(facts.FamilyName)
        || ContainsOpeningMarker(facts.TypeName)
        || ContainsOpeningMarker(facts.ElementName);

    private static bool ContainsOpeningMarker(string? name) =>
        name is not null
        && (name.IndexOf(OpeningMarker, StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf(OpeningMarkerWithYo, StringComparison.OrdinalIgnoreCase) >= 0);

    private static bool IsFinishBuildUp(ElementExclusionFacts facts) =>
        facts.ClassName is ("Wall" or "Floor" or "Ceiling")
        && facts.HasFinishingLayers
        && !facts.HasStructuralLayers;
}
