namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     The outcome of a «Выделить в модели» call: whether the elements were selected and the one-line
///     message the status bar shows. The selection is a user-facing operation, so a failure is
///     reported as a message instead of an exception.
/// </summary>
public sealed class SelectionOutcome
{
    private SelectionOutcome(bool success, string message, int count)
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

    /// <summary>Creates a successful outcome.</summary>
    /// <param name="message">The user-facing result message.</param>
    /// <param name="count">The number of elements that were selected.</param>
    public static SelectionOutcome Succeeded(string message, int count) => new(true, message, count);

    /// <summary>Creates a failed outcome.</summary>
    /// <param name="message">The user-facing failure message.</param>
    public static SelectionOutcome Failed(string message) => new(false, message, 0);
}
