using BimContour.Revit.SmartMarks.Core.Results;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>The outcome of one placement run: the table, the source document and whether the model changed.</summary>
public sealed class SmartMarksRunResult
{
    /// <summary>Creates a result.</summary>
    public SmartMarksRunResult(TagLayoutResult layout, string? documentKey, bool applied)
    {
        Layout = layout;
        DocumentKey = documentKey;
        Applied = applied;
    }

    /// <summary>The planned placements and table rows.</summary>
    public TagLayoutResult Layout { get; }

    /// <summary>The key of the document the result belongs to.</summary>
    public string? DocumentKey { get; }

    /// <summary>True when the plan was written to the model; false for a check-only run.</summary>
    public bool Applied { get; }
}
