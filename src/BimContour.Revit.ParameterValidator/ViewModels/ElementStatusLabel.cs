using System.Windows.Media;
using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     Russian labels and colors of the validation statuses, shared by the results table, its filter
///     and the report diagrams.
/// </summary>
internal static class ElementStatusLabel
{
    private static readonly Brush OkBrush = CreateBrush(0x2E, 0x7D, 0x32);
    private static readonly Brush MissingRequiredBrush = CreateBrush(0xEF, 0x6C, 0x00);
    private static readonly Brush InvalidValueBrush = CreateBrush(0xB8, 0x86, 0x0B);
    private static readonly Brush InvalidCodeBrush = CreateBrush(0xC6, 0x28, 0x28);
    private static readonly Brush MissingCodeBrush = CreateBrush(0xD8, 0x43, 0x15);
    private static readonly Brush NotParticipatingBrush = CreateBrush(0x75, 0x75, 0x75);

    public static string For(ValidationStatus status) => status switch
    {
        ValidationStatus.Ok => "В порядке",
        ValidationStatus.NotParticipating => "Не участвует",
        ValidationStatus.MissingCode => "Код не заполнен",
        ValidationStatus.InvalidCode => "Неверный код",
        ValidationStatus.MissingRequired => "Не заполнено",
        ValidationStatus.InvalidValue => "Неверное значение",
        _ => status.ToString()
    };

    public static Brush BrushFor(ValidationStatus status) => status switch
    {
        ValidationStatus.Ok => OkBrush,
        ValidationStatus.NotParticipating => NotParticipatingBrush,
        ValidationStatus.MissingCode => MissingCodeBrush,
        ValidationStatus.InvalidCode => InvalidCodeBrush,
        ValidationStatus.MissingRequired => MissingRequiredBrush,
        ValidationStatus.InvalidValue => InvalidValueBrush,
        _ => NotParticipatingBrush
    };

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
