using System;
using Autodesk.Revit.UI;
using BimContour.Revit.SmartContour.Core.Results;
using BimContour.Revit.SmartContour.Core.Settings;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.SmartContour.Services;

/// <summary>
///     Runs either contour tool on the Revit thread. The engine only dispatches to the two services;
///     it exists so a view model depends on one entry point instead of both services.
/// </summary>
public sealed class ContourEngine
{
    private readonly ViewCropContourService _cropService;
    private readonly FloorUnionContourService _floorService;

    public ContourEngine(ViewCropContourService cropService, FloorUnionContourService floorService)
    {
        _cropService = cropService ?? throw new ArgumentNullException(nameof(cropService));
        _floorService = floorService ?? throw new ArgumentNullException(nameof(floorService));
    }

    /// <summary>Builds and applies the crop contour of the active plan view.</summary>
    public ContourRunResult BuildCrop(
        UIApplication uiApplication,
        CropContourOptions options,
        Action<ProgressReport>? progress = null) =>
        _cropService.Build(uiApplication, options, progress);

    /// <summary>Builds the union contour of the selected or active-level floors and draws it.</summary>
    public ContourRunResult BuildUnion(
        UIApplication uiApplication,
        UnionContourOptions options,
        Action<ProgressReport>? progress = null) =>
        _floorService.Build(uiApplication, options, progress);
}
