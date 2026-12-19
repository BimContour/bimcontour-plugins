using System;
using System.Linq;
using System.Windows.Input;
using OxyPlot;
using OxyPlot.Series;
using OxyPlot.Wpf;

namespace BimContour.Revit.ParameterValidator.Views;

/// <summary>
///     Maps a click on a pie plot to the index of the sector under the mouse. OxyPlot's
///     <see cref="PieSeries" /> has no public slice angle, so the angle is computed the same way the
///     series renders it: the slice spans <c>AngleSpan * value / total</c> degrees from the series
///     start angle, clockwise in the screen coordinate system (Y points down).
/// </summary>
internal static class PieSliceHitTester
{
    /// <summary>The clicked sector index, or -1 when the click misses the pie.</summary>
    public static int FindSlice(PlotView view, MouseButtonEventArgs args)
    {
        if (view.ActualModel is not { } model || model.Series.Count == 0) return -1;
        if (model.Series[0] is not PieSeries series || series.Slices.Count == 0) return -1;

        var area = model.PlotArea;
        if (area.Width <= 0 || area.Height <= 0) return -1;

        var point = args.GetPosition(view);
        var centerX = (area.Left + area.Right) / 2;
        var centerY = (area.Top + area.Bottom) / 2;
        var dx = point.X - centerX;
        var dy = point.Y - centerY;

        // The outer arc of a slice sits at radius * (Diameter - ExplodedDistance); an exploded
        // sector is shifted outward by ExplodedDistance * radius, so its outer band reaches
        // radius * (Diameter + ExplodedDistance). Anything beyond that is plot margin, not a sector.
        var radius = Math.Min(area.Width, area.Height) / 2;
        var limit = radius * (series.Diameter + series.ExplodedDistance);
        if ((dx * dx) + (dy * dy) > limit * limit) return -1;

        var total = series.Slices.Sum(slice => slice.Value);
        if (total <= 0) return -1;

        var clickAngle = Normalize(Math.Atan2(dy, dx) * 180 / Math.PI);
        var relative = Normalize(clickAngle - Normalize(series.StartAngle));

        var boundary = 0.0;
        for (var index = 0; index < series.Slices.Count; index++)
        {
            var span = series.AngleSpan * series.Slices[index].Value / total;
            if (relative >= boundary && relative < boundary + span) return index;

            boundary += span;
        }

        return -1;
    }

    private static double Normalize(double degrees)
    {
        var value = degrees % 360;
        return value < 0 ? value + 360 : value;
    }
}
