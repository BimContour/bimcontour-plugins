namespace BimContour.Revit.StubCode.Core.Planning;

/// <summary>What the plan does with one element and its type.</summary>
public enum StubPlanAction
{
    /// <summary>The type parameter is empty and gets the stub code.</summary>
    Write,

    /// <summary>The type parameter holds another code and is overwritten with the stub code.</summary>
    Overwrite,

    /// <summary>The type parameter already holds the stub code.</summary>
    Unchanged,

    /// <summary>The type parameter holds another code; the overwrite mode is off.</summary>
    KeepExisting,

    /// <summary>The type parameter cannot be written.</summary>
    ReadOnly
}
