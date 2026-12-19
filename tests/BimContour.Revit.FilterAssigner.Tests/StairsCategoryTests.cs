using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.ElementFilter;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Regression tests for the category tree the assignment filter is built from: a stairs run and a
///     stairs landing are «Марши» and «Площадки» — the subcategories of «Лестницы», not top-level
///     categories — while <c>Document.Settings.Categories</c> enumerates the top-level categories only.
///     A model-category set built from it used to drop those elements from every run, so an assignment
///     never reached them and no result row reported the miss.
/// </summary>
public sealed class StairsCategoryTests : RevitApiTest
{
    private Document _document = null!;
    private StairsRun _run = null!;

    [Before(Test)]
    public void SeedStairs()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
        _run = CreateStairsRun();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    /// <summary>
    ///     Documents the root cause the other tests guard: a stairs run is not an element of the
    ///     «Лестницы» category but of its subcategory, which top-level enumeration never sees.
    /// </summary>
    [Test]
    public async Task StairsRun_CategoryIsASubcategoryOfTheStairsCategory()
    {
        var stairs = _run.GetStairs();
        var runCategory = _run.Category!;

        await Assert.That(runCategory.Parent).IsNotNull();
        await Assert.That(runCategory.Parent!.Id.ToLong()).IsEqualTo(stairs.Category!.Id.ToLong());
        await Assert.That(runCategory.Id.ToLong()).IsNotEqualTo(stairs.Category.Id.ToLong());
    }

    /// <summary>
    ///     The reported bug: an empty category filter means «every model category», and the stairs
    ///     components are part of the model even though their categories are not in the top-level set.
    /// </summary>
    [Test]
    public async Task StairsRun_NoCategoryFilter_IsPartOfTheModelSet()
    {
        var resolution = Resolve(EmptyFilter());

        await Assert.That(resolution.Warning).IsNull();
        await Assert.That(Ids(resolution).Contains(_run.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task StairsCategoryIncluded_SelectsItsSubcategoryElements()
    {
        var stairs = _run.GetStairs();

        var resolution = Resolve(new ElementFilterDefinition(
            new[] { "OST_Stairs" },
            Array.Empty<ParameterEqualityRule>()));

        var ids = Ids(resolution);
        await Assert.That(ids.Contains(stairs.Id.ToLong())).IsTrue();
        await Assert.That(ids.Contains(_run.Id.ToLong())).IsTrue();
    }

    [Test]
    public async Task StairsCategoryExcluded_SkipsItsSubcategoryElements()
    {
        var stairs = _run.GetStairs();

        var resolution = Resolve(EmptyFilter(), "OST_Stairs");

        var ids = Ids(resolution);
        await Assert.That(ids.Contains(stairs.Id.ToLong())).IsFalse();
        await Assert.That(ids.Contains(_run.Id.ToLong())).IsFalse();
        await Assert.That(resolution.ExcludedCount >= 2).IsTrue();
    }

    /// <summary>
    ///     A subcategory is selectable on its own: the catalog offers it under the parent's name
    ///     («Лестницы: Марши»), otherwise the user could not include or exclude stairs components.
    /// </summary>
    [Test]
    public async Task CategoryCatalog_ListsTheStairsRunSubcategoryUnderItsParent()
    {
        var option = new FilterCatalogService()
            .ListCategories(_document)
            .FirstOrDefault(candidate => candidate.BuiltInName == "OST_StairsRuns");

        await Assert.That(option).IsNotNull();
        await Assert.That(option!.DisplayName.Contains(_run.Category!.Name)).IsTrue();
        await Assert.That(option.DisplayName.Contains(_run.Category.Parent!.Name)).IsTrue();
    }

    /// <summary>
    ///     Builds a stairs with one straight run in the fresh project document. The edit scope commits
    ///     with a failure preprocessor: the run geometry may not match the risers the levels ask for,
    ///     and the tests need the created elements, not a tidy stair.
    /// </summary>
    private StairsRun CreateStairsRun()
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
        using (var scope = new StairsEditScope(_document, "Seed stairs"))
        {
            var stairsId = scope.Start(baseLevel!.Id, topLevel!.Id);

            using (var transaction = new Transaction(_document, "Create the stairs run"))
            {
                transaction.Start();
                var path = Line.CreateBound(
                    new XYZ(0, 0, baseLevel.Elevation),
                    new XYZ(10, 0, baseLevel.Elevation));
                run = StairsRun.CreateStraightRun(_document, stairsId, path, StairsRunJustification.Center);
                transaction.Commit();
            }

            scope.Commit(new StairsFailurePreprocessor());
        }

        return run;
    }

    private FilterResolution Resolve(ElementFilterDefinition filter, params string[] excludedCategories)
    {
        var configuration = new AssignmentConfiguration(
            "Stairs category test",
            AssignmentScope.AllInProject,
            filter,
            excludedCategories,
            new[] { new AssignmentRule("Марка", "unused") });

        return new ElementFilterResolver().Resolve(_document, configuration);
    }

    private static ElementFilterDefinition EmptyFilter()
    {
        return new ElementFilterDefinition(Array.Empty<string>(), Array.Empty<ParameterEqualityRule>());
    }

    private static long[] Ids(FilterResolution resolution)
    {
        return resolution.Elements.Select(element => element.Id.ToLong()).OrderBy(id => id).ToArray();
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
