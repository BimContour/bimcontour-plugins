using System;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>The code the AI assigned to one element, with optional confidence and reasoning.</summary>
public sealed class ElementCodeAssignment
{
    public ElementCodeAssignment(long elementId, string? code, double? confidence = null, string? reason = null)
    {
        ElementId = elementId;
        Code = code;
        Confidence = confidence;
        Reason = reason;
    }

    /// <summary>The element id inside the document.</summary>
    public long ElementId { get; }

    /// <summary>The assigned classifier code, or <see langword="null" /> when the AI returned none.</summary>
    public string? Code { get; }

    /// <summary>The model's confidence in the range 0..1, or <see langword="null" /> when it gave none.</summary>
    public double? Confidence { get; }

    /// <summary>The explanation of the choice, or <see langword="null" /> when the model gave none.</summary>
    public string? Reason { get; }
}
