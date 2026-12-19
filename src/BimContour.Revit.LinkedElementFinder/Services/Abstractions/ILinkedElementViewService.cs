using System.Collections.Generic;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.Services.Abstractions;

/// <summary>
///     The outcome of showing search results in the 3D view.
/// </summary>
public sealed class ViewShowResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="success">Whether the view was shown.</param>
    /// <param name="viewName">The name of the view that was created or reused.</param>
    /// <param name="message">A user-facing explanation of a failure, or a warning.</param>
    public ViewShowResult(bool success, string? viewName, string? message)
    {
        Success = success;
        ViewName = viewName;
        Message = message;
    }

    /// <summary>Whether the view was shown.</summary>
    public bool Success { get; }

    /// <summary>The name of the view that was created or reused.</summary>
    public string? ViewName { get; }

    /// <summary>A user-facing explanation of a failure, or a warning.</summary>
    public string? Message { get; }

    /// <summary>A successful result.</summary>
    public static ViewShowResult Shown(string viewName) => new(true, viewName, null);

    /// <summary>A failed result with the reason.</summary>
    public static ViewShowResult Failed(string message) => new(false, null, message);
}

/// <summary>
///     Shows found elements in a 3D view: creates or reuses the view, fits the section box around the
///     elements, places the camera, hides the links that are not involved, activates and zooms the
///     view. Writes only that view and its view-specific settings.
/// </summary>
public interface ILinkedElementViewService
{
    /// <summary>
    ///     Shows <paramref name="rows" /> (the ones with a usable box) in the plugin's 3D view. Runs on
    ///     the Revit thread.
    /// </summary>
    ViewShowResult Show(UIApplication uiApplication, IReadOnlyList<LinkedSearchRow> rows, AppSettings settings);
}
