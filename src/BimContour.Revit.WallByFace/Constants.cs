using BimContour.Revit.WallByFace.Core.Targets;

namespace BimContour.Revit.WallByFace;

/// <summary>
///     Constants shared by the plugin's services, view models and window.
/// </summary>
public static class WallByFaceConstants
{
    /// <summary>The module name: assembly name, data folder and log file base name.</summary>
    public const string PluginName = "WallByFace";

    /// <summary>The folder under the shared data root that holds <c>settings.json</c> and the log.</summary>
    public const string SettingsSubfolder = "WallByFace";

    /// <summary>The subfolder of <c>docs-for-user</c> that holds this plugin's help pages.</summary>
    public const string DocsFolder = "WallByFace";

    /// <summary>The default deviation from the chosen face direction, in degrees.</summary>
    public const double DefaultMaxAngleDegrees = 60;

    /// <summary>The default smallest face area accepted, in square metres.</summary>
    public const double DefaultMinAreaSquareMeters = 0.05;

    /// <summary>
    ///     The default face choice as <see cref="int" /> of the core <c>FaceMode</c>: the outer side of
    ///     walls, curtain panels and generic models, which is the main use of the plugin.
    /// </summary>
    public const int DefaultFaceMode = 2;

    /// <summary>
    ///     The default target category as <see cref="int" /> of the core <c>TargetKind</c>: walls — the
    ///     original mode of the plugin.
    /// </summary>
    public const int DefaultTargetKind = (int)TargetKind.Walls;

    /// <summary>
    ///     The default edge rule of the profile targets as <see cref="int" /> of the core <c>EdgeMode</c>:
    ///     the bottom (eave) edges.
    /// </summary>
    public const int DefaultEdgeMode = (int)EdgeMode.Bottom;

    /// <summary>
    ///     The default wall basis as <see cref="int" /> of the core <c>WallBasis</c>: walls by the faces
    ///     of the source elements — the original mode of the plugin.
    /// </summary>
    public const int DefaultWallBasis = (int)WallBasis.Faces;

    /// <summary>
    ///     The default thickness of the wall the edge basis creates, in millimetres: the section of the
    ///     «Выступающие профили» wall type the engine creates or reuses.
    /// </summary>
    public const double DefaultEdgeWallThicknessMm = 10;

    /// <summary>The name of the wall type the edge basis creates or reuses.</summary>
    public const string EdgeWallTypeName = "Выступающий профиль";

    /// <summary>
    ///     The endpoint tolerance of the profile edge rule, in metres (2 mm): how far a corner may move
    ///     between two geometry reads and still count as the same corner.
    /// </summary>
    public const double EdgeToleranceMeters = EdgeRule.DefaultToleranceMeters;

    /// <summary>The smallest edge accepted by the profile edge rule, in metres (1 mm).</summary>
    public const double ProfileMinimumLengthMeters = EdgeRule.DefaultMinimumLengthMeters;

    /// <summary>The file name of the temporary mass family built for a run.</summary>
    public const string MassBasisFileName = "WallByFaceMassBasis.rfa";

    /// <summary>
    ///     The subfolder of the plugins data root that holds the temporary mass family while a run is
    ///     building; the file is deleted after the run.
    /// </summary>
    public const string TempSubfolder = "temp";

    /// <summary>
    ///     The largest selection applied to Revit in one call: <c>SetElementIds</c>/<c>ShowElements</c>
    ///     on tens of thousands of elements blocks the UI for minutes.
    /// </summary>
    public const int MaxSelectInRevitCount = 10_000;

    /// <summary>
    ///     The category the «Контур стен» filter selects by default: the walls the contour is built of.
    /// </summary>
    public const string DefaultContourCategoryKey = "OST_Walls";

    /// <summary>
    ///     The default element source of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>SourceScope</c>: the active view, so a plan of one storey is the usual starting point.
    /// </summary>
    public const int DefaultContourScope = 1;

    /// <summary>
    ///     The default offset direction of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>OffsetDirection</c>: inward is the main use — a contour of the inner walls inside the
    ///     outer contour.
    /// </summary>
    public const int DefaultContourDirection = 0;

    /// <summary>
    ///     The default offset mode of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>OffsetMode</c>: the new wall face is flush with the source wall face.
    /// </summary>
    public const int DefaultContourMode = 0;

    /// <summary>The default offset distance from the source wall axis, in millimetres.</summary>
    public const double DefaultContourDistanceMillimeters = 100;

    /// <summary>
    ///     How far two wall location curve endpoints may be apart and still count as one contour corner,
    ///     in millimetres. Walls drawn in one chain share the corner exactly, so the tolerance only
    ///     absorbs floating point noise and never joins a visible gap.
    /// </summary>
    public const double ContourEndpointToleranceMillimeters = 0.1;
}
