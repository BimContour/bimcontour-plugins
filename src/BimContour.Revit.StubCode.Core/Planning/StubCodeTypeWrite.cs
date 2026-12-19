namespace BimContour.Revit.StubCode.Core.Planning;

/// <summary>
///     One type parameter to write: the type, the code it holds now and the code to write. The plan
///     writes every type once, no matter how many elements of the type are empty.
/// </summary>
public sealed class StubCodeTypeWrite
{
    /// <summary>Creates the type write.</summary>
    /// <param name="typeId">The id of the element type.</param>
    /// <param name="currentCode">The code the type parameter holds now; <see langword="null" /> when absent.</param>
    /// <param name="action">Whether the parameter is filled or overwritten.</param>
    /// <param name="code">The stub code to write.</param>
    public StubCodeTypeWrite(long typeId, string? currentCode, StubPlanAction action, string code)
    {
        TypeId = typeId;
        CurrentCode = currentCode;
        Action = action;
        Code = code;
    }

    /// <summary>The id of the element type.</summary>
    public long TypeId { get; }

    /// <summary>The code the type parameter holds now; <see langword="null" /> when the parameter has no value.</summary>
    public string? CurrentCode { get; }

    /// <summary>Whether the parameter is filled or overwritten.</summary>
    public StubPlanAction Action { get; }

    /// <summary>The stub code to write.</summary>
    public string Code { get; }
}
