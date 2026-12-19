using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     One row of the «Параметры» step: the name of the parameter of the source element and the name of the
///     parameter of the created element the value is written to. An empty target name copies the parameter
///     to the same-named parameter.
/// </summary>
public sealed partial class ParameterMappingRowViewModel : ObservableObject
{
    /// <summary>Creates the row.</summary>
    /// <param name="sourceName">The name of the parameter of the source element.</param>
    /// <param name="targetName">The name of the parameter of the created element; empty means the source name.</param>
    public ParameterMappingRowViewModel(string sourceName, string targetName)
    {
        _sourceName = sourceName ?? string.Empty;
        _targetName = targetName ?? string.Empty;
    }

    /// <summary>The name of the parameter of the source element.</summary>
    [ObservableProperty]
    private string _sourceName;

    /// <summary>The name of the parameter of the created element; empty means the source name.</summary>
    [ObservableProperty]
    private string _targetName;
}
