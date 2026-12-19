using BimContour.Revit.ParameterManager.Core.Definitions;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A display row of the presets table: the stored operation plus its localized mode, scope and
///     parameter-summary columns.
/// </summary>
public sealed class PresetRowItem
{
    public PresetRowItem(TransferOperation operation)
    {
        Operation = operation;
        Name = operation.Name;
        ModeLabel = PresetsViewModel.ModeLabel(operation.Mode);
        ScopeLabel = PresetsViewModel.ScopeLabel(operation.Scope.Kind);
        ParametersSummary = PresetsViewModel.ParametersSummary(operation);
    }

    /// <summary>The underlying operation; loaded and deleted through the row.</summary>
    public TransferOperation Operation { get; }

    public string Name { get; }

    public string ModeLabel { get; }

    public string ScopeLabel { get; }

    public string ParametersSummary { get; }
}
