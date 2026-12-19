namespace BimContour.Revit.StubCode.Core.Results;

/// <summary>The raw outcome of writing one type parameter — what the Revit layer reports back.</summary>
public enum StubWriteOutcome
{
    /// <summary>The empty type parameter received the code.</summary>
    Written,

    /// <summary>The non-empty type parameter was replaced with the code.</summary>
    Overwritten,

    /// <summary>The write failed — an exception, a locked element or a failed transaction.</summary>
    Failed,

    /// <summary>The type parameter is read-only.</summary>
    ReadOnly,

    /// <summary>The type has no code parameter.</summary>
    MissingParameter
}
