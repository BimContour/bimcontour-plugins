using System.Globalization;
using System.Windows.Media;
using BimContour.Revit.ModelComparer.Core.Comparison;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     One row of the «Результаты» table: a reported difference with its localized status and
///     color, the source (the compared model itself or a loaded linked model), the identifying fields
///     of the existing side, the classification code of both models and the geometry evidence of a
///     geometry row.
/// </summary>
public sealed class ResultRowViewModel
{
    /// <summary>The label of a category name that is empty.</summary>
    public const string NoCategoryLabel = "(без категории)";

    /// <summary>The label of the link column for an element of the compared model itself.</summary>
    public const string NoLinkLabel = "—";

    private static readonly Brush OnlyInOriginalBrush = CreateBrush(0xC6, 0x28, 0x28);
    private static readonly Brush OnlyInModifiedBrush = CreateBrush(0x2E, 0x7D, 0x32);
    private static readonly Brush CodeChangedBrush = CreateBrush(0xEF, 0x6C, 0x00);
    private static readonly Brush CodeAddedBrush = CreateBrush(0x1B, 0x5E, 0xD6);
    private static readonly Brush CodeLostBrush = CreateBrush(0x6A, 0x1B, 0x9A);
    private static readonly Brush GeometryChangedBrush = CreateBrush(0x00, 0x83, 0x8F);

    /// <summary>Creates the row of one reported difference.</summary>
    /// <param name="row">The difference as the comparison domain reports it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="row" /> is <see langword="null" />.</exception>
    public ResultRowViewModel(ComparisonRow row)
    {
        Row = row ?? throw new ArgumentNullException(nameof(row));
    }

    /// <summary>The reported difference behind the row.</summary>
    public ComparisonRow Row { get; }

    /// <summary>Why the element is reported.</summary>
    public ComparisonRowKind Kind => Row.Kind;

    /// <summary>
    ///     «Только в старой», «Только в новой», «Код изменился», «Код появился», «Код пропал» or
    ///     «Геометрия изменилась».
    /// </summary>
    public string StatusLabel => Kind switch
    {
        ComparisonRowKind.OnlyInOriginal => "Только в старой",
        ComparisonRowKind.OnlyInModified => "Только в новой",
        ComparisonRowKind.CodeChanged => "Код изменился",
        ComparisonRowKind.CodeAdded => "Код появился",
        ComparisonRowKind.CodeLost => "Код пропал",
        ComparisonRowKind.GeometryChanged => "Геометрия изменилась",
        _ => Kind.ToString()
    };

    /// <summary>The status foreground, so the table row shows the outcome at a glance.</summary>
    public Brush StatusBrush => Kind switch
    {
        ComparisonRowKind.OnlyInOriginal => OnlyInOriginalBrush,
        ComparisonRowKind.OnlyInModified => OnlyInModifiedBrush,
        ComparisonRowKind.CodeChanged => CodeChangedBrush,
        ComparisonRowKind.CodeAdded => CodeAddedBrush,
        ComparisonRowKind.CodeLost => CodeLostBrush,
        ComparisonRowKind.GeometryChanged => GeometryChangedBrush,
        _ => OnlyInOriginalBrush
    };

    /// <summary>The category name; an empty name is shown as «(без категории)».</summary>
    public string CategoryName =>
        string.IsNullOrWhiteSpace(Row.CategoryName) ? NoCategoryLabel : Row.CategoryName;

    /// <summary>
    ///     Whether the element comes from a loaded linked model rather than from the compared model
    ///     itself; only the elements of the compared models can be selected in Revit.
    /// </summary>
    public bool IsFromLink => Row.IsFromLink;

    /// <summary>
    ///     The name of the link for an element of a loaded linked model; «—» for an element of the
    ///     compared model itself.
    /// </summary>
    public string SourceLabel => Row.IsFromLink ? Row.SourceName : NoLinkLabel;

    /// <summary>The family name; empty for an element without a family.</summary>
    public string FamilyName => Row.FamilyName;

    /// <summary>The type (symbol) name.</summary>
    public string TypeName => Row.TypeName;

    /// <summary>The element name.</summary>
    public string Name => Row.Name;

    /// <summary>The element id in the old model; empty when the element is new.</summary>
    public string OriginalIdText => FormatId(Row.OriginalElementId);

    /// <summary>The element id in the new model; empty when the element was removed.</summary>
    public string ModifiedIdText => FormatId(Row.ModifiedElementId);

    /// <summary>The classification code in the old model; empty when not filled.</summary>
    public string OriginalCode => Row.OriginalCode;

    /// <summary>The classification code in the new model; empty when not filled.</summary>
    public string ModifiedCode => Row.ModifiedCode;

    /// <summary>Whether the row reports a geometry difference.</summary>
    public bool IsGeometryChanged => Row.IsGeometryChanged;

    /// <summary>
    ///     The volumes of a geometry row as «было → стало», cubic metres; empty for other rows and when
    ///     a side's geometry was not read.
    /// </summary>
    public string GeometryVolumeText
    {
        get
        {
            if (Row.Kind != ComparisonRowKind.GeometryChanged) return string.Empty;

            var original = Row.OriginalGeometry;
            var modified = Row.ModifiedGeometry;
            if (original is null || modified is null) return string.Empty;

            return string.Concat(
                FormatVolume(original.VolumeCubicMeters),
                " → ",
                FormatVolume(modified.VolumeCubicMeters));
        }
    }

    /// <summary>The level name.</summary>
    public string LevelName => Row.LevelName;

    /// <summary>The element id in the old model, if the element exists there.</summary>
    public long? OriginalElementId => Row.OriginalElementId;

    /// <summary>The element id in the new model, if the element exists there.</summary>
    public long? ModifiedElementId => Row.ModifiedElementId;

    private static string FormatId(long? elementId) =>
        elementId is { } id ? id.ToString(CultureInfo.InvariantCulture) : string.Empty;

    private static string FormatVolume(double cubicMeters) =>
        cubicMeters.ToString("N3", CultureInfo.CurrentCulture);

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
