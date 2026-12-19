using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     One form that claims an element, reduced to what the lower-form choice needs: the form's name
///     and the lowest elevation of its geometry. A lower elevation means the form sits below the
///     others.
/// </summary>
public sealed class FormCandidate
{
    public FormCandidate(string name, double lowestElevation)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        LowestElevation = lowestElevation;
    }

    /// <summary>The form's current name in the document — the value written into the parameter.</summary>
    public string Name { get; }

    /// <summary>The lowest model elevation (Min Z) of the form's solids.</summary>
    public double LowestElevation { get; }
}
