namespace BimContour.Revit.DuplicateFinder.Services;

/// <summary>
///     The outcome of a «Выделить в модели» call: whether the elements were selected and the one-line
///     message the status bar shows.
/// </summary>
public sealed class SelectionResult
{
    private SelectionResult(bool success, string message, int count)
    {
        Success = success;
        Message = message;
        Count = count;
    }

    /// <summary>Whether the elements were selected in the model.</summary>
    public bool Success { get; }

    /// <summary>The user-facing result message.</summary>
    public string Message { get; }

    /// <summary>The number of elements that were selected.</summary>
    public int Count { get; }

    /// <summary>Creates a successful result.</summary>
    public static SelectionResult Succeeded(string message, int count) => new(true, message, count);

    /// <summary>Creates a failed result.</summary>
    public static SelectionResult Failed(string message) => new(false, message, 0);
}
