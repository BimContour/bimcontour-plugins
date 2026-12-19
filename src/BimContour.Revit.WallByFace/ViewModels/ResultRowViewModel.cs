using System.Windows.Media;
using BimContour.Revit.WallByFace.Core.Results;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>One row of the results table, bound to the view.</summary>
public sealed class ResultRowViewModel
{
    private static readonly Brush ErrorBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC4, 0x2B, 0x1C));
    private static readonly Brush BuiltBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10, 0x7C, 0x10));
    private static readonly Brush SkippedBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x8A, 0x8A, 0x8A));
    private static readonly Brush NormalBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x33, 0x33, 0x33));

    /// <summary>Creates the row from its domain model.</summary>
    public ResultRowViewModel(BuildRow row)
    {
        Row = row;
    }

    /// <summary>The domain row.</summary>
    public BuildRow Row { get; }

    /// <summary>The source element id.</summary>
    public long ElementId => Row.ElementId;

    /// <summary>The status label.</summary>
    public string StatusLabel => BuildText.StatusLabel(Row.Status);

    /// <summary>The status colour.</summary>
    public Brush StatusBrush => Row.Status switch
    {
        BuildStatus.Error => ErrorBrush,
        BuildStatus.Built => BuiltBrush,
        BuildStatus.Skipped => SkippedBrush,
        _ => NormalBrush
    };

    /// <summary>The source category name.</summary>
    public string CategoryName => Row.CategoryName;

    /// <summary>The element name.</summary>
    public string Name => Row.Name;

    /// <summary>The family name.</summary>
    public string FamilyName => Row.FamilyName;

    /// <summary>The type name.</summary>
    public string TypeName => Row.TypeName;

    /// <summary>The level name.</summary>
    public string LevelName => Row.LevelName;

    /// <summary>The number of elements created for the source element.</summary>
    public int CreatedCount => Row.CreatedCount;

    /// <summary>The total area of the created elements, in square metres.</summary>
    public string AreaText => Row.AreaSquareMeters.ToString("0.###");

    /// <summary>The total length of the created profiles, in metres.</summary>
    public string LengthText => Row.LengthMeters.ToString("0.###");

    /// <summary>The created element ids, comma separated.</summary>
    public string CreatedIdsText => string.Join(", ", Row.CreatedIds);

    /// <summary>The reason of a skipped or failed element.</summary>
    public string Message => Row.Message;
}
