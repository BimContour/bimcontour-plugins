using System.Windows.Media;
using BimContour.Revit.StubCode.Core.Planning;
using BimContour.Revit.StubCode.Core.Results;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.ViewModels;

/// <summary>
///     One row of the «Результаты» table: the element and its type, the reason it was treated as
///     empty, the status of the planned or executed write and its colour. The same columns serve the
///     check preview and the write outcome, so the table does not change shape between the runs.
/// </summary>
public sealed class StubResultRowViewModel
{
    /// <summary>The colour of a planned write: informational, the model is not changed yet.</summary>
    private static readonly Brush PlannedBrush = CreateBrush(0x15, 0x65, 0xC0);

    /// <summary>The colour of a successful write.</summary>
    private static readonly Brush WrittenBrush = CreateBrush(0x10, 0x7C, 0x10);

    /// <summary>The colour of a successful overwrite — an intentional change of an existing code.</summary>
    private static readonly Brush OverwrittenBrush = CreateBrush(0xB2, 0x6A, 0x00);

    /// <summary>The colour of a row the run leaves alone: unchanged, kept or read-only.</summary>
    private static readonly Brush NeutralBrush = CreateBrush(0x61, 0x61, 0x61);

    /// <summary>The colour of a problem: a missing type parameter or a failed write.</summary>
    private static readonly Brush ProblemBrush = CreateBrush(0xC6, 0x28, 0x28);

    private StubResultRowViewModel(StubCandidate candidate, string statusLabel, Brush statusBrush, string message)
    {
        Id = candidate.ElementId;
        Category = candidate.CategoryName;
        Family = candidate.FamilyName;
        Type = candidate.TypeName;
        Name = candidate.ElementName;
        Reason = StubCodeText.ReasonLabel(candidate.Reason);
        CurrentCode = candidate.CurrentCode ?? string.Empty;
        StatusLabel = statusLabel;
        StatusBrush = statusBrush;
        Message = message;
    }

    /// <summary>The element id; document-local.</summary>
    public long Id { get; }

    /// <summary>The category name of the element.</summary>
    public string Category { get; }

    /// <summary>The family name; empty for an element that is not a family instance.</summary>
    public string Family { get; }

    /// <summary>The type name; empty for an element without a type.</summary>
    public string Type { get; }

    /// <summary>The element name; empty when the element has none.</summary>
    public string Name { get; }

    /// <summary>The reason the element was treated as empty.</summary>
    public string Reason { get; }

    /// <summary>The code the type parameter held before the run; empty when it was empty.</summary>
    public string CurrentCode { get; }

    /// <summary>The status label of the plan action or the run outcome.</summary>
    public string StatusLabel { get; }

    /// <summary>A short explanation of the status; empty when there is nothing to say.</summary>
    public string Message { get; }

    /// <summary>The status colour, bound by the status column.</summary>
    public Brush StatusBrush { get; }

    /// <summary>Creates the preview row of a planned write.</summary>
    public static StubResultRowViewModel FromPlan(StubPlanRow row) =>
        new(row.Candidate, StubCodeText.PlanActionLabel(row.Action), BrushForAction(row.Action), string.Empty);

    /// <summary>Creates the outcome row of an executed write.</summary>
    public static StubResultRowViewModel FromResult(StubResultRow row) =>
        new(
            row.Row.Candidate,
            StubCodeText.StatusLabel(row.Status),
            BrushForStatus(row.Status),
            row.Message ?? string.Empty);

    private static Brush BrushForAction(StubPlanAction action) => action switch
    {
        StubPlanAction.Write => PlannedBrush,
        StubPlanAction.Overwrite => OverwrittenBrush,
        _ => NeutralBrush
    };

    private static Brush BrushForStatus(StubResultStatus status) => status switch
    {
        StubResultStatus.Written => WrittenBrush,
        StubResultStatus.Overwritten => OverwrittenBrush,
        StubResultStatus.MissingParameter => ProblemBrush,
        StubResultStatus.Failed => ProblemBrush,
        _ => NeutralBrush
    };

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        // Qualified: Autodesk.Revit.DB.Color comes in through the global usings and would clash.
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
