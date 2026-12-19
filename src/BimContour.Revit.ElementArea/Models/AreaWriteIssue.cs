namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     A reason why a whole write run could not complete. The row-level outcomes live in
///     <see cref="AreaRowStatus" />; these values describe a problem of the run itself (typically with
///     the created project parameter or the worksets), which the UI turns into one localized status
///     line instead of a row status.
/// </summary>
public enum AreaWriteIssue
{
    /// <summary>No run-level problem.</summary>
    None,

    /// <summary>The parameter name is empty, so no parameter can be created or written.</summary>
    EmptyParameterName,

    /// <summary>A definition with the parameter name exists, but its data type is not «Площадь».</summary>
    ProjectParameterWrongType,

    /// <summary>The project parameter could not be created: the module-owned definition file cannot be written or read.</summary>
    ProjectParameterCreationFailed,

    /// <summary>The definition exists but could not be bound to the categories (for example a built-in parameter already holds the name).</summary>
    ProjectParameterBindingFailed,

    /// <summary>The parameter is bound as a type parameter; the plugin writes instance values and cannot use it.</summary>
    TypeParameterBinding,

    /// <summary>The worksets of the rows could not be checked out before the write.</summary>
    WorksetCheckoutFailed
}
