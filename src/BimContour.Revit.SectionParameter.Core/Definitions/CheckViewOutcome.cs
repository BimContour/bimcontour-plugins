using System;

namespace BimContour.Revit.SectionParameter.Core.Definitions;

/// <summary>
///     What happened to one planned check view.
/// </summary>
public enum CheckViewOutcomeStatus
{
    /// <summary>The view was created with a live filter on the section parameter.</summary>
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
///     The outcome of creating or opening one check view, keyed by the form.
/// </summary>
public sealed class CheckViewOutcome
{
    public CheckViewOutcome(string key, CheckViewOutcomeStatus status, string message)
    {
        Key = string.IsNullOrWhiteSpace(key)
            ? throw new ArgumentException("Form key is required", nameof(key))
            : key;
        Status = status;
        Message = message ?? string.Empty;
    }

    public string Key { get; }

    public CheckViewOutcomeStatus Status { get; }

    public string Message { get; }
}
