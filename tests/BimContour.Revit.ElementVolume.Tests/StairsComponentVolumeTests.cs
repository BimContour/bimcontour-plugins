using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.ElementVolume.Core.Settings;
using BimContour.Revit.ElementVolume.Core.Volume;
using BimContour.Revit.ElementVolume.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.ElementVolume.Tests;

/// <summary>
///     Revit API tests for the category tree of the volume calculation: a stairs run and a stairs
///     landing are «Марши» and «Площадки» — subcategories of «Лестницы», not top-level categories —
///     while <c>Document.Settings.Categories</c> enumerates the top-level categories only. A category
///     list built from it used to drop those elements, so their volume never reached the parameter
///     and the Tangl/Power BI stairs article stayed without a volume.
/// </summary>
public sealed class StairsComponentVolumeTests : RevitApiTest
{
    private Document _document = null!;
    private StairsRun _run = null!;
    private StairsLanding _landing = null!;
    private Category _runCategory = null!;
    private Category _landingCategory = null!;

    [Before(Test)]
    public void SeedStairs()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
        (_run, _landing) = CreateStairsComponents();
        _runCategory = _run.Category!;
        _landingCategory = _landing.Category!;
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    /// <summary>
    ///     Documents the root cause the other tests guard: the stairs components are not elements of
    ///     the «Лестницы» category but of its subcategories, which top-level enumeration never sees.
    /// </summary>
    [Test]
    public async Task StairsComponents_AreSubcategoriesOfTheStairsCategory()
    {
        var stairs = _run.GetStairs();

        await Assert.That(_runCategory.Parent).IsNotNull();
        await Assert.That(_landingCategory.Parent).IsNotNull();
        await Assert.That(_runCategory.Parent!.Id.ToLong()).IsEqualTo(stairs.Category!.Id.ToLong());
        await Assert.That(_landingCategory.Parent!.Id.ToLong()).IsEqualTo(stairs.Category.Id.ToLong());
    }

    [Test]
    public async Task CategoryCatalog_ListsTheStairsComponentsUnderTheirParent()
    {
        var options = CreateService().ListCategories(_document);

        var runOption = options.FirstOrDefault(category => category.Id == _runCategory.Id.ToLong());
        var landingOption = options.FirstOrDefault(category => category.Id == _landingCategory.Id.ToLong());

        await Assert.That(runOption).IsNotNull();
        await Assert.That(landingOption).IsNotNull();
        await Assert.That(runOption!.Name.Contains(_runCategory.Name)).IsTrue();
        await Assert.That(runOption.Name.Contains(_runCategory.Parent!.Name)).IsTrue();
        await Assert.That(runOption.ParentId).IsEqualTo(_runCategory.Parent.Id.ToLong());
        await Assert.That(landingOption!.Name.Contains(_landingCategory.Name)).IsTrue();
        await Assert.That(landingOption.Name.Contains(_landingCategory.Parent!.Name)).IsTrue();
        await Assert.That(landingOption.ParentId).IsEqualTo(_landingCategory.Parent.Id.ToLong());
    }

