namespace BimContour.Revit.ElementArea.Models;

/// <summary>
///     The run settings of the area calculation and the write: the instance parameter the computed
///     area goes to and whether a missing project parameter is created and bound.
/// </summary>
public sealed class AreaSettings
{
    /// <summary>Creates the settings.</summary>
    /// <param name="parameterName">The instance parameter the area is written to.</param>
    /// <param name="createProjectParameter">Whether a missing project parameter is created and bound to the categories.</param>
    public AreaSettings(string parameterName, bool createProjectParameter)
    {
        ParameterName = parameterName ?? string.Empty;
        CreateProjectParameter = createProjectParameter;
    }

    /// <summary>The instance parameter the area is written to.</summary>
    public string ParameterName { get; }

    /// <summary>Whether a missing project parameter is created and bound to the categories.</summary>
    public bool CreateProjectParameter { get; }

    /// <summary>
    ///     The parameter name actually used: the configured one, or the module default «Площадь» when
    ///     the field is empty.
    /// </summary>
    public string EffectiveParameterName => string.IsNullOrWhiteSpace(ParameterName)
        ? ElementAreaConstants.DefaultParameterName
        : ParameterName.Trim();
}
