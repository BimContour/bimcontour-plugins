using System.Globalization;
using System.Windows.Media;
using BimContour.Revit.DuplicateFinder.Core.Detection;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.DuplicateFinder.ViewModels;

/// <summary>
///     One row of the «Результаты» table: one element of a duplicate group with its role in the
///     group, why the group is a duplicate and its deviation from the group's primary element.
/// </summary>
public sealed partial class ResultRowViewModel : ObservableObject
{
    private static readonly Brush PrimaryBrush = CreateBrush(0x2E, 0x7D, 0x32);
    private static readonly Brush DuplicateBrush = CreateBrush(0xC6, 0x28, 0x28);

    /// <summary>Creates the row from one member of a duplicate cluster.</summary>
    /// <param name="groupNumber">The 1-based number of the group the element belongs to.</param>
    /// <param name="kind">Why the group is a duplicate: coincident geometry or a nested code duplicate.</param>
    /// <param name="member">The element, its role and its deviations from the primary element.</param>
    public ResultRowViewModel(int groupNumber, DuplicateKind kind, DuplicateMember member)
    {
        GroupNumber = groupNumber;
        Kind = kind;
        Member = member ?? throw new ArgumentNullException(nameof(member));
    }

    /// <summary>The cluster member behind the row.</summary>
    public DuplicateMember Member { get; }

    /// <summary>Whether the row's checkbox is checked for the table commands.</summary>
    [ObservableProperty] private bool _isSelected;

    /// <summary>The 1-based number of the group the element belongs to.</summary>
    public int GroupNumber { get; }

    /// <summary>Why the group is a duplicate: coincident geometry or a nested code duplicate.</summary>
    public DuplicateKind Kind { get; }

    /// <summary>«Геометрия», «По оси» or «Вложенный элемент» — the reason the group was reported.</summary>
    public string KindLabel => Kind switch
    {
        DuplicateKind.Nested => "Вложенный элемент",
        DuplicateKind.Axis => "По оси",
        _ => "Геометрия"
    };

    /// <summary>The element's id as a <see cref="long" />.</summary>
    public long ElementId => Member.Element.ElementId;

    /// <summary>Whether the element is the group's primary (kept) element.</summary>
    public bool IsPrimary => Member.IsPrimary;

    /// <summary>«Основной» for the element to keep, «Дубль» for the superfluous one.</summary>
    public string StatusLabel => Member.IsPrimary ? "Основной" : "Дубль";

    /// <summary>The status foreground: the kept element stays calm, the duplicate is an error accent.</summary>
    public Brush StatusBrush => Member.IsPrimary ? PrimaryBrush : DuplicateBrush;

    /// <summary>The element's category name, shown in the «Категория» column.</summary>
    public string CategoryName => Member.Element.CategoryName;

    /// <summary>The classification code the schedules are built by; empty when not filled.</summary>
    public string ClassificationCode => Member.Element.ClassificationCode;

    /// <summary>The «Марка» parameter value, empty when it is not filled.</summary>
    public string Mark => Member.Element.Mark;

    /// <summary>The element's family name.</summary>
    public string FamilyName => Member.Element.FamilyName;

    /// <summary>The element's type name.</summary>
    public string TypeName => Member.Element.TypeName;

    /// <summary>The element's level name.</summary>
    public string LevelName => Member.Element.LevelName;

    /// <summary>The host element name, empty when the element has no readable host.</summary>
    public string HostName => Member.Element.HostName;

    /// <summary>The centre offset from the group's primary element, in millimetres.</summary>
    public string CenterDeviationText => FormatNumber(Member.CenterDeviationMm);

    /// <summary>The largest size difference from the group's primary element, in millimetres.</summary>
    public string SizeDeviationText => FormatNumber(Member.SizeDeviationMm);

    /// <summary>The shared volume relative to the smaller box, in percent.</summary>
    public string OverlapText => FormatNumber(Member.OverlapPercent);

    private static string FormatNumber(double value) => value.ToString("0.#", CultureInfo.CurrentCulture);

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
