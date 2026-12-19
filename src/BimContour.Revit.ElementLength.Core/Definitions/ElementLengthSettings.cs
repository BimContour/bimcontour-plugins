using System;
using System.Collections.Generic;
using BimContour.Revit.ElementLength.Core.Sections;

namespace BimContour.Revit.ElementLength.Core.Definitions;

/// <summary>
///     The assigned values of one section group: the group key's text form, the mass in kg per
///     running meter and the density in kg/m³. The key text is the stable identity across
///     groupings — the same geometry always produces the same key.
/// </summary>
public sealed class GroupMassAssignment
{
    public GroupMassAssignment(
        string groupKey,
        double massPerMeterKg,
        double densityKgPerCubicMeter = SectionGroup.SteelDensityKgPerCubicMeter)
    {
        GroupKey = groupKey ?? throw new ArgumentNullException(nameof(groupKey));
        MassPerMeterKg = massPerMeterKg;
        DensityKgPerCubicMeter = densityKgPerCubicMeter;
    }

    public string GroupKey { get; }

    public double MassPerMeterKg { get; }

    public double DensityKgPerCubicMeter { get; }
}

/// <summary>
///     The plugin settings of one document: the categories the grouping runs over, the mass
///     parameter name and the assigned masses keyed by section group. Persisted inside the document
///     itself, so every document carries its own settings.
/// </summary>
public sealed class ElementLengthSettings
{
    public ElementLengthSettings(
        string massParameterName,
        IReadOnlyList<long> includedCategoryIds,
        IReadOnlyList<GroupMassAssignment> massAssignments)
    {
        MassParameterName = massParameterName ?? string.Empty;
        IncludedCategoryIds = includedCategoryIds ?? throw new ArgumentNullException(nameof(includedCategoryIds));
        MassAssignments = massAssignments ?? throw new ArgumentNullException(nameof(massAssignments));
    }

    /// <summary>The name of the Double type parameter the mass is written to.</summary>
    public string MassParameterName { get; }

    /// <summary>Element ids of the categories the grouping runs over.</summary>
    public IReadOnlyList<long> IncludedCategoryIds { get; }

    /// <summary>The assigned masses, keyed by the section group key text.</summary>
    public IReadOnlyList<GroupMassAssignment> MassAssignments { get; }
}
