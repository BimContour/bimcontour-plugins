using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     A row of the parameters list: the source parameter and the target parameter. In host-to-nested
///     mode the target field is hidden and implicitly equals the source.
/// </summary>
public sealed partial class ParameterRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string _source = string.Empty;

    [ObservableProperty]
    private string _target = string.Empty;

    /// <summary>
    ///     Whether the source value is read from the element type only, once per type, instead of
    ///     from the instance (with a fallback to its type).
    /// </summary>
    [ObservableProperty]
    private bool _isSourceTypeParameter;
}
