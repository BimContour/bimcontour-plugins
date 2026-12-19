using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.Ui.Appearance;
using OxyPlot;
using OxyPlot.Series;
using Wpf.Ui.Appearance;

namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     Builds the pie diagrams of the «Дашборд»: one per dimension of the run — the reported
///     difference kinds and the geometry check. The diagrams are read-only: the category table and
///     the counter cards are the interactive parts of the tab.
/// </summary>
internal static class ComparisonChartFactory
{
    private static readonly OxyColor OnlyInOriginalColor = OxyColor.FromRgb(0xC6, 0x28, 0x28);
    private static readonly OxyColor OnlyInModifiedColor = OxyColor.FromRgb(0x2E, 0x7D, 0x32);
    private static readonly OxyColor CodeChangedColor = OxyColor.FromRgb(0xEF, 0x6C, 0x00);
    private static readonly OxyColor CodeAddedColor = OxyColor.FromRgb(0x1B, 0x5E, 0xD6);
    private static readonly OxyColor CodeLostColor = OxyColor.FromRgb(0x6A, 0x1B, 0x9A);
    private static readonly OxyColor GeometryChangedColor = OxyColor.FromRgb(0x00, 0x83, 0x8F);
    private static readonly OxyColor GeometryEqualColor = OxyColor.FromRgb(0x2E, 0x7D, 0x32);
    private static readonly OxyColor GeometryUnavailableColor = OxyColor.FromRgb(0x9E, 0x9E, 0x9E);

    /// <summary>An empty diagram of the dashboard style: an empty plot without a series.</summary>
    public static PlotModel CreateEmpty() => CreateChart();

    /// <summary>
    ///     The reported differences by kind: the six rows of the results table as one pie. The diagram
    ///     is built from the summary, so it always matches the counter cards.
    /// </summary>
    public static PlotModel CreateKindChart(ComparisonSummary summary)
    {
        var model = CreateChart();
        var series = CreatePieSeries();

        AddSlice(series, "Только в старой", summary.OnlyInOriginalCount, OnlyInOriginalColor);
        AddSlice(series, "Только в новой", summary.OnlyInModifiedCount, OnlyInModifiedColor);
        AddSlice(series, "Код изменился", summary.CodeChangedCount, CodeChangedColor);
        AddSlice(series, "Код появился", summary.CodeAddedCount, CodeAddedColor);
        AddSlice(series, "Код пропал", summary.CodeLostCount, CodeLostColor);
        AddSlice(series, "Геометрия изменилась", summary.GeometryChangedCount, GeometryChangedColor);

        model.Series.Add(series);
        return model;
    }

    /// <summary>
    ///     The geometry dimension of the matched pairs: changed, equal within the tolerance and not
    ///     read. It is a separate diagram because geometry is a separate dimension: a pair with a
    ///     changed code can change its geometry as well.
    /// </summary>
    public static PlotModel CreateGeometryChart(ComparisonSummary summary)
    {
        var model = CreateChart();
        var series = CreatePieSeries();

        AddSlice(series, "Изменилась", summary.GeometryChangedCount, GeometryChangedColor);
        AddSlice(series, "Без изменений", summary.GeometryEqualCount, GeometryEqualColor);
        AddSlice(series, "Нет данных", summary.GeometryUnavailableCount, GeometryUnavailableColor);

        model.Series.Add(series);
        return model;
    }

    private static void AddSlice(PieSeries series, string label, int count, OxyColor color)
    {
        if (count <= 0) return;

        series.Slices.Add(new PieSlice(label, count)
        {
            Fill = color
        });
    }

    private static PlotModel CreateChart() => new()
    {
        Background = OxyColors.Transparent,
        TextColor = LabelColor(),
        IsLegendVisible = false
    };

    private static PieSeries CreatePieSeries() => new()
    {
        StartAngle = -90,
        AngleSpan = 360,
        Diameter = 0.55,
        Stroke = OxyColors.Transparent,
        StrokeThickness = 0,
        InsideLabelFormat = null,
        OutsideLabelFormat = "{1}: {0:0}",
        TickRadialLength = 6,
        TickHorizontalLength = 8,
        TickLabelDistance = 2,
        FontSize = 10
    };

    /// <summary>The label and tick color: readable on the light and on the dark Revit theme.</summary>
    private static OxyColor LabelColor() => Theme.ResolveTheme() == ApplicationTheme.Dark
        ? OxyColor.FromRgb(0xE6, 0xE6, 0xE6)
        : OxyColor.FromRgb(0x33, 0x33, 0x33);
}
