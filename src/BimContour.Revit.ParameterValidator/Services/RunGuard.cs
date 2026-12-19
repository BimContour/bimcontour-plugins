using System.Threading;

namespace BimContour.Revit.ParameterValidator.Services;

/// <summary>
///     The single-flight guard of the long operations: the table load and the analysis share one
///     progress window, so the second operation must not start (and later close the window) while
///     the first one runs.
/// </summary>
internal static class RunGuard
{
    private static int _busy;

    /// <summary>Acquires the guard; <see langword="false" /> when another operation is running.</summary>
    public static bool TryBegin() => Interlocked.CompareExchange(ref _busy, 1, 0) == 0;

    /// <summary>Releases the guard; must be called exactly once after a successful <see cref="TryBegin"/>.</summary>
    public static void End() => Interlocked.Exchange(ref _busy, 0);
}
