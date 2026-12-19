using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Shared result-row construction for the fill, so the applier and the writer do not depend on
///     each other.
/// </summary>
internal static class SectionFillResults
{
    /// <summary>
    ///     Builds a result row for one element; the category and name identify the row in the table.
    /// </summary>
    public static ElementResult CreateResult(
        Element element,
        ElementStatus status,
        string writtenValue,
        string reason) =>
        new(
            element.Id.ToLong(),
            element.Category?.Name ?? string.Empty,
            element.Name,
            status,
            writtenValue,
            reason);

    /// <summary>
    ///     Joins the multiple-form note with the write-outcome detail: the note names the claiming
    ///     forms, the detail explains a skip. Either part may be empty.
    /// </summary>
    public static string ComposeReason(string note, string detail)
    {
        if (string.IsNullOrEmpty(note)) return detail ?? string.Empty;
        if (string.IsNullOrEmpty(detail)) return note;
        return note + " " + detail;
    }
}

/// <summary>
///     One included form resolved against the document, with its own run counters and the name read
///     from the document — the value the fill writes.
/// </summary>
internal sealed class FormTarget
{
    public FormTarget(string name, IReadOnlyList<Solid> solids)
    {
        Name = name;
        Solids = solids;
        LowestElevation = LowestElevationOf(solids);
        Candidate = new FormCandidate(name, LowestElevation);
    }

    /// <summary>The form's current name in the document: the family name the user assigned in Revit.</summary>
    public string Name { get; }

    /// <summary>The form's solids, read once per run: they claim the elements and define the form's elevation.</summary>
    public IReadOnlyList<Solid> Solids { get; }

    /// <summary>
    ///     The lowest model elevation (Min Z) of the form's solids: a form with a lower value sits
    ///     below the others. <see cref="double.PositiveInfinity" /> when the form has no solids, so
    ///     such a form never wins — it claims no elements either.
    /// </summary>
    public double LowestElevation { get; }

    /// <summary>The form as the lower-form choice sees it; built once per run.</summary>
    public FormCandidate Candidate { get; }

    public FillCounters Counters { get; } = new();

    /// <summary>
    ///     The lowest elevation of the box corners mapped into model coordinates. The box coordinates
    ///     live in the box's own frame, so the frame's transform is applied.
    /// </summary>
    private static double LowestElevationOf(IReadOnlyList<Solid> solids)
    {
        var lowest = double.PositiveInfinity;
        foreach (var solid in solids)
        {
            var bounds = solid.GetBoundingBox();
            if (bounds is null) continue;

            var transform = bounds.Transform;
            for (var cornerIndex = 0; cornerIndex < 8; cornerIndex++)
            {
                var corner = new XYZ(
                    (cornerIndex & 1) == 0 ? bounds.Min.X : bounds.Max.X,
                    (cornerIndex & 2) == 0 ? bounds.Min.Y : bounds.Max.Y,
                    (cornerIndex & 4) == 0 ? bounds.Min.Z : bounds.Max.Z);

                var elevation = transform is null ? corner.Z : transform.OfPoint(corner).Z;
                if (elevation < lowest) lowest = elevation;
            }
        }

        return lowest;
    }
}

/// <summary>
///     Per-run counters, summed into the summary returned by the fill.
/// </summary>
internal sealed class FillCounters
{
    public int Applied;
    public int Converted;
    public int Unchanged;
    public int MultipleFormsResolved;
    public int MissingParameter;
    public int ReadOnly;
    public int Failed;
    public int NotInAnyForm;
    public int Excluded;
    public int MissingForm;

    /// <summary>
    ///     Moves the applied/unchanged counts into <see cref="Failed"/>: used when Revit rolls the
    ///     whole transaction back — no write persisted, so the summary must not report successes.
    /// </summary>
    public void MoveAppliedToFailed()
    {
        Failed += Applied + Converted + Unchanged;
        Applied = 0;
        Converted = 0;
        Unchanged = 0;
    }

    /// <summary>
    ///     Sums another counter set into this one; used to aggregate the per-form counters after
    ///     the commit.
    /// </summary>
    public void Add(FillCounters other)
    {
        Applied += other.Applied;
        Converted += other.Converted;
        Unchanged += other.Unchanged;
        // The multiple-form count lives on the run totals; the per-form counters leave it at 0.
        MultipleFormsResolved += other.MultipleFormsResolved;
        MissingParameter += other.MissingParameter;
        ReadOnly += other.ReadOnly;
        Failed += other.Failed;
        NotInAnyForm += other.NotInAnyForm;
        Excluded += other.Excluded;
        MissingForm += other.MissingForm;
    }

    public SectionFillSummary ToSummary(IReadOnlyList<ElementResult> elements, bool documentSaved) =>
        new(
            Applied,
            Converted,
            Unchanged,
            MultipleFormsResolved,
            MissingParameter,
            ReadOnly,
            Failed,
            NotInAnyForm,
            Excluded,
            MissingForm,
            documentSaved,
            elements);
}

internal enum WriteOutcome
{
    Applied,
    Converted,
    Unchanged,
    Failed
}
