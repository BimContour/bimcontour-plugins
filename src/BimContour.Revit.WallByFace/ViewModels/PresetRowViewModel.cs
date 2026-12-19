using BimContour.Revit.WallByFace.Core.Targets;
using BimContour.Revit.WallByFace.Models;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     One row of the «Пресеты» table: the saved configuration, reduced to the columns the user sees.
///     The <see cref="Settings" /> snapshot is what loading the preset applies to the setup tab.
/// </summary>
public sealed class PresetRowViewModel
{
    /// <summary>Creates the row from a stored preset.</summary>
    /// <param name="preset">The stored preset.</param>
    public PresetRowViewModel(WallByFacePreset preset)
    {
        Name = preset.Name;
        SavedAt = preset.SavedAt;
        Settings = preset.Settings ?? new AppSettings();

        var kind = (TargetKind)Settings.TargetKind;
        var target = TargetText.Name(kind);
        if (kind == TargetKind.Fascia)
        {
            TargetLabel = target + " — на стене/по кромкам";
        }
        else if (kind == TargetKind.Walls)
        {
            var edgeBasis = Settings.WallBasis == (int)WallBasis.Edges;
            TargetLabel = target + (edgeBasis ? " — по кромкам" : " — по граням");
        }
        else
        {
            TargetLabel = target;
        }

        var categoryCount = Settings.CategoryKeys?.Count ?? 0;
        var ruleCount = Settings.Rules?.Count ?? 0;
        FilterSummary = categoryCount == 0
            ? "Категории не выбраны"
            : "Категорий: " + categoryCount + ", правил: " + ruleCount;

        var mappingCount = Settings.ParameterMappings?.Count ?? 0;
        ParametersSummary = mappingCount == 0 ? "—" : mappingCount.ToString();
    }

    /// <summary>The user-visible preset name.</summary>
    public string Name { get; }

    /// <summary>When the preset was saved.</summary>
    public string SavedAt { get; }

    /// <summary>The saved run configuration.</summary>
    public AppSettings Settings { get; }

    /// <summary>The target category and basis, as the row shows it.</summary>
    public string TargetLabel { get; }

    /// <summary>The filter size of the preset.</summary>
    public string FilterSummary { get; }

    /// <summary>The number of transferred parameters, or a dash when the preset transfers none.</summary>
    public string ParametersSummary { get; }
}
