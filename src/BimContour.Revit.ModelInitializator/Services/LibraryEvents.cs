using System;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Notifies subscribers when the reference library changes (a reference is saved or deleted), so
///     the library tabs refresh reactively instead of re-reading on every tab switch. Handlers run on
///     the UI thread.
/// </summary>
public sealed class LibraryEvents
{
    /// <summary>
    ///     Raised after the library contents changed.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    ///     Raises <see cref="Changed" />.
    /// </summary>
    public void RaiseChanged() => Changed?.Invoke();
}
