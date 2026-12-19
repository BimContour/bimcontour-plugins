namespace BimContour.Revit.ElementVolume.Core.Volume;

/// <summary>
///     A reason why a whole calculation or write run could not complete. The row-level outcomes live
///     in <see cref="VolumeStatus" />; these values describe a problem of the run itself (typically
///     with the created project parameter or the worksets), which the UI turns into one localized
///     status line instead of a row status.
/// </summary>
public enum VolumeIssue
{
    /// <summary>No run-level problem.</summary>
    None,

    /// <summary>A definition with the parameter name exists, but its data type is not «Объём».</summary>
    ProjectParameterWrongType,

    /// <summary>The project parameter could not be created: the module-owned definition file cannot be written or read.</summary>
    ProjectParameterCreationFailed,

    /// <summary>The definition exists but could not be bound to the selected categories (for example a built-in parameter already holds the name).</summary>
    ProjectParameterBindingFailed,

    /// <summary>The parameter is bound as a type parameter; the plugin writes instance values and cannot use it.</summary>
    TypeParameterBinding,

    /// <summary>The worksets of the rows could not be checked out before the write.</summary>
    WorksetCheckoutFailed
}
