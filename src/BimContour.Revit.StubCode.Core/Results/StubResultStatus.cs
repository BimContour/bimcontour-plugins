namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>The user-facing status of one row of the results table.</summary>
public enum StubResultStatus
{
    /// <summary>The code was written into the empty type parameter.</summary>
    Written,

    /// <summary>The non-empty type parameter was overwritten with the code.</summary>
    Overwritten,

    /// <summary>The type parameter already held the stub code; nothing was written.</summary>
    Unchanged,

    /// <summary>The type parameter held another code and was kept — the overwrite mode is off.</summary>
    KeepExisting,

    /// <summary>The type parameter is read-only; nothing was written.</summary>
    ReadOnly,

    /// <summary>The type has no code parameter.</summary>
    MissingParameter,

    /// <summary>The write failed.</summary>
    Failed
}