    [Test]
    public async Task DefaultCategories_IncludeTheStairsComponents()
    {
        var defaults = CreateService().ListDefaultCategoryIds(_document);

        await Assert.That(defaults.Contains(_runCategory.Id.ToLong())).IsTrue();
        await Assert.That(defaults.Contains(_landingCategory.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task Calculate_StairsComponents_ReportsTheirVolume()
    {
        var settings = CreateSettings();
        var categoryIds = ComponentCategoryIds();

        var rows = CreateService().Calculate(_document, categoryIds, settings);

        var runRow = rows.SingleOrDefault(row => row.ElementId == _run.Id.ToLong());
        var landingRow = rows.SingleOrDefault(row => row.ElementId == _landing.Id.ToLong());

        await Assert.That(runRow).IsNotNull();
        await Assert.That(landingRow).IsNotNull();
        await Assert.That(runRow!.VolumeCubicMeters > 0).IsTrue();
        await Assert.That(landingRow!.VolumeCubicMeters > 0).IsTrue();
    }

    /// <summary>
    ///     The regression the report needs: the volume parameter is created, bound to the subcategories
    ///     and written on the stairs components, so the Tangl export carries the value.
    /// </summary>
    [Test]
    public async Task Write_CreatesTheParameterOnStairsComponents()
    {
        var service = CreateService();
        var settings = CreateSettings();
        var categoryIds = ComponentCategoryIds();
        var rows = service.Calculate(_document, categoryIds, settings);

        var result = service.Write(_document, categoryIds, settings, rows);

        await Assert.That(result.IsSuccess).IsTrue();
        var runRow = rows.Single(row => row.ElementId == _run.Id.ToLong());
        var landingRow = rows.Single(row => row.ElementId == _landing.Id.ToLong());
        await Assert.That(runRow.Status).IsEqualTo(VolumeStatus.Written);
        await Assert.That(landingRow.Status).IsEqualTo(VolumeStatus.Written);

        var freshRun = (StairsRun)_document.GetElement(_run.Id);
        var freshLanding = (StairsLanding)_document.GetElement(_landing.Id);
        var runParameter = freshRun.FindParameter(ElementVolumeSettings.DefaultParameterName);
        var landingParameter = freshLanding.FindParameter(ElementVolumeSettings.DefaultParameterName);

        await Assert.That(runParameter).IsNotNull();
        await Assert.That(landingParameter).IsNotNull();
        await Assert.That(ReadVolume(runParameter!)).IsEqualTo(runRow.VolumeCubicMeters).Within(0.001);
        await Assert.That(ReadVolume(landingParameter!)).IsEqualTo(landingRow.VolumeCubicMeters).Within(0.001);
    }

    private IReadOnlyList<long> ComponentCategoryIds()
    {
        return new[] { _runCategory.Id.ToLong(), _landingCategory.Id.ToLong() };
    }

    private static ElementVolumeService CreateService()
    {
        return new ElementVolumeService(
            new ProjectParameterFileService(NullLogger<ProjectParameterFileService>.Instance),
            NullLogger<ElementVolumeService>.Instance);
    }

    private static ElementVolumeSettings CreateSettings()
    {
        return new ElementVolumeSettings(
            ElementVolumeSettings.DefaultParameterName,
            ElementVolumeSettings.DefaultExcludedMaterials,
            true);
    }

    private static double ReadVolume(Parameter parameter)
    {
        return parameter.AsDouble().ToUnit(UnitTypeId.CubicMeters);
    }

    /// <summary>
    ///     Builds a stairs with a straight run and a landing in the fresh project document — the future
    ///     «Марши» and «Площадки» elements. The edit scope commits with a failure preprocessor: the
    ///     geometry may not match the levels exactly, and the tests need the created elements.
    /// </summary>
    private (StairsRun Run, StairsLanding Landing) CreateStairsComponents()
    {
        var levels = _document.CollectElements().OfClass<Level>().ToElements().Cast<Level>()
            .OrderBy(level => level.Elevation)
            .ToList();

        var baseLevel = levels.FirstOrDefault();
        var topLevel = levels.Skip(1).FirstOrDefault();

        if (baseLevel is null || topLevel is null)
        {
            using var transaction = new Transaction(_document, "Seed stairs levels");
            transaction.Start();
            baseLevel ??= Level.Create(_document, 0);
            topLevel ??= Level.Create(_document, baseLevel.Elevation + 3000d.FromMillimeters());
            transaction.Commit();
        }

        StairsRun run;
        StairsLanding landing;
        using (var scope = new StairsEditScope(_document, "Seed stairs"))
        {
            var stairsId = scope.Start(baseLevel!.Id, topLevel!.Id);

            using (var transaction = new Transaction(_document, "Create the stairs components"))
            {
                transaction.Start();

                var path = Line.CreateBound(
                    new XYZ(0, 0, baseLevel.Elevation),
                    new XYZ(10, 0, baseLevel.Elevation));
                run = StairsRun.CreateStraightRun(_document, stairsId, path, StairsRunJustification.Center);

                // Площадка примыкает к верхнему концу марша: на его отметке за последней ступенью.
                var landingElevation = run.TopElevation;
                var landingLoop = new CurveLoop();
                var corner1 = new XYZ(10, -1.5, landingElevation);
                var corner2 = new XYZ(13, -1.5, landingElevation);
                var corner3 = new XYZ(13, 1.5, landingElevation);
                var corner4 = new XYZ(10, 1.5, landingElevation);
                landingLoop.Append(Line.CreateBound(corner1, corner2));
                landingLoop.Append(Line.CreateBound(corner2, corner3));
                landingLoop.Append(Line.CreateBound(corner3, corner4));
                landingLoop.Append(Line.CreateBound(corner4, corner1));
                landing = StairsLanding.CreateSketchedLanding(_document, stairsId, landingLoop, landingElevation);

                transaction.Commit();
            }

            scope.Commit(new StairsFailurePreprocessor());
        }

        return (run, landing);
    }

    /// <summary>
    ///     Lets the stairs edit mode commit past the warnings its own geometry produces; an error
    ///     still rolls the commit back instead of leaving a half-built stairs in the document.
    /// </summary>
    private sealed class StairsFailurePreprocessor : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
        {
            failuresAccessor.DeleteAllWarnings();
            return FailureProcessingResult.Continue;
        }
    }
}
