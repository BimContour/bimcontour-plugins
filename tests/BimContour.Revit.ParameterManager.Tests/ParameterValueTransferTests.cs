using System;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.ParameterManager.Tests;

/// <summary>
///     Revit API tests for the value conversion applied by the parameter transfer: a wall's
///     «Комментарии» text is converted into a numeric target parameter.
/// </summary>
public sealed class ParameterValueTransferTests : RevitApiTest
{
    private Document _document = null!;
    private Wall _wall = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed wall");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level ?? Level.Create(_document, 0);
        var curve = Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0));
        _wall = Wall.Create(_document, curve, level.Id, false);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task TextWithUnit_ConvertsToDoubleParameter()
    {
        SetComments("2.1 m");

        var row = Transfer(CommentsName(), BaseOffsetName());

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        var offset = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!;
        await Assert.That(Math.Abs(offset.AsDouble() - 2100d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task PlainInteger_ConvertsToIntegerParameter()
    {
        SetComments("5");

        var row = Transfer(CommentsName(), KeyReferenceName());

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        await Assert.That(_wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.AsInteger()).IsEqualTo(5);
    }

    [Test]
    public async Task SameValue_ReportsNoChangeWithoutWritingAgain()
    {
        SetComments("2.1 m");

        var first = Transfer(CommentsName(), BaseOffsetName());
        var second = Transfer(CommentsName(), BaseOffsetName());

        await Assert.That(first.Status).IsEqualTo(TransferStatus.Converted);
        await Assert.That(second.Status).IsEqualTo(TransferStatus.NoChange);
        var offset = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!;
        await Assert.That(Math.Abs(offset.AsDouble() - 2100d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task UnparsableText_FailsWithReason()
    {
        SetComments("abc");

        var row = Transfer(CommentsName(), BaseOffsetName());

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Failed);
        await Assert.That(row.Reason).IsNotNull();
    }

    [Test]
    public async Task PseudoIdSource_CopiesIdIntoTextParameter()
    {
        var row = Transfer("ID", CommentsName());

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Applied);
        var comments = _wall.FindParameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)!;
        await Assert.That(comments.AsString()).IsEqualTo(_wall.Id.ToLong().ToString());
    }

    [Test]
    public async Task MissingSource_InstanceStringTarget_ReportsSourceMissingWithoutWipingTarget()
    {
        SetComments("Сохранить");

        var row = Transfer("Параметр которого нет", CommentsName());

        await Assert.That(row.Status).IsEqualTo(TransferStatus.SourceMissing);
        var comments = _wall.FindParameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)!;
        await Assert.That(comments.AsString()).IsEqualTo("Сохранить");
    }

    [Test]
    public async Task NegativeElementId_FailsWithReason()
    {
        var pair = new TransferPair(-5L, -5L);
        var parameter = new TransferParameter(new ParameterRef(CommentsName()), new ParameterRef(CommentsName()));

        var row = new ParameterValueTransfer().ApplyPair(_document, pair, parameter);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Failed);
        await Assert.That(row.Reason?.Contains("диапазона") == true).IsTrue();
    }

    [Test]
    public async Task TypeTarget_EqualValuesOnSharedType_WritesTypeOnceForAllInstances()
    {
        var second = CreateWall(new XYZ(10, 0, 0));
        SetComments("К-1");
        SetComments(second, "К-1");

        var result = ApplyToTypeParameter(CommentsName());

        var wallRows = WallRows(result, _wall, second).ToList();
        await Assert.That(wallRows.Count).IsEqualTo(2);
        foreach (var row in wallRows)
            await Assert.That(row.Status).IsEqualTo(TransferStatus.Applied);
        var typeComments = _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!;
        await Assert.That(typeComments.AsString()).IsEqualTo("К-1");
    }

    [Test]
    public async Task TypeTarget_ConvertedEqualValues_AreNotAConflict()
    {
        var second = CreateWall(new XYZ(10, 0, 0));
        SetComments("2100 mm");
        SetComments(second, "2.1 m");

        var result = ApplyToTypeParameter(CommentsName(), WidthName());

        var wallRows = WallRows(result, _wall, second).ToList();
        await Assert.That(wallRows.Count).IsEqualTo(2);
        foreach (var row in wallRows)
            await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        var width = _wall.WallType.FindParameter(BuiltInParameter.WALL_ATTR_WIDTH_PARAM)!;
        await Assert.That(Math.Abs(width.AsDouble() - 2.1.FromMeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task TypeTarget_ConflictingValuesOnSharedType_FailAllRows_TypeUntouched()
    {
        var second = CreateWall(new XYZ(10, 0, 0));
        SetComments("К-1");
        SetComments(second, "К-2");

        var result = ApplyToTypeParameter(CommentsName());

        var wallRows = WallRows(result, _wall, second).ToList();
        await Assert.That(wallRows.Count).IsEqualTo(2);
        foreach (var row in wallRows)
        {
            await Assert.That(row.Status).IsEqualTo(TransferStatus.Failed);
            await Assert.That(row.Reason?.Contains("разными значениями") == true).IsTrue();
        }

        var typeComments = _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!;
        await Assert.That(typeComments.HasValue).IsFalse();
    }

    [Test]
    public async Task TypeTarget_EmptySourceOnSharedType_SkipsWithoutWipingType()
    {
        var second = CreateWall(new XYZ(10, 0, 0));
        SetComments("К-1");

        var result = ApplyToTypeParameter(CommentsName());

        var written = result.Rows.Single(row => row.SourceElementId == _wall.Id.ToLong());
        await Assert.That(written.Status).IsEqualTo(TransferStatus.Applied);
        var skipped = result.Rows.Single(row => row.SourceElementId == second.Id.ToLong());
        await Assert.That(skipped.Status).IsEqualTo(TransferStatus.SourceMissing);
        await Assert.That(skipped.Reason?.Contains("пуст") == true).IsTrue();
        var typeComments = _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!;
        await Assert.That(typeComments.AsString()).IsEqualTo("К-1");
    }

    [Test]
    public async Task TypeTarget_SingleInstance_WritesTypeParameter()
    {
        SetComments("К-9");

        var result = ApplyToTypeParameter(CommentsName());

        var row = result.Rows.Single(candidate => candidate.SourceElementId == _wall.Id.ToLong());
        await Assert.That(row.Status).IsEqualTo(TransferStatus.Applied);
        var typeComments = _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!;
        await Assert.That(typeComments.AsString()).IsEqualTo("К-9");
    }

    private static IEnumerable<TransferResultRow> WallRows(TransferResult result, Wall first, Wall second) =>
        result.Rows.Where(row => row.SourceElementId == first.Id.ToLong() || row.SourceElementId == second.Id.ToLong());

    /// <summary>
    ///     Runs the full engine over the seeded document with the instance «Комментарии» as the
    ///     source and the type «Тип Комментарии» as the target.
    /// </summary>
    private TransferResult ApplyToTypeParameter(string sourceName, string? targetName = null)
    {
        var operation = new TransferOperation(
            "Тест переноса в тип",
            TransferMode.ParameterToParameter,
            new ElementScope(ScopeKind.AllInProject),
            new[]
            {
                new TransferParameter(new ParameterRef(sourceName), new ParameterRef(targetName ?? TypeCommentsName()))
            });

        return new ParameterTransferEngine(NullLogger<ParameterTransferEngine>.Instance)
            .Apply(_document, operation);
    }

    private Wall CreateWall(XYZ origin)
    {
        using var transaction = new Transaction(_document, "Create second wall");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().First();
        var curve = Line.CreateBound(origin, origin + new XYZ(5, 0, 0));
        var wall = Wall.Create(_document, curve, level.Id, false);
        transaction.Commit();
        return wall;
    }

    private void SetComments(string text) => SetComments(_wall, text);

    private void SetComments(Element element, string text)
    {
        using var transaction = new Transaction(_document, "Set comments");
        transaction.Start();
        element.FindParameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)!.Set(text);
        transaction.Commit();
    }

    private TransferResultRow Transfer(string sourceName, string targetName)
    {
        var pair = new TransferPair(_wall.Id.ToLong(), _wall.Id.ToLong());
        var transferParameter = new TransferParameter(
            new ParameterRef(sourceName),
            new ParameterRef(targetName));

        using var transaction = new Transaction(_document, "Transfer value");
        transaction.Start();
        var row = new ParameterValueTransfer().ApplyPair(_document, pair, transferParameter);
        transaction.Commit();
        return row;
    }

    private string CommentsName() =>
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)!.Definition.Name;

    private string BaseOffsetName() =>
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Definition.Name;

    private string KeyReferenceName() =>
        _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.Definition.Name;

    private string TypeCommentsName() =>
        _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!.Definition.Name;

    private string WidthName() =>
        _wall.WallType.FindParameter(BuiltInParameter.WALL_ATTR_WIDTH_PARAM)!.Definition.Name;
}
