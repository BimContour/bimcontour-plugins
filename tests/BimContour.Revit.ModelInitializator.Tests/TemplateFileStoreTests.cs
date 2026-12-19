using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Tests;

/// <summary>
///     Provides Revit API tests for loading template files: duplicate names land under their
///     resolved names without Revit suffixes, filter state survives the copy, and the load's
///     transaction group rolls everything back on failure.
/// </summary>
public sealed class TemplateFileStoreTests : RevitApiTest
{
    private Document _document = null!;
    private string _sourcePath = string.Empty;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
        _sourcePath = Path.Combine(Path.GetTempPath(), "BimContour.MI.Tests." + Guid.NewGuid().ToString("N") + ".rvt");
    }

    [After(Test)]
    public void Cleanup()
    {
        _document.Close(false);
        if (File.Exists(_sourcePath)) File.Delete(_sourcePath);
    }

    [Test]
    public async Task Load_ResolvedTemplateName_LandsCopyUnderResolvedNameAndRecreatesDependentView()
    {
        var source = Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            var viewFamilyTypeId = ViewFamilyTypeId(source, ViewFamily.Drafting);

            ElementId templateId;
            using (var transaction = new Transaction(source, "Seed template file"))
            {
                transaction.Start();

                // View template names are unique across the whole document (unlike regular view names,
                // which are unique per view type), so a file cannot hold two templates with one name.
                // Duplicate resolution is exercised against the target: the target already owns
                // «Дубль», and the user resolved the copy to «Дубль (2)».
                var template = ViewDrafting.Create(source, viewFamilyTypeId).CreateViewTemplate();
                template.Name = "Дубль";
                templateId = template.Id;

                var dependent = ViewDrafting.Create(source, viewFamilyTypeId);
                dependent.Name = "Вид1";
                dependent.ViewTemplateId = templateId;

                transaction.Commit();
            }

            source.SaveAs(_sourcePath);
        }
        finally
        {
            source.Close(false);
        }

        using (var transaction = new Transaction(_document, "Seed occupied template name"))
        {
            transaction.Start();
            var occupied = ViewDrafting.Create(_document, ViewFamilyTypeId(_document, ViewFamily.Drafting)).CreateViewTemplate();
            occupied.Name = "Дубль";
            transaction.Commit();
        }

        var decisions = new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("Дубль", TemplateFileElementKind.Template), "Дубль (2)", overwrite: false),
            new TemplateFileElementDecision(new TemplateFileElement("Вид1", TemplateFileElementKind.View), "Вид1", overwrite: false)
        };

        Store().Load(_document, _sourcePath, decisions);

        var templateNames = Views().Where(view => view.IsTemplate).Select(view => view.Name).ToList();
        await Assert.That(templateNames.Contains("Дубль")).IsTrue();
        await Assert.That(templateNames.Contains("Дубль (2)")).IsTrue();
        await Assert.That(templateNames.Any(name => name.StartsWith("Дубль", StringComparison.Ordinal)
                                                    && name != "Дубль"
                                                    && name != "Дубль (2)")).IsFalse();

        // The dependent view is recreated against exactly the template it referenced in the file.
        var dependentCopy = Views().FirstOrDefault(view => !view.IsTemplate && view.Name == "Вид1");
        await Assert.That(dependentCopy).IsNotNull();
        var dependentTemplate = dependentCopy!.ViewTemplateId.ToElement(_document) as View;
        await Assert.That(dependentTemplate?.Name).IsEqualTo("Дубль (2)");
    }

    [Test]
    public async Task Load_TemplateWithFilters_PreservesOrderOverridesAndVisibility()
    {
        var source = Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            var viewFamilyTypeId = ViewFamilyTypeId(source, ViewFamily.Drafting);
            var wallsCategoryId = new ElementId(BuiltInCategory.OST_Walls);

            using (var transaction = new Transaction(source, "Seed template file"))
            {
                transaction.Start();

                var template = ViewDrafting.Create(source, viewFamilyTypeId).CreateViewTemplate();
                template.Name = "С фильтрами";

                var firstFilter = ParameterFilterElement.Create(source, "Ф1", new[] { wallsCategoryId });
                var secondFilter = ParameterFilterElement.Create(source, "Ф2", new[] { wallsCategoryId });

                template.AddFilter(firstFilter.Id);
                template.AddFilter(secondFilter.Id);
                template.SetFilterOverrides(firstFilter.Id, new OverrideGraphicSettings().SetHalftone(true));
                template.SetFilterVisibility(secondFilter.Id, false);

                transaction.Commit();
            }

            source.SaveAs(_sourcePath);
        }
        finally
        {
            source.Close(false);
        }

        var decisions = new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("С фильтрами", TemplateFileElementKind.Template), "С фильтрами", overwrite: false)
        };

        Store().Load(_document, _sourcePath, decisions);

        var copied = Views().FirstOrDefault(view => view.IsTemplate && view.Name == "С фильтрами");
        await Assert.That(copied).IsNotNull();

        var ordered = copied!.GetOrderedFilters().ToList();
        await Assert.That(ordered.Count).IsEqualTo(2);
        await Assert.That((ordered[0].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф1");
        await Assert.That((ordered[1].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф2");
        await Assert.That(copied.GetFilterOverrides(ordered[0]).Halftone).IsTrue();
        await Assert.That(copied.GetFilterVisibility(ordered[1])).IsFalse();
    }

    [Test]
    public async Task Load_TemplateCreatedAfterItsFilters_PreservesAllFiltersByNames()
    {
        // The template gets the highest element id, so CopyElements returns its copy last, not
        // first: a positional id map would be shifted and the filters would be mixed up or lost.
        // The filters are matched by name instead.
        var source = Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            var viewFamilyTypeId = ViewFamilyTypeId(source, ViewFamily.Drafting);
            var wallsCategoryId = new ElementId(BuiltInCategory.OST_Walls);

            using (var transaction = new Transaction(source, "Seed template file"))
            {
                transaction.Start();

                var firstFilter = ParameterFilterElement.Create(source, "Ф1", new[] { wallsCategoryId });
                var secondFilter = ParameterFilterElement.Create(source, "Ф2", new[] { wallsCategoryId });

                var template = ViewDrafting.Create(source, viewFamilyTypeId).CreateViewTemplate();
                template.Name = "Фильтры раньше шаблона";
                template.AddFilter(firstFilter.Id);
                template.AddFilter(secondFilter.Id);
                template.SetFilterOverrides(firstFilter.Id, new OverrideGraphicSettings().SetHalftone(true));
                template.SetFilterVisibility(secondFilter.Id, false);

                transaction.Commit();
            }

            source.SaveAs(_sourcePath);
        }
        finally
        {
            source.Close(false);
        }

        var decisions = new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("Фильтры раньше шаблона", TemplateFileElementKind.Template), "Фильтры раньше шаблона", overwrite: false)
        };

        Store().Load(_document, _sourcePath, decisions);

        var copied = Views().FirstOrDefault(view => view.IsTemplate && view.Name == "Фильтры раньше шаблона");
        await Assert.That(copied).IsNotNull();

        var ordered = copied!.GetOrderedFilters().ToList();
        await Assert.That(ordered.Count).IsEqualTo(2);
        await Assert.That((ordered[0].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф1");
        await Assert.That((ordered[1].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф2");
        await Assert.That(copied.GetFilterOverrides(ordered[0]).Halftone).IsTrue();
        await Assert.That(copied.GetFilterVisibility(ordered[1])).IsFalse();
    }

    [Test]
    public async Task Load_FillPatternOverrides_RemapsPatternsByNameAndDropsMissing()
    {
        var source = Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            var viewFamilyTypeId = ViewFamilyTypeId(source, ViewFamily.Drafting);
            var wallsCategoryId = new ElementId(BuiltInCategory.OST_Walls);

            using (var transaction = new Transaction(source, "Seed template file"))
            {
                transaction.Start();

                var template = ViewDrafting.Create(source, viewFamilyTypeId).CreateViewTemplate();
                template.Name = "С паттернами";

                var firstFilter = ParameterFilterElement.Create(source, "П1", new[] { wallsCategoryId });
                var secondFilter = ParameterFilterElement.Create(source, "П2", new[] { wallsCategoryId });
                template.AddFilter(firstFilter.Id);
                template.AddFilter(secondFilter.Id);

                // A drafting pattern the target also owns: the override must be remapped to the
                // target's own pattern element, the source id means nothing in the target.
                var keptPattern = FillPatternElement.Create(
                    source,
                    new FillPattern("ШтрихТест", FillPatternTarget.Drafting, FillPatternHostOrientation.ToHost, 0.0, 1.0));
                var keptOverrides = new OverrideGraphicSettings();
                keptOverrides.SetSurfaceForegroundPatternId(keptPattern.Id);
                template.SetFilterOverrides(firstFilter.Id, keptOverrides);

                // A pattern the target does not own: the override must drop it instead of failing
                // SetFilterOverrides mid-transfer.
                var lostPattern = FillPatternElement.Create(
                    source,
                    new FillPattern("НетВМодели", FillPatternTarget.Drafting, FillPatternHostOrientation.ToHost, 0.0, 1.0));
                var lostOverrides = new OverrideGraphicSettings();
                lostOverrides.SetSurfaceForegroundPatternId(lostPattern.Id);
                template.SetFilterOverrides(secondFilter.Id, lostOverrides);

                transaction.Commit();
            }

            source.SaveAs(_sourcePath);
        }
        finally
        {
            source.Close(false);
        }

        using (var transaction = new Transaction(_document, "Seed target pattern"))
        {
            transaction.Start();
            FillPatternElement.Create(
                _document,
                new FillPattern("ШтрихТест", FillPatternTarget.Drafting, FillPatternHostOrientation.ToHost, 0.0, 1.0));
            transaction.Commit();
        }

        var decisions = new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("С паттернами", TemplateFileElementKind.Template), "С паттернами", overwrite: false)
        };

        Store().Load(_document, _sourcePath, decisions);

        var copied = Views().FirstOrDefault(view => view.IsTemplate && view.Name == "С паттернами");
        await Assert.That(copied).IsNotNull();

        var ordered = copied!.GetOrderedFilters().ToList();
        await Assert.That(ordered.Count).IsEqualTo(2);
        await Assert.That((ordered[0].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("П1");
        await Assert.That((ordered[1].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("П2");

        var targetPattern = _document.CollectElements()
            .OfClass<FillPatternElement>()
            .Cast<FillPatternElement>()
            .First(pattern => pattern.Name == "ШтрихТест");
        await Assert.That(copied.GetFilterOverrides(ordered[0]).SurfaceForegroundPatternId).IsEqualTo(targetPattern.Id);
        await Assert.That(copied.GetFilterOverrides(ordered[1]).SurfaceForegroundPatternId).IsEqualTo(ElementId.InvalidElementId);
    }

    [Test]
    public async Task MapFilterIdsByName_ShuffledCopiedIds_MatchesByNamesNotPositions()
    {
        // A direct test of the map: the copied id pool is shuffled on purpose (CopyElements
        // returns ids in an unspecified order), the map must resolve the filters by name.
        ElementId firstId;
        ElementId secondId;
        View template;
        using (var transaction = new Transaction(_document, "Seed map filters"))
        {
            transaction.Start();
            var viewFamilyTypeId = ViewFamilyTypeId(_document, ViewFamily.Drafting);
            template = ViewDrafting.Create(_document, viewFamilyTypeId).CreateViewTemplate();
            template.Name = "Карта";

            var first = ParameterFilterElement.Create(_document, "Ф1", new[] { new ElementId(BuiltInCategory.OST_Walls) });
            var second = ParameterFilterElement.Create(_document, "Ф2", new[] { new ElementId(BuiltInCategory.OST_Walls) });
            firstId = first.Id;
            secondId = second.Id;

            template.AddFilter(firstId);
            template.AddFilter(secondId);
            transaction.Commit();
        }

        var state = new List<ViewFilterState>
        {
            new(firstId, "Ф1", new OverrideGraphicSettings(), true, new Dictionary<ElementId, string>()),
            new(secondId, "Ф2", new OverrideGraphicSettings(), true, new Dictionary<ElementId, string>())
        };

        // The pool is shuffled and contains a non-filter element (the template view itself),
        // which the map must ignore.
        var shuffled = new List<ElementId> { secondId, template.Id, firstId };
        var map = FilterTransfer.MapFilterIdsByName(_document, template, state, shuffled, NullLogger.Instance);

        await Assert.That(map.Count).IsEqualTo(2);
        await Assert.That(map[firstId]).IsEqualTo(firstId);
        await Assert.That(map[secondId]).IsEqualTo(secondId);
    }

    [Test]
    public async Task Load_SolidLinePatternOverride_KeepsFiltersAndPattern()
    {
        // The built-in solid line pattern id is negative and document-independent: Capture must
        // not dereference it (GetElement throws on negative ids in R22/R23) and must not fail,
        // otherwise the whole filter state of the template is dropped.
        var source = Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            var viewFamilyTypeId = ViewFamilyTypeId(source, ViewFamily.Drafting);
            var wallsCategoryId = new ElementId(BuiltInCategory.OST_Walls);

            using (var transaction = new Transaction(source, "Seed template file"))
            {
                transaction.Start();

                var template = ViewDrafting.Create(source, viewFamilyTypeId).CreateViewTemplate();
                template.Name = "С solid-линией";

                var firstFilter = ParameterFilterElement.Create(source, "Ф1", new[] { wallsCategoryId });
                var secondFilter = ParameterFilterElement.Create(source, "Ф2", new[] { wallsCategoryId });
                template.AddFilter(firstFilter.Id);
                template.AddFilter(secondFilter.Id);

                var overrides = new OverrideGraphicSettings();
                overrides.SetProjectionLinePatternId(LinePatternElement.GetSolidPatternId());
                template.SetFilterOverrides(firstFilter.Id, overrides);

                transaction.Commit();
            }

            source.SaveAs(_sourcePath);
        }
        finally
        {
            source.Close(false);
        }

        var decisions = new[]
        {
            new TemplateFileElementDecision(new TemplateFileElement("С solid-линией", TemplateFileElementKind.Template), "С solid-линией", overwrite: false)
        };

        Store().Load(_document, _sourcePath, decisions);

        var copied = Views().FirstOrDefault(view => view.IsTemplate && view.Name == "С solid-линией");
        await Assert.That(copied).IsNotNull();

        var ordered = copied!.GetOrderedFilters().ToList();
        await Assert.That(ordered.Count).IsEqualTo(2);
        await Assert.That((ordered[0].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф1");
        await Assert.That((ordered[1].ToElement(_document) as ParameterFilterElement)?.Name).IsEqualTo("Ф2");
        await Assert.That(copied.GetFilterOverrides(ordered[0]).ProjectionLinePatternId)
            .IsEqualTo(LinePatternElement.GetSolidPatternId());
    }

    [Test]
    public async Task Load_TransactionGroup_RollsBackCommittedInnerTransactionOnFailure()
    {
        // Mirrors TemplateFileStore.Load's group structure: a committed inner transaction stays
        // undoable until Assimilate, so a failure after it leaves nothing behind.
        using (var group = new TransactionGroup(_document, "ModelInitializator: Load template file"))
        {
            group.Start();
            try
            {
                using (var transaction = new Transaction(_document, "ModelInitializator: Load template file"))
                {
                    transaction.Start();
                    var view = ViewDrafting.Create(_document, ViewFamilyTypeId(_document, ViewFamily.Drafting));
                    view.Name = "До падения";
                    transaction.Commit();
                }

                throw new InvalidOperationException("имитация падения загрузки");
            }
            catch
            {
                group.RollBack();
            }
        }

        await Assert.That(Views().Any(view => view.Name == "До падения")).IsFalse();
    }

    [Test]
    public async Task Build_OccupiedName_KeepsExactNameWithoutRevitSuffix()
    {
        // View names are unique per view type: a 3D view may hold a name a drafting view takes.
        // Occupying the name with the same view type would make the final rename impossible.
        using (var transaction = new Transaction(_document, "Seed occupied name"))
        {
            transaction.Start();
            var occupied = View3D.CreateIsometric(_document, ViewFamilyTypeId(_document, ViewFamily.ThreeDimensional));
            occupied.Name = "Занято";
            transaction.Commit();
        }

        var builder = new ViewBuilder(new PortableKeyResolver());
        var definition = new CoreDefs.ViewDefinition(
            "Занято",
            CoreDefs.ViewKind.Drafting,
            string.Empty,
            string.Empty,
            string.Empty,
            0,
            string.Empty,
            Array.Empty<CoreDefs.ViewFilter>(),
            Array.Empty<CoreDefs.CategoryVisibility>());

        View created;
        using (var transaction = new Transaction(_document, "Build view"))
        {
            transaction.Start();
            created = builder.Build(_document, definition, "Занято");
            transaction.Commit();
        }

        await Assert.That(created.Name).IsEqualTo("Занято");
    }

    private TemplateFileStore Store()
        => new(NullLogger<TemplateFileStore>.Instance, new ViewBuilder(new PortableKeyResolver()));

    private List<View> Views()
    {
        return _document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .ToList();
    }

    private static ElementId ViewFamilyTypeId(Document document, ViewFamily family)
    {
        var familyType = document.CollectElements()
            .OfClass<ViewFamilyType>()
            .Cast<ViewFamilyType>()
            .FirstOrDefault(candidate => candidate.ViewFamily == family);

        return familyType?.Id ?? ElementId.InvalidElementId;
    }
}
