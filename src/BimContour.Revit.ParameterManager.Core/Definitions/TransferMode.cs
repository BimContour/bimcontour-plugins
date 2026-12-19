namespace BimContour.Revit.ParameterManager.Core.Definitions;

/// <summary>
///     How a parameter value is transferred.
/// </summary>
public enum TransferMode
{
    /// <summary>Copy a value from one parameter to another on the same element.</summary>
    ParameterToParameter,

    /// <summary>Copy a parameter value from a host element to all its nested elements.</summary>
    HostToNested
}
