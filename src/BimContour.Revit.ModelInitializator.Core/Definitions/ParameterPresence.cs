namespace BimContour.Revit.ModelInitializator.Core.Definitions;

/// <summary>
///     How a ФОП parameter relates to the parameters already present in the document.
/// </summary>
public enum ParameterPresence
{
    /// <summary>A parameter with the same name and the same data type exists.</summary>
    FullyCorrect,

    /// <summary>A parameter with the same name but a different data type exists.</summary>
    PartiallyCorrect,

    /// <summary>Several parameters with the same name exist (for example, a shared and a project parameter).</summary>
    Duplicate,

    /// <summary>No parameter with that name exists.</summary>
    Absent
}
