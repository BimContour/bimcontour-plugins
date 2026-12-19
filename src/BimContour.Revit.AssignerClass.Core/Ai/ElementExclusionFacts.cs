using System;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     Represents the element facts the automatic exclusion rules read. The Revit layer fills the
///     facts on the Revit thread; the Core only reads them, so no Revit types appear here.
/// </summary>
public sealed class ElementExclusionFacts
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="ElementExclusionFacts" /> class.
    /// </summary>
    /// <param name="categoryKey">The <c>BuiltInCategory</c> name, for example <c>OST_RailingSupport</c>.</param>
    /// <param name="categoryDisplayName">The human-readable category name.</param>
    /// <param name="className">The runtime Revit class name of the element, for example <c>Wall</c>.</param>
    /// <param name="familyName">The family name, or <see langword="null" /> when the element has no family.</param>
    /// <param name="typeName">The type name, or <see langword="null" /> when the element has no type.</param>
    /// <param name="elementName">The element's own name, or <see langword="null" /> when the element has none.</param>
    /// <param name="currentCode">The code currently set on the type, or <see langword="null" /> when the type has none.</param>
    /// <param name="hasLocation">A value indicating whether the element has a location.</param>
    /// <param name="hasBoundingBox">A value indicating whether the element has a bounding box.</param>
    /// <param name="hasFinishingLayers">A value indicating whether the type carries finish layers.</param>
    /// <param name="hasStructuralLayers">A value indicating whether the type carries a load-bearing layer.</param>
    /// <param name="thicknessMillimeters">The element thickness in millimeters, or zero when the thickness is unknown.</param>
    public ElementExclusionFacts(
        string categoryKey,
        string categoryDisplayName,
        string className,
        string? familyName = null,
        string? typeName = null,
        string? elementName = null,
        string? currentCode = null,
        bool hasLocation = false,
        bool hasBoundingBox = false,
        bool hasFinishingLayers = false,
        bool hasStructuralLayers = false,
        double thicknessMillimeters = 0)
    {
        CategoryKey = categoryKey ?? throw new ArgumentNullException(nameof(categoryKey));
        CategoryDisplayName = categoryDisplayName ?? throw new ArgumentNullException(nameof(categoryDisplayName));
        ClassName = className ?? throw new ArgumentNullException(nameof(className));
        FamilyName = familyName;
        TypeName = typeName;
        ElementName = elementName;
        CurrentCode = currentCode;
        HasLocation = hasLocation;
        HasBoundingBox = hasBoundingBox;
        HasFinishingLayers = hasFinishingLayers;
        HasStructuralLayers = hasStructuralLayers;
        ThicknessMillimeters = thicknessMillimeters;
    }

    /// <summary>Gets the <c>BuiltInCategory</c> name, for example <c>OST_RailingSupport</c>.</summary>
    public string CategoryKey { get; }

    /// <summary>Gets the human-readable category name.</summary>
    public string CategoryDisplayName { get; }

    /// <summary>
    ///     Gets the runtime Revit class name of the element, for example <c>Wall</c>, <c>Floor</c> or
    ///     <c>FamilyInstance</c>.
    /// </summary>
    public string ClassName { get; }

    /// <summary>Gets the family name, or <see langword="null" /> when the element has no family.</summary>
    public string? FamilyName { get; }

    /// <summary>Gets the type name, or <see langword="null" /> when the element has no type.</summary>
    public string? TypeName { get; }

    /// <summary>Gets the element's own name, or <see langword="null" /> when the element has none.</summary>
    public string? ElementName { get; }

    /// <summary>Gets the code currently set on the type, or <see langword="null" /> when the type has none.</summary>
    public string? CurrentCode { get; }

    /// <summary>Gets a value indicating whether the element has a location.</summary>
    public bool HasLocation { get; }

    /// <summary>Gets a value indicating whether the element has a bounding box.</summary>
    public bool HasBoundingBox { get; }

    /// <summary>Gets a value indicating whether the element type carries finish layers.</summary>
    public bool HasFinishingLayers { get; }

    /// <summary>Gets a value indicating whether the element type carries a load-bearing layer.</summary>
    public bool HasStructuralLayers { get; }

    /// <summary>Gets the element thickness in millimeters, or zero when the thickness is unknown.</summary>
    public double ThicknessMillimeters { get; }
}
