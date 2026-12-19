using System;
using System.Collections.Generic;

namespace BimContour.Revit.FilterAssigner.Models;

/// <summary>
///     The outcome of one assignment run: a single configuration applied from the assignment form, or
///     several presets applied in one batch. The results tab shows every preset's rows together and
///     summarises each preset separately.
/// </summary>
public sealed class AssignmentRunResult
{
    public AssignmentRunResult(IReadOnlyList<PresetRunResult> presets)
    {
        Presets = presets ?? throw new ArgumentNullException(nameof(presets));
    }

    /// <summary>The applied configurations in run order; one entry for a single run.</summary>
    public IReadOnlyList<PresetRunResult> Presets { get; }

    /// <summary>
    ///     Whether the run applied several presets, so the results tab shows the per-preset summary
    ///     instead of the one-line summary of a single run.
    /// </summary>
    public bool IsBatch => Presets.Count > 1;
}
