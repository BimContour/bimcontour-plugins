namespace BimContour.Revit.ElementArea;

/// <summary>
///     Constants shared by the plugin's services and view models.
/// </summary>
public static class ElementAreaConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "ElementArea";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "ElementArea";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "ElementArea";

    /// <summary>
    ///     The value of the element's «Комментарии» parameter that marks a DirectShape as a cladding
    ///     plane created by the «плоскости по граням» mode.
    /// </summary>
    public const string CladdingComment = "Облицовка по грани";

    /// <summary>
    ///     The default instance parameter the computed area is written to. It is a project parameter of
    ///     the «Площадь» data type created by the module when missing, like the volume module creates
    ///     «Объем».
    /// </summary>
    public const string DefaultParameterName = "Площадь";

    /// <summary>
    ///     The number of square meters in one square foot — the internal Revit area unit
    ///     (1 ft² = 0.09290304 м²).
    /// </summary>
    public const double SquareMetersPerSquareFoot = 0.09290304;

    /// <summary>How often the calculation reports its progress, in elements.</summary>
    public const int ProgressStep = 200;

    /// <summary>The deepest nested geometry the area recursion follows.</summary>
    public const int MaxGeometryDepth = 8;

    /// <summary>
    ///     The tolerance of the geometric level fallback, in meters: a cladding plane whose bottom is
    ///     up to 30 cm above a level still belongs to it (slab and finish thicknesses).
    /// </summary>
    public const double LevelToleranceMeters = 0.3;

    /// <summary>
    ///     How parallel two planar faces must be to count as the same side of a panel: the cosine of
    ///     the maximum angle between their normals (~2.5°). A flat face split into triangles by a
    ///     mesh keeps the same normal, so its triangles add up to the front plane.
    /// </summary>
    public const double ParallelFacesCosine = 0.999;

    /// <summary>
    ///     The smallest share of the solid surface the largest planar face must have to count as the
    ///     wide side of the plate. A smaller largest face means the body is not a flat plate.
    /// </summary>
    public const double WideSideMinimumShare = 0.1;

    /// <summary>
    ///     How much of the solid surface the two parallel sides must cover to read the solid as a thin
    ///     plate — front and back, with the thin edge around them left over.
    /// </summary>
    public const double ThinShellSideShare = 0.7;

    /// <summary>
    ///     The share of the solid surface a single non-planar face must have to be the whole front
    ///     surface of a curved panel; a smaller one means the front is split into many patches.
    /// </summary>
    public const double NonPlanarFrontMinimumShare = 0.3;

    /// <summary>The number of meters in one foot.</summary>
    public const double MetersPerFoot = 0.3048;

    /// <summary>The level fallback tolerance in internal units (feet).</summary>
    public const double LevelToleranceFeet = LevelToleranceMeters / MetersPerFoot;
}
