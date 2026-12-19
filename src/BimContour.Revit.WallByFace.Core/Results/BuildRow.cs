using System;
using System.Collections.Generic;

namespace BimContour.Revit.WallByFace.Core.Results;

/// <summary>
///     One row of the results table: a source element, what happened to it and the elements of the
///     target category created for it — walls on its faces or hosted profiles along its edges. Ids are
///     document-local; the row never holds a Revit object, so it survives the run.
/// </summary>
public sealed class BuildRow
{
    /// <summary>Creates a row for a found source element.</summary>
    /// <param name="elementId">The source element id.</param>
    /// <param name="categoryName">The source category name.</param>
    /// <param name="name">The element name.</param>
    /// <param name="familyName">The family name of a family instance; empty otherwise.</param>
    /// <param name="typeName">The type name; empty when the element has no type.</param>
    /// <param name="levelName">The level name; empty when unknown.</param>
    public BuildRow(long elementId, string categoryName, string name, string familyName, string typeName, string levelName)
    {
        ElementId = elementId;
        CategoryName = categoryName ?? string.Empty;
        Name = name ?? string.Empty;
        FamilyName = familyName ?? string.Empty;
        TypeName = typeName ?? string.Empty;
        LevelName = levelName ?? string.Empty;
    }

    /// <summary>The source element id.</summary>
    public long ElementId { get; }

    /// <summary>The source category name.</summary>
    public string CategoryName { get; }

    /// <summary>The element name.</summary>
    public string Name { get; }

    /// <summary>The family name of a family instance; empty otherwise.</summary>
    public string FamilyName { get; }

    /// <summary>The type name; empty when the element has no type.</summary>
    public string TypeName { get; }

    /// <summary>The level name; empty when unknown.</summary>
    public string LevelName { get; }

    /// <summary>The run state of the element.</summary>
    public BuildStatus Status { get; set; } = BuildStatus.Found;

    /// <summary>The ids of the elements of the target category created for the source element.</summary>
    public List<long> CreatedIds { get; } = new();

    /// <summary>
    ///     The total area of the source faces the walls were built on, in square metres; zero in the
    ///     profile mode, which creates nothing on faces.
    /// </summary>
    public double AreaSquareMeters { get; set; }

    /// <summary>
    ///     The total length of the source edges that became hosted profiles, in metres; zero in the
    ///     wall mode, which measures faces instead.
    /// </summary>
    public double LengthMeters { get; set; }

    /// <summary>A human-readable reason for a skipped or failed element; empty on success.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The number of elements of the target category created for the source element.</summary>
    public int CreatedCount => CreatedIds.Count;

    /// <summary>Tells whether any element of the target category was created for the source element.</summary>
    public bool HasCreated => CreatedIds.Count > 0;
}
