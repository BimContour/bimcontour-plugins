using System;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.FilterAssigner.Models;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.Ui.Core.ElementFilter;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Revit API tests for type-targeted assignments: the value is written once per element type,
///     the first element of the type reports the real outcome and the rest report
///     <see cref="AssignmentStatus.WrittenToType" />; a repeated run changes nothing.
/// </summary>
public sealed class TypeWriteTests : RevitApiTest
{
    private Document _document = null!;
    private Wall _firstWall = null!;
    private Wall _secondWall = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed walls");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level
                    ?? Level.Create(_document, 0);
        _firstWall = Wall.Create(_document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), level.Id, false);
        _secondWall = Wall.Create(_document, Line.CreateBound(new XYZ(0, 5, 0), new XYZ(5, 5, 0)), level.Id, false);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task TypeRule_TwoWallsOfOneType_WritesOnceAndReportsWrittenToType()
    {
        var result = Apply(Configuration("Type comment"));

        await Assert.That(result.TotalMatched).IsEqualTo(2);
        await Assert.That(result.Rows.Count).IsEqualTo(2);
        await Assert.That(result.Rows.Any(row => row.ElementId == _secondWall.Id.ToLong())).IsTrue();
        await Assert.That(result.AppliedCount + result.ConvertedCount).IsEqualTo(1);
        await Assert.That(result.WrittenToTypeCount).IsEqualTo(1);
        await Assert.That(TypeComments()).IsEqualTo("Type comment");

        var writtenToType = result.Rows.Single(row => row.Status == AssignmentStatus.WrittenToType);
        await Assert.That(writtenToType.Reason).IsNotNull();
        await Assert.That(writtenToType.Reason!.Contains(TypeName())).IsTrue();
    }

    [Test]
    public async Task RepeatedTypeRule_SameConstant_ReportsUnchangedForBothWalls()
    {
        Apply(Configuration("Type comment"));

        var second = Apply(Configuration("Type comment"));

        await Assert.That(second.Rows.Count).IsEqualTo(2);
        await Assert.That(second.UnchangedCount).IsEqualTo(2);
        await Assert.That(second.WrittenToTypeCount).IsEqualTo(0);
        await Assert.That(TypeComments()).IsEqualTo("Type comment");
    }

    private AssignmentResult Apply(AssignmentConfiguration configuration)
    {
        var engine = new FilterAssignerEngine(
            NullLogger<FilterAssignerEngine>.Instance,
            new ElementFilterResolver(),
            new ConstantValueWriter(new FilterCatalogService()),
            new DocumentSettingsStore(new ConfigurationSerializer()));

        return engine.Apply(_document, configuration, new AppSettings { OverwriteExistingValues = true });
    }

    private AssignmentConfiguration Configuration(string constantValue)
    {
        return new AssignmentConfiguration(
            "Type rule test",
            AssignmentScope.AllInProject,
            new ElementFilterDefinition(
                new[] { "OST_Walls" },
                Array.Empty<ParameterEqualityRule>()),
            Array.Empty<string>(),
            new[] { new AssignmentRule(TypeCommentsName(), constantValue, TargetKind.Type) });
    }

    private string TypeCommentsName() =>
        _firstWall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.Definition.Name;

    private string TypeComments() =>
        _firstWall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.AsString() ?? string.Empty;

    private string TypeName() =>
        _firstWall.GetTypeId().ToElement(_document)?.Name ?? string.Empty;
}
