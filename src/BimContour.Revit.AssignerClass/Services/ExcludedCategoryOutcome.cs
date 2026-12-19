using System;

namespace BimContour.Revit.AssignerClass.Services;

/// <summary>
///     What one <see cref="ExcludedCategoryService.Apply" /> pass did with the excluded categories:
///     how many of their instances were found, how many types received the stub code «999» right
///     away, and how many were already marked or could not be written. The counts reach the
///     collection summary, so a category that could not be stamped (a sheet without a type, a type
///     without the code parameter) does not silently disappear.
/// </summary>
public sealed class ExcludedCategoryOutcome
{
    /// <summary>The pass found no excluded categories or no elements of them.</summary>
    public static ExcludedCategoryOutcome Empty { get; } = new(0, 0, 0, 0, 0, 0, 0);

    public ExcludedCategoryOutcome(
        int excludedElements,
        int markedElements,
        int alreadyMarked,
        int withoutType,
        int withoutParameter,
        int failedElements,
        int typesWritten)
    {
        ExcludedElements = excludedElements;
        MarkedElements = markedElements;
        AlreadyMarked = alreadyMarked;
        WithoutType = withoutType;
        WithoutParameter = withoutParameter;
        FailedElements = failedElements;
        TypesWritten = typesWritten;
    }

    /// <summary>How many instances of the excluded categories the document has.</summary>
    public int ExcludedElements { get; }

    /// <summary>How many elements' types received the stub code in this pass.</summary>
    public int MarkedElements { get; }

    /// <summary>How many elements' types already carried the stub code.</summary>
    public int AlreadyMarked { get; }

    /// <summary>How many elements have no resolvable type (sheets, for example) and stay unmarked.</summary>
    public int WithoutType { get; }

    /// <summary>How many elements' types have no writable code parameter and stay unmarked.</summary>
    public int WithoutParameter { get; }

    /// <summary>How many elements the Revit layer failed to write.</summary>
    public int FailedElements { get; }

    /// <summary>How many types received the stub code.</summary>
    public int TypesWritten { get; }
}
