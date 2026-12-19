namespace BimContour.Revit.ModelComparer.Core.Comparison;

/// <summary>
///     Why an element is part of the comparison report: it exists in only one of the models, it
///     exists in both and its classification code differs, or it exists in both and its geometry
///     changed.
/// </summary>
public enum ComparisonRowKind
{
    /// <summary>The element exists in the old model only: it was removed in the new one.</summary>
    OnlyInOriginal,

    /// <summary>The element exists in the new model only: it was added.</summary>
    OnlyInModified,

    /// <summary>Both codes are filled and differ.</summary>
    CodeChanged,

    /// <summary>The code is empty in the old model and filled in the new one.</summary>
    CodeAdded,

    /// <summary>The code is filled in the old model and empty in the new one.</summary>
    CodeLost,

    /// <summary>
    ///     The element exists in both models and its geometry changed: the bounds differ by more than
    ///     the linear tolerance or the volume differs by more than the relative one. The geometry is
    ///     independent of the parameters, so a pair with both a changed code and a changed geometry is
    ///     reported twice — once for each difference.
    /// </summary>
    GeometryChanged
}
