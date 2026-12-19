using System.Windows.Media;
using BimContour.Revit.LinkedElementFinder.Core.Results;

namespace BimContour.Revit.LinkedElementFinder.ViewModels;

/// <summary>
///     Russian labels and colors of the search statuses, shared by the results table and its filter.
/// </summary>
internal static class LinkedElementStatusLabel
{
    private static readonly Brush FoundBrush = CreateBrush(0x2E, 0x7D, 0x32);
    private static readonly Brush FoundWithoutGeometryBrush = CreateBrush(0xB8, 0x86, 0x0B);
    private static readonly Brush NotFoundBrush = CreateBrush(0x75, 0x75, 0x75);
    private static readonly Brush ErrorBrush = CreateBrush(0xC6, 0x28, 0x28);

    /// <summary>The user-facing label of a search status.</summary>
    public static string For(LinkedElementStatus status) => status switch
    {
        LinkedElementStatus.Found => "Найден",
        LinkedElementStatus.FoundWithoutGeometry => "Найден без геометрии",
        LinkedElementStatus.NotFound => "Не найден",
        LinkedElementStatus.Error => "Ошибка",
        _ => status.ToString()
    };

    /// <summary>The foreground that marks a status in the results table.</summary>
    public static Brush BrushFor(LinkedElementStatus status) => status switch
    {
        LinkedElementStatus.Found => FoundBrush,
        LinkedElementStatus.FoundWithoutGeometry => FoundWithoutGeometryBrush,
        LinkedElementStatus.NotFound => NotFoundBrush,
        _ => ErrorBrush
    };

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
