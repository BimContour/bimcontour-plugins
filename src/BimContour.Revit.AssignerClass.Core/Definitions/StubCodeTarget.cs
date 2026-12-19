using System;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     One element of a category excluded from the AI classification: the type the stub code («999»)
///     is written to and the code the type currently carries. The AI-facing descriptor fields are not
///     read for these elements — they never reach the model.
/// </summary>
public sealed class StubCodeTarget
{
    public StubCodeTarget(long elementId, string typeId, long typeElementId, string? currentCode)
    {
        ElementId = elementId;
        TypeId = typeId ?? throw new ArgumentNullException(nameof(typeId));
        TypeElementId = typeElementId;
        CurrentCode = currentCode;
    }

    /// <summary>The element id inside the document.</summary>
    public long ElementId { get; }

    /// <summary>The stable string id of the element type: the type's <c>UniqueId</c>.</summary>
    public string TypeId { get; }

    /// <summary>The element id of the type the stub code is written to; zero when the type is unknown.</summary>
    public long TypeElementId { get; }

    /// <summary>The code currently set on the type, or <see langword="null" /> when the type has none.</summary>
    public string? CurrentCode { get; }
}
