using System;

namespace BimContour.Revit.CodeSchedules.Core.CheckViews;

/// <summary>
///     What happened to one planned check view.
/// </summary>
public enum CheckViewOutcomeStatus
{
    /// <summary>The view was created with a live filter on the code parameter.</summary>
    Created,

    /// <summary>The view was created, but the filter could not be built; <see cref="CheckViewOutcome.Message" /> carries the reason.</summary>
    CreatedWithoutFilter,

    /// <summary>A view with the planned name already exists; nothing was created.</summary>
    AlreadyExists,

    /// <summary>The view exists and was made active in Revit.</summary>
    Opened,

    /// <summary>The view does not exist in the document.</summary>
    Missing,

    /// <summary>The operation failed; <see cref="CheckViewOutcome.Message" /> carries the reason.</summary>
    Failed
}

/// <summary>
///     The outcome of creating or opening one check view, keyed by the classifier code.
/// </summary>
public sealed class CheckViewOutcome
{
    /// <summary>
    ///     Creates the outcome.
    /// </summary>
    /// <param name="key">The row key: the classifier code.</param>
    /// <param name="status">What happened to the view.</param>
    /// <param name="message">The reason behind a problem status, or an empty string.</param>
    public CheckViewOutcome(string key, CheckViewOutcomeStatus status, string message)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Check view key is required", nameof(key))
            : key;
        Status = status;
        Message = message ?? string.Empty;
    }

    /// <summary>
    ///     The row key: the classifier code the view was planned for.
    /// </summary>
    public string Key { get; }

    /// <summary>
    ///     What happened to the view.
    /// </summary>
    public CheckViewOutcomeStatus Status { get; }

    /// <summary>
    ///     The reason behind a problem status, or an empty string.
    /// </summary>
    public string Message { get; }
}
