using System;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Builds the union contour of the selected floors (or of the floors of the active level) and
///     optionally draws its perimeter, opening and inner-edge lines on the active plan.
/// </summary>
public sealed class FloorUnionContourService
{
    private readonly FloorContourReader _reader;
    private readonly ContourLineWriter _lineWriter;

    public FloorUnionContourService(FloorContourReader reader, ContourLineWriter lineWriter)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _lineWriter = lineWriter ?? throw new ArgumentNullException(nameof(lineWriter));
    }

    /// <summary>
    ///     Builds the union contour and draws the lines when the options request it. A plan view is
    ///     required because the contour is drawn as detail lines on it.
    /// </summary>
    public ContourRunResult Build(
        UIApplication uiApplication,
        UnionContourOptions options,
        Action<ProgressReport>? progress = null)
    {
        if (uiApplication is null) throw new ArgumentNullException(nameof(uiApplication));
        if (options is null) throw new ArgumentNullException(nameof(options));

        var read = _reader.Read(uiApplication, options, progress);
        if (!read.Union.HasContour)
            return ContourResultFactory.ForUnion(read.Union, read.Floors.Count, options.ShowInnerEdges);

        if (options.CreateLines)
        {
            progress?.Invoke(new ProgressReport("Создание линий контура…", 1, 1));
            _lineWriter.Write(read.View, read.Union, options, progress);
        }

        return ContourResultFactory.ForUnion(read.Union, read.Floors.Count, options.ShowInnerEdges);
    }
}
