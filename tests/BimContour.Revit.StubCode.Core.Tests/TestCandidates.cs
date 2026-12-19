using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Scanning;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>Creates candidate snapshots for the planner and result tests.</summary>
internal static class TestCandidates
{
    /// <summary>Creates a writable candidate of the given type with an empty code parameter.</summary>
    /// <param name="elementId">The element id.</param>
    /// <param name="typeId">The element type id.</param>
    /// <param name="currentCode">The code already stored in the type parameter.</param>
    /// <param name="writable">Whether the type parameter can be written.</param>
    /// <param name="reason">Why the element is empty.</param>
    /// <returns>The candidate snapshot.</returns>
    public static StubCandidate Create(
        long elementId = 1,
        long typeId = 1,
        string? currentCode = null,
        bool writable = true,
        EmptyElementReason reason = EmptyElementReason.NotVisibleIn3D) =>
        new(
            elementId,
            typeId,
            "Стены",
            "Базовое семейство",
            "Базовый тип",
            "Элемент",
            reason,
            currentCode,
            writable);
}
