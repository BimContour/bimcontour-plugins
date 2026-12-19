using System;
using System.Collections.Generic;

namespace BimContour.Revit.LevelParameter.Core.Definitions;

/// <summary>
///     The plugin settings for one document: the target parameter the floor value is written to, the
///     element scope, the per-level assignments and the categories excluded from processing.
///     Persisted inside the document itself, so every document carries its own settings.
/// </summary>
public sealed class LevelParameterSettings
{
    public LevelParameterSettings(
        string targetParameterName,
        LevelScope scope,
        IReadOnlyList<LevelAssignment> assignments,
        IReadOnlyList<long> excludedCategoryIds,
        long? planTemplateId = null,
        long? threeDTemplateId = null,
        bool planApplyFilter = true)
    {
        TargetParameterName = targetParameterName ?? string.Empty;
        Scope = scope;
        Assignments = assignments ?? throw new ArgumentNullException(nameof(assignments));
        ExcludedCategoryIds = excludedCategoryIds ?? throw new ArgumentNullException(nameof(excludedCategoryIds));
        PlanTemplateId = planTemplateId;
        ThreeDTemplateId = threeDTemplateId;
        PlanApplyFilter = planApplyFilter;
    }

    public string TargetParameterName { get; }

    public LevelScope Scope { get; }

    public IReadOnlyList<LevelAssignment> Assignments { get; }

    /// <summary>Element ids of the categories skipped by the «Кроме категорий» exclusion.</summary>
    public IReadOnlyList<long> ExcludedCategoryIds { get; }

    /// <summary>The view template chosen for the «Планы» tab, or null when the tab has no choice yet.</summary>
    public long? PlanTemplateId { get; }

    /// <summary>The view template chosen for the «3D» tab, or null when the tab has no choice yet.</summary>
    public long? ThreeDTemplateId { get; }

    /// <summary>
    ///     Whether the «Планы» tab applies the level isolation filter to the created views; the
    ///     checkbox of that tab. Defaults to <see langword="true" />, also for payloads written
    ///     before the checkbox existed.
    /// </summary>
    public bool PlanApplyFilter { get; }
}
