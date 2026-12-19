using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.MullionMerge.Core.Definitions;
using BimContour.Revit.Ui.Settings;

namespace BimContour.Revit.MullionMerge;

/// <summary>Persisted window geometry, the last selected type and the editable merge rule.</summary>
public sealed class AppSettings : UiSettings
{
    public const int CurrentSettingsVersion = 2;

    public AppSettings()
    {
        WindowWidth = 1000;
        WindowHeight = 640;
    }

    public string CurtainWallTypeName { get; set; } = string.Empty;

    public List<string> LowerPanelTypePatterns { get; set; } = MergeDefaults.LowerPanelTypePatterns.ToList();

    public List<string> UpperPanelTypePatterns { get; set; } = MergeDefaults.UpperPanelTypePatterns.ToList();

    public List<string> MullionTypePatterns { get; set; } = MergeDefaults.MullionTypePatterns.ToList();

    public bool AllowMultiBay { get; set; } = MergeDefaults.DefaultAllowMultiBay;

    public double GeometryToleranceMm { get; set; } = MergeDefaults.GeometryToleranceMm;

    public MergeProcessingScope ProcessingScope { get; set; } = MergeProcessingScope.All;

    public int SettingsVersion { get; set; }

    /// <summary>
    ///     Adds the lower hidden-mullion type to settings saved before mirror support; a later explicit
    ///     selection (version 2+) is not changed again.
    /// </summary>
    public void EnsureCurrentVersion()
    {
        if (SettingsVersion >= CurrentSettingsVersion) return;
        MullionTypePatterns ??= MergeDefaults.MullionTypePatterns.ToList();
        if (!MullionTypePatterns.Any(pattern => TypePatternMatcher.Matches(MergeDefaults.MullionTypeNameBottom, pattern)))
            MullionTypePatterns.Add(MergeDefaults.MullionTypeNameBottom);
        SettingsVersion = CurrentSettingsVersion;
    }
}
