using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Planning;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter.Services;

/// <summary>
///     Determines the level of an element: spatial elements (rooms, spaces, areas) by the level the
///     model associates them with, everything else geometrically — the height band the larger part of
///     its bounding box (with the insertion point as a fallback) falls into. Never writes to the
///     model.
/// </summary>
/// <remarks>
///     Bounding boxes are read in model coordinates (the internal origin), so the bands must be built
///     in the same space — <see cref="Level.ProjectElevation" />, not <see cref="Level.Elevation" />,
///     which is a project coordinate measured from the project base point. A file whose base point is
///     moved up to a floor datum would otherwise have every band shifted by the base point's elevation
///     and every element assigned the level above its own.
/// </remarks>
internal sealed class ElementLevelResolver
{
    /// <summary>
    ///     How far below a level's datum an element still belongs to that level (30 cm): fixtures
    ///     sitting on the slab are a few centimeters below the datum and must not drop into the band
    ///     below. Revit elevations are in feet, so the value is converted. Internal so the Revit
    ///     tests compute the expected geometric key with the same tolerance.
    /// </summary>
    internal static readonly double LevelTolerance = 0.3.FromMeters();

    private readonly ILogger<LevelParameterEngine> _logger;

    public ElementLevelResolver(ILogger<LevelParameterEngine> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     The level the element belongs to. A spatial element is assigned the level it is placed on:
    ///     its bounding box is the room's volume, which can span several bands (double-height rooms,
    ///     sloped ceilings), so the association decides for it. Every other element is assigned by
    ///     geometry: the height band holding the larger part of its bounding box (its actual
    ///     geometry), or <see langword="null" /> when the geometry cannot be read. An element crossing
    ///     a band boundary is assigned by the majority of its height, not by its bottom edge alone.
    /// </summary>
    /// <param name="levelKeyById">Document level ids mapped to their stable keys.</param>
    /// <param name="bands">
    ///     The levels ascending by datum, in model coordinates (see
    ///     <see cref="LevelCatalogService.ListLevelBands" />) — the same space as the bounding boxes.
    /// </param>
    public string? BandKeyOf(
        Element element,
        IReadOnlyList<LevelElevation> bands,
        IReadOnlyDictionary<ElementId, string> levelKeyById)
    {
        try
        {
            // A spatial element without a usable level association (LevelId unset or not among the
            // document's levels) falls through to the geometric rule; without readable geometry it
            // is reported as undetermined.
            if (element is SpatialElement spatialElement
                && levelKeyById.TryGetValue(spatialElement.LevelId, out var associatedKey))
                return associatedKey;

            var boundingBox = ReadBoundingBox(element);
            if (boundingBox is not null)
                return LevelBand.KeyForSpan(boundingBox.Min.Z, boundingBox.Max.Z, bands, LevelTolerance);

            // The insertion point is a point, not a span: the plain band rule applies.
            return element.Location is LocationPoint point
                ? LevelBand.KeyFor(point.Point.Z, bands, LevelTolerance)
                : null;
        }
        catch (Exception exception)
        {
            // One element with unreadable geometry must not abort the whole fill; it is reported as
            // undetermined instead.
            _logger.LogDebug(exception, "LevelParameter: не удалось прочитать геометрию элемента {Id}.", element.Id.ToLong());
            return null;
        }
    }

    /// <summary>
    ///     The element's bounding box — the element's real geometry — or <see langword="null" /> when
    ///     it cannot be read; the insertion point is used as a fallback then. Hanging elements
    ///     (pendant fixtures, ducts below the slab) have their insertion point on the hosting level,
    ///     while their geometry hangs into the floor below; the bounding box places them where they
    ///     actually are.
    /// </summary>
    private static BoundingBoxXYZ? ReadBoundingBox(Element element)
    {
        try
        {
            return element.get_BoundingBox(null);
        }
        catch (Exception)
        {
            // The bounding box is not readable; the caller falls back to the insertion point.
            return null;
        }
    }
}
