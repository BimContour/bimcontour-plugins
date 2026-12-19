using BimContour.Revit.FilterAssigner.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.FilterAssigner.ViewModels;

/// <summary>
///     A display row of the presets table: the stored configuration plus its localized scope,
///     assignment and filter summaries, and the checkbox state used to apply several presets in one
///     batch run.
/// </summary>
public sealed partial class PresetRowItem : ObservableObject
{
    public PresetRowItem(AssignmentConfiguration configuration)
    {
        Configuration = configuration;
        Name = configuration.Name;
        ScopeLabel = PresetsViewModel.ScopeLabel(configuration.Scope);
        RulesSummary = PresetsViewModel.RulesSummary(configuration);
        FilterSummary = PresetsViewModel.FilterSummary(configuration);
    }

    /// <summary>The underlying configuration; loaded and deleted through the row.</summary>
    public AssignmentConfiguration Configuration { get; }

    public string Name { get; }

    public string ScopeLabel { get; }

    /// <summary>The target-parameter/value pairs of the assignment.</summary>
    public string RulesSummary { get; }

    /// <summary>The category and rule counts of the filter.</summary>
    public string FilterSummary { get; }

    /// <summary>Whether the row is checked for the batch action and the deletion of checked presets.</summary>
    [ObservableProperty] private bool _isSelected;
}
