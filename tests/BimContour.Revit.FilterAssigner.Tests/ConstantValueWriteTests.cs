using System;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Revit API tests for <see cref="ConstantValueWriter" />: a constant is resolved, converted into
///     the target parameter's storage type and written, and every rejection path reports its own
///     status instead of silently skipping the element.
/// </summary>
public sealed class ConstantValueWriteTests : RevitApiTest
{
    private readonly ConstantValueWriter _writer = new(new FilterCatalogService());

    private Document _document = null!;
    private Wall _wall = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed wall");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level
                    ?? Level.Create(_document, 0);
        var curve = Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0));
        _wall = Wall.Create(_document, curve, level.Id, false);

        // Known starting values make the assertions about conversion and no-change checks exact.
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Set("Existing");
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Set(2000d.FromMillimeters());
        // «Граница помещения» is yes/no; start from «Нет» so both toggles are real writes.
        _wall.FindParameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)!.Set(0);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task TextConstant_ToTextParameter_IsApplied()
    {
        var row = Apply(MarkName(), "Alpha");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(_wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.AsString()).IsEqualTo("Alpha");
        await Assert.That(row.ElementId).IsEqualTo(_wall.Id.ToLong());
        await Assert.That(row.Category).IsEqualTo(_wall.Category.Name);
        await Assert.That(row.ParameterName).IsEqualTo(MarkName());
        await Assert.That(row.Reason).IsNull();
    }

    [Test]
    public async Task NumericText_ToIntegerParameter_IsApplied()
    {
        var row = Apply(KeyReferenceName(), "5");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(_wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.AsInteger()).IsEqualTo(5);
    }

    /// <summary>
    ///     The conversion itself must produce internal units, and a unit-carrying text is a
    ///     conversion: the status is <c>Converted</c>, not a plain <c>Applied</c>.
    /// </summary>
    [Test]
    public async Task UnitText_ToDoubleParameter_IsConvertedToInternalUnits()
    {
        var row = Apply(BaseOffsetName(), "2.1 m");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Converted);
        var offset = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.AsDouble();
        await Assert.That(Math.Abs(offset - 2.1d.FromMeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task YesNoIntegers_ToggleRoomBounding()
    {
        var on = Apply(RoomBoundingName(), "1");
        await Assert.That(on.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(_wall.FindParameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)!.AsInteger()).IsEqualTo(1);

        var off = Apply(RoomBoundingName(), "0");
        await Assert.That(off.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(_wall.FindParameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)!.AsInteger()).IsEqualTo(0);
    }

    [Test]
    public async Task RepeatedSameConstant_IsUnchangedAndKeepsValue()
    {
        var first = Apply(MarkName(), "Alpha");
        var second = Apply(MarkName(), "Alpha");

        await Assert.That(first.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(second.Status).IsEqualTo(AssignmentStatus.Unchanged);
        await Assert.That(_wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.AsString()).IsEqualTo("Alpha");
    }

    /// <summary>
    ///     The no-change check compares stored values, not user text: the differently spelled
    ///     «2 m» matches the seeded 2000 mm and is not written again.
    /// </summary>
    [Test]
    public async Task EquivalentUnitText_IsUnchanged()
    {
        var row = Apply(BaseOffsetName(), "2 m");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Unchanged);
        await Assert.That(Math.Abs(
            _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.AsDouble() - 2000d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task UnparsableText_ToInteger_IsFailedWithReason()
    {
        var row = Apply(KeyReferenceName(), "абв");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Failed);
        await Assert.That(row.Reason).IsNotNull();
    }

    [Test]
    public async Task ReadOnlyParameter_IsReportedReadOnly()
    {
        var readOnly = _wall.GetOrderedParameters()
            .First(parameter => parameter.IsReadOnly && parameter.Definition is not null);

        var row = Apply(readOnly.Definition.Name, "x");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.ReadOnly);
        await Assert.That(row.Reason).IsNotNull();
    }

    [Test]
    public async Task TypeOnlyParameter_WithInstanceKind_IsReportedMissing()
    {
        var typeComments = _wall.WallType.FindParameter(BuiltInParameter.ALL_MODEL_TYPE_COMMENTS)!;

        var row = Apply(typeComments.Definition.Name, "Type value", kind: TargetKind.Instance);

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.MissingParameter);
        await Assert.That(row.Reason).IsNotNull();
        await Assert.That(row.Reason!.Contains("Тип")).IsTrue();
        // The instance write must not fall through to the type parameter.
        await Assert.That(typeComments.AsString() ?? string.Empty).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task MissingParameter_IsReportedMissing()
    {
        const string parameterName = "НетТакогоПараметраВМодели";

        var row = Apply(parameterName, "x");

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.MissingParameter);
        await Assert.That(row.Reason).IsNotNull();
        await Assert.That(row.Reason!.Contains(parameterName)).IsTrue();
    }

    [Test]
    public async Task ExistingValue_WithOverwriteDisabled_IsUnchanged()
    {
        var row = Apply(MarkName(), "New", overwriteExisting: false);

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Unchanged);
        await Assert.That(_wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.AsString()).IsEqualTo("Existing");
    }

    /// <summary>
    ///     An empty text parameter is not a filled value: with the default overwrite-off setting the
    ///     constant must still be written, otherwise the plugin could never fill blank text fields.
    /// </summary>
    [Test]
    public async Task EmptyTextParameter_WithOverwriteDisabled_IsFilled()
    {
        var comments = _wall.FindParameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)!;

        // Clearing a text parameter leaves HasValue true; the writer must still treat it as empty.
        using (var transaction = new Transaction(_document, "Clear comments"))
        {
            transaction.Start();
            comments.Set(string.Empty);
            transaction.Commit();
        }

        var row = Apply(comments.Definition.Name, "Filled", overwriteExisting: false);

        await Assert.That(row.Status).IsEqualTo(AssignmentStatus.Applied);
        await Assert.That(comments.AsString()).IsEqualTo("Filled");
    }

    private AssignmentResultRow Apply(
        string parameterName,
        string value,
        bool overwriteExisting = true,
        TargetKind kind = TargetKind.Instance)
    {
        using var transaction = new Transaction(_document, "Write constant");
        transaction.Start();
        var row = _writer.Apply(_wall, parameterName, value, kind, overwriteExisting);
        transaction.Commit();
        return row;
    }

    private string MarkName() =>
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!.Definition.Name;

    private string KeyReferenceName() =>
        _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.Definition.Name;

    private string BaseOffsetName() =>
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Definition.Name;

    private string RoomBoundingName() =>
        _wall.FindParameter(BuiltInParameter.WALL_ATTR_ROOM_BOUNDING)!.Definition.Name;
}
