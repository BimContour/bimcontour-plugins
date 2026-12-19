using BimContour.Revit.ParameterValidator.Core.Validation;
using BimContour.Revit.Ui.Appearance;
using OxyPlot;
using Wpf.Ui.Appearance;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     The colors of the report diagrams: the semantic color of every validation status and the
///     palette of the category pie. The label color follows the current Revit theme.
/// </summary>
internal static class ChartColors
{
    private static readonly OxyColor[] CategoryPalette =
    {
        OxyColor.FromRgb(0x4E, 0x79, 0xA7),
        OxyColor.FromRgb(0xF2, 0x8E, 0x2B),
        OxyColor.FromRgb(0xE1, 0x57, 0x59),
        OxyColor.FromRgb(0x76, 0xB7, 0xB2),
        OxyColor.FromRgb(0x59, 0xA1, 0x4F),
        OxyColor.FromRgb(0xED, 0xC9, 0x48),
        OxyColor.FromRgb(0xB0, 0x7A, 0xA1),
        OxyColor.FromRgb(0xFF, 0x9D, 0xA7)
    };

    public static OxyColor ForStatus(ValidationStatus status) => status switch
    {
        ValidationStatus.Ok => OxyColor.FromRgb(0x2E, 0x7D, 0x32),
        ValidationStatus.MissingRequired => OxyColor.FromRgb(0xEF, 0x6C, 0x00),
        ValidationStatus.InvalidValue => OxyColor.FromRgb(0xB8, 0x86, 0x0B),
        ValidationStatus.MissingCode => OxyColor.FromRgb(0xD8, 0x43, 0x15),
        ValidationStatus.InvalidCode => OxyColor.FromRgb(0xC6, 0x28, 0x28),
        ValidationStatus.NotParticipating => OxyColor.FromRgb(0x75, 0x75, 0x75),
        _ => OxyColors.Gray
    };

    public static OxyColor ForCategory(int index) =>
        CategoryPalette[index % CategoryPalette.Length];

    /// <summary>The «Остальные» sector of the category pie.</summary>
    public static OxyColor OtherCategory => OxyColor.FromRgb(0x9E, 0x9E, 0x9E);

    /// <summary>The label and tick color: readable on the light and on the dark Revit theme.</summary>
    public static OxyColor Label => Theme.ResolveTheme() == ApplicationTheme.Dark
        ? OxyColor.FromRgb(0xE6, 0xE6, 0xE6)
        : OxyColor.FromRgb(0x33, 0x33, 0x33);
}
