using System.Globalization;

namespace BimContour.Revit.WallByFace.Models;

/// <summary>
///     One basic wall type the created contour walls may use, with the thickness the offset modes need:
///     the flush mode shifts the new axis by half the source thickness plus half this thickness.
/// </summary>
public sealed class ContourWallTypeOption
{
    /// <summary>Creates the option.</summary>
    /// <param name="id">The wall type element id.</param>
    /// <param name="name">The wall type name.</param>
    /// <param name="thicknessMillimeters">The total wall type thickness in millimetres.</param>
    public ContourWallTypeOption(long id, string name, double thicknessMillimeters)
    {
        Id = id;
        Name = name;
        ThicknessMillimeters = thicknessMillimeters;
    }

    /// <summary>The wall type element id.</summary>
    public long Id { get; }

    /// <summary>The wall type name.</summary>
    public string Name { get; }

    /// <summary>The total thickness of the wall type in millimetres.</summary>
    public double ThicknessMillimeters { get; }

    /// <summary>The type name with the thickness, the line the type combo box shows.</summary>
    public string DisplayName =>
        string.Concat(
            Name,
            " (",
            ThicknessMillimeters.ToString("0.#", CultureInfo.CurrentCulture),
            " мм)");
}
