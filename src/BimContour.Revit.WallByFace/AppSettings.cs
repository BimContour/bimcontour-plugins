using System.Collections.Generic;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.WallByFace.Core.Parameters;

namespace BimContour.Revit.WallByFace;

/// <summary>
///     User settings of «Элементы по граням». <see cref="UiSettings" /> already provides the window size
///     and the column widths; the filter, the target category, the face or edge rule, the wall type, the
///     profile type and the level are added here and persisted as <c>settings.json</c> in the plugin's
///     data folder.
/// </summary>
public sealed class AppSettings : UiSettings
{
    /// <summary>
    ///     The category keys of the filter as portable <c>BuiltInCategory</c> names such as
    ///     <c>OST_Walls</c>; elements of these model categories are the only candidates.
    /// </summary>
    public List<string> CategoryKeys { get; set; } = new();

    /// <summary>The parameter rules of the filter, combined with AND.</summary>
    public List<FilterRuleSetting> Rules { get; set; } = new();

    /// <summary>
    ///     The target category as <see cref="int" /> of the core <c>TargetKind</c>: 0 walls, 1 fascia,
    ///     2 gutter, 3 slab edge. Kept as <see cref="int" /> so an older settings file keeps loading when
    ///     the enum gains values.
    /// </summary>
    public int TargetKind { get; set; } = WallByFaceConstants.DefaultTargetKind;

    /// <summary>
    ///     The edge rule of the profile targets as <see cref="int" /> of the core <c>EdgeMode</c>: 0 the
    ///     bottom (eave) edges, 1 the whole contour. Ignored by the wall target.
    /// </summary>
    public int EdgeMode { get; set; } = WallByFaceConstants.DefaultEdgeMode;

    /// <summary>
    ///     What the walls are built from as <see cref="int" /> of the core <c>WallBasis</c>: 0 the faces of
    ///     the source elements (the original wall modes), 1 the selected element edges (a regular wall
    ///     along the contour, the element sets its height). Ignored by the profile targets.
    /// </summary>
    public int WallBasis { get; set; } = WallByFaceConstants.DefaultWallBasis;

    /// <summary>
    ///     The thickness of the wall profile the edge basis creates, in millimetres: the section of the
    ///     «Выступающие профили» wall type the engine creates or reuses. Ignored by the other modes.
    /// </summary>
    public double EdgeWallThicknessMm { get; set; } = WallByFaceConstants.DefaultEdgeWallThicknessMm;

    /// <summary>
    ///     The parameter transfer of the run: each row copies the value of the named parameter of the source
    ///     element into the named parameter of every created element; an empty target name means the
    ///     same-named parameter.
    /// </summary>
    public List<ParameterMapping> ParameterMappings { get; set; } = new();

    /// <summary>
    ///     The chosen profile type per profile category: the key is the <see cref="int" /> of the core
    ///     <c>TargetKind</c>, so switching the category does not lose the type chosen for another one.
    ///     Zero means the first type of the category.
    /// </summary>
    public Dictionary<int, long> ProfileTypeIds { get; set; } = new();

    /// <summary>The wall type the created walls get; zero means the first type valid for face walls.</summary>
    public long WallTypeId { get; set; }

    /// <summary>
    ///     The category keys of the «Контур стен» tab filter as portable <c>BuiltInCategory</c> names
    ///     such as <c>OST_Walls</c>; the tab builds the offset contour of the walls these categories
    ///     select. Kept apart from <see cref="CategoryKeys" /> so the contour setup and the face setup
    ///     do not overwrite each other's filter.
    /// </summary>
    public List<string> ContourCategoryKeys { get; set; } = new();

    /// <summary>The parameter rules of the «Контур стен» tab filter, combined with AND.</summary>
    public List<FilterRuleSetting> ContourRules { get; set; } = new();

    /// <summary>
    ///     The element source of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>SourceScope</c>: 0 the whole project, 1 the active view.
    /// </summary>
    public int ContourScope { get; set; } = WallByFaceConstants.DefaultContourScope;

    /// <summary>
    ///     The offset direction of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>OffsetDirection</c>: 0 inward, 1 outward.
    /// </summary>
    public int ContourDirection { get; set; } = WallByFaceConstants.DefaultContourDirection;

    /// <summary>
    ///     The offset mode of the «Контур стен» tab as <see cref="int" /> of the core
    ///     <c>OffsetMode</c>: 0 flush with the source wall face, 1 the distance from the source wall axis.
    /// </summary>
    public int ContourMode { get; set; } = WallByFaceConstants.DefaultContourMode;

    /// <summary>
    ///     The offset distance from the source wall axis of the «Контур стен» tab, in millimetres;
    ///     used by the «От оси стены» mode only.
    /// </summary>
    public double ContourDistanceMillimeters { get; set; } = WallByFaceConstants.DefaultContourDistanceMillimeters;

    /// <summary>
    ///     The wall type the «Контур стен» tab creates; zero means the first basic wall type of the
    ///     document.
    /// </summary>
    public long ContourWallTypeId { get; set; }

    /// <summary>The level the created walls get; zero means the first level of the document.</summary>
    public long LevelId { get; set; }

    /// <summary>
    ///     The face choice as <see cref="int" /> of the core <c>FaceMode</c>: 0 down, 1 up, 2 exterior,
    ///     3 interior, 4 front, 5 back, 6 left, 7 right. Kept as <see cref="int" /> so an older settings
    ///     file keeps loading when the enum gains values.
    /// </summary>
    public int FaceMode { get; set; } = WallByFaceConstants.DefaultFaceMode;

    /// <summary>The largest deviation of a face normal from the chosen direction, in degrees.</summary>
    public double MaxAngleDegrees { get; set; } = WallByFaceConstants.DefaultMaxAngleDegrees;

    /// <summary>The smallest face area accepted, in square metres.</summary>
    public double MinAreaSquareMeters { get; set; } = WallByFaceConstants.DefaultMinAreaSquareMeters;

    /// <summary>When <see langword="true" />, the source elements are deleted after the walls are built.</summary>
    public bool DeleteSourceElements { get; set; }

    /// <summary>
    ///     Whether the «Расчёт периметра» step runs: the created elements whose «Demo_Периметр» is still zero
    ///     after the parameter transfer get the perimeter <c>2·a + 2·b</c>, where <c>a</c> is the length the
    ///     engine measured for the created element and <c>b</c> is <see cref="PerimeterWidthMm" />.
    /// </summary>
    public bool CalculatePerimeter { get; set; }

    /// <summary>
    ///     The width the perimeter of a created element is computed with, in millimetres — the <c>b</c> of
    ///     <c>2·a + 2·b</c>. Zero means the step has no width and is not applied.
    /// </summary>
    public double PerimeterWidthMm { get; set; }
}

/// <summary>
///     One persisted parameter rule of the filter. The operator is stored as <see cref="int" /> of
///     <c>BimContour.Revit.Ui.Core.ElementFilter.ParameterRuleOperator</c> so an older settings file keeps
///     loading when the enum gains values.
/// </summary>
public sealed class FilterRuleSetting
{
    /// <summary>The parameter name; a real parameter name or a pseudo parameter name (ИД, Имя, Категория).</summary>
    public string ParameterName { get; set; } = string.Empty;

    /// <summary>The comparison operator as <see cref="int" />.</summary>
    public int Operator { get; set; }

    /// <summary>The value the parameter is compared against.</summary>
    public string Value { get; set; } = string.Empty;
}
