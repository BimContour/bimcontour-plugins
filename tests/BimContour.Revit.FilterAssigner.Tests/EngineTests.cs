using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.ElementFilter;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     End-to-end Revit API tests for <see cref="FilterAssignerEngine" />: one transaction writes the
///     values, the per-document configuration is stored in the same transaction, and a filter that
///     cannot be resolved aborts before anything is written.
/// </summary>
public sealed class EngineTests : RevitApiTest
{
    private Document _document = null!;
    private Wall _firstWall = null!;
    private Wall _secondWall = null!;
    private Floor _floor = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed model");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level
                    ?? Level.Create(_document, 0);

        _firstWall = Wall.Create(_document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), level.Id, false);
        _firstWall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Alpha");
        _secondWall = Wall.Create(_document, Line.CreateBound(new XYZ(0, 5, 0), new XYZ(5, 5, 0)), level.Id, false);
        _secondWall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Alpha2");

        var profile = new CurveLoop();
        profile.Append(Line.CreateBound(new XYZ(10, 0, 0), new XYZ(15, 0, 0)));
        profile.Append(Line.CreateBound(new XYZ(15, 0, 0), new XYZ(15, 5, 0)));
        profile.Append(Line.CreateBound(new XYZ(15, 5, 0), new XYZ(10, 5, 0)));
        profile.Append(Line.CreateBound(new XYZ(10, 5, 0), new XYZ(10, 0, 0)));
        var floorType = Floor.GetDefaultFloorType(_document, false);
        _floor = Floor.Create(_document, new List<CurveLoop> { profile }, floorType, level.Id);
        _floor.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Beta");
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Apply_InstanceRule_WritesEveryMatchedElementAndReportsProgress()
    {
        var reports = new List<ProgressReport>();

        var result = Apply(Configuration(new[] { "OST_Walls" }, MarkRule("Engine value")), reports.Add);

        await Assert.That(result.TotalMatched).IsEqualTo(2);
        await Assert.That(result.Rows.Count).IsEqualTo(2);
        await Assert.That(result.AppliedCount).IsEqualTo(2);
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Engine value");
        await Assert.That(CurrentMark(_secondWall)).IsEqualTo("Engine value");
        await Assert.That(CurrentMark(_floor)).IsEqualTo("Beta");
        // Two per-element write reports plus the final «Фиксация изменений…» phase the engine reports
        // before the transaction commit.
        await Assert.That(reports.Count).IsEqualTo(3);
        await Assert.That(reports[reports.Count - 1].Message).IsEqualTo("Фиксация изменений…");
        await Assert.That(reports[reports.Count - 1].Processed).IsEqualTo(2);
        await Assert.That(reports[reports.Count - 1].Total).IsEqualTo(2);
    }

    [Test]
    public async Task Apply_CategoryFilter_WritesOnlyTheTargetCategory()
    {
        var result = Apply(Configuration(new[] { "OST_Floors" }, MarkRule("Floor only")));

        await Assert.That(result.TotalMatched).IsEqualTo(1);
        await Assert.That(result.AppliedCount).IsEqualTo(1);
        await Assert.That(CurrentMark(_floor)).IsEqualTo("Floor only");
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Alpha");
        await Assert.That(CurrentMark(_secondWall)).IsEqualTo("Alpha2");
    }

    [Test]
    public async Task Apply_TypeRule_WritesOncePerTypeAndReportsWrittenToType()
    {
        var result = Apply(Configuration(
            new[] { "OST_Walls" },
            new AssignmentRule(TypeCommentsName(), "Type comment", TargetKind.Type)));

        await Assert.That(result.TotalMatched).IsEqualTo(2);
        await Assert.That(result.Rows.Count).IsEqualTo(2);
        await Assert.That(result.AppliedCount + result.ConvertedCount).IsEqualTo(1);
        await Assert.That(result.WrittenToTypeCount).IsEqualTo(1);
        await Assert.That(TypeComments()).IsEqualTo("Type comment");
    }

    [Test]
    public async Task Apply_OverwriteDisabled_KeepsExistingValues()
    {
        var settings = new AppSettings { OverwriteExistingValues = false };

        var result = Apply(Configuration(new[] { "OST_Walls" }, MarkRule("New value")), settings: settings);

        await Assert.That(result.UnchangedCount).IsEqualTo(2);
        await Assert.That(result.AppliedCount).IsEqualTo(0);
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Alpha");
        await Assert.That(CurrentMark(_secondWall)).IsEqualTo("Alpha2");
    }

    [Test]
    public async Task Apply_OrFilter_ExcludedCountCountsOnlyMatchedElements()
    {
        var configuration = new AssignmentConfiguration(
            "Or exclusions",
            AssignmentScope.AllInProject,
            new ElementFilterDefinition(
                Array.Empty<string>(),
                new[] { new ParameterEqualityRule(MarkName(), "Alpha") },
                ElementFilterLogic.Or),
            new[] { "OST_Floors" },
            new[] { MarkRule("Or value") });

        var result = Apply(configuration);

        // Only the first wall matches the OR rule; the excluded floor never matched, so it is not
        // counted as an exclusion.
        await Assert.That(result.TotalMatched).IsEqualTo(1);
        await Assert.That(result.ExcludedCount).IsEqualTo(0);
        await Assert.That(result.Rows.Count).IsEqualTo(1);
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Or value");
        await Assert.That(CurrentMark(_floor)).IsEqualTo("Beta");
    }

    [Test]
    public async Task Apply_UnresolvableFilter_ThrowsBeforeWritingAnything()
    {
        var configuration = ConfigurationWithFilter(
            Array.Empty<string>(),
            MarkRule("Must not be written"),
            new ParameterEqualityRule("НетТакогоПараметраXYZ", "x"));

        await Assert.That(() => Apply(configuration)).Throws<InvalidOperationException>();
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Alpha");
        await Assert.That(CurrentMark(_secondWall)).IsEqualTo("Alpha2");
        await Assert.That(Store().Load(_document)).IsNull();
    }

    [Test]
    public async Task Apply_ExcludedCategory_TotalMatchedCountsBeforeExclusions()
    {
        var result = Apply(ConfigurationWithExclusions(
            new[] { "OST_Walls", "OST_Floors" },
            MarkRule("Counted"),
            new[] { "OST_Floors" }));

        // The filter matched the two seeded walls and the floor (three elements); the floor was then
        // excluded from the run, so two rows remain while TotalMatched keeps all three.
        await Assert.That(result.TotalMatched).IsEqualTo(3);
        await Assert.That(result.ExcludedCount).IsEqualTo(1);
        await Assert.That(result.Rows.Count).IsEqualTo(2);
        await Assert.That(CurrentMark(_firstWall)).IsEqualTo("Counted");
        await Assert.That(CurrentMark(_secondWall)).IsEqualTo("Counted");
        await Assert.That(CurrentMark(_floor)).IsEqualTo("Beta");
    }

    [Test]
    public async Task Apply_PersistsTheConfigurationInTheDocument()
    {
        Apply(ConfigurationWithExclusions(
            new[] { "OST_Walls" },
            MarkRule("Stored"),
            new[] { "OST_Floors" }));

        var stored = Store().Load(_document);
        await Assert.That(stored).IsNotNull();
        await Assert.That(stored!.Name).IsEqualTo("Engine test");
        await Assert.That(stored.Scope).IsEqualTo(AssignmentScope.AllInProject);
        await Assert.That(stored.Filter.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls" });
        await Assert.That(stored.ExcludedCategories).IsEquivalentTo(new[] { "OST_Floors" });
        await Assert.That(stored.Rules.Count).IsEqualTo(1);
        await Assert.That(stored.Rules[0].TargetParameterName).IsEqualTo(MarkName());
        await Assert.That(stored.Rules[0].ConstantValue).IsEqualTo("Stored");
        await Assert.That(stored.Rules[0].TargetKind).IsEqualTo(TargetKind.Instance);
    }

    private AssignmentResult Apply(
        AssignmentConfiguration configuration,
        Action<ProgressReport>? progress = null,
        AppSettings? settings = null)
    {
        var engine = new FilterAssignerEngine(
            NullLogger<FilterAssignerEngine>.Instance,
            new ElementFilterResolver(),
            new ConstantValueWriter(new FilterCatalogService()),
            Store());

        return engine.Apply(
            _document,
            configuration,
            settings ?? new AppSettings(),
            progress);
    }

    private static DocumentSettingsStore Store() =>
        new(new ConfigurationSerializer());

    private AssignmentConfiguration Configuration(string[] categories, params AssignmentRule[] rules) =>
        new(
            "Engine test",
            AssignmentScope.AllInProject,
            new ElementFilterDefinition(categories, Array.Empty<ParameterEqualityRule>()),
            Array.Empty<string>(),
            rules);

    private AssignmentConfiguration ConfigurationWithFilter(
        string[] categories,
        AssignmentRule rule,
        params ParameterEqualityRule[] filterRules) =>
        new(
            "Engine test",
            AssignmentScope.AllInProject,
            new ElementFilterDefinition(categories, filterRules),
            Array.Empty<string>(),
            new[] { rule });

    private AssignmentConfiguration ConfigurationWithExclusions(
        string[] categories,
        AssignmentRule rule,
        string[] excludedCategories) =>
        new(
            "Engine test",
            AssignmentScope.AllInProject,
            new ElementFilterDefinition(categories, Array.Empty<ParameterEqualityRule>()),
            excludedCategories,
            new[] { rule });

    private AssignmentRule MarkRule(string value) => new(MarkName(), value);

    private string MarkName() =>
        _firstWall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Definition.Name;

    private static string CurrentMark(Element element) =>
        element.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.AsString() ?? string.Empty;

    private string TypeCommentsName() =>
        _firstWall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.Definition.Name;

    private string TypeComments() =>
        _firstWall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.AsString() ?? string.Empty;
}
