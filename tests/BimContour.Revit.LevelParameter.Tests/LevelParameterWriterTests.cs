using System;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.LevelParameter.Tests;

/// <summary>
///     Revit API tests for the unit-aware value conversion of the level fill: the configured level
///     value «2.1 m» is converted into a double parameter's internal units.
/// </summary>
public sealed class LevelParameterWriterTests : RevitApiTest
{
    private Document _document = null!;
    private Wall _wall = null!;
    private Level _level = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using var transaction = new Transaction(_document, "Seed wall");
        transaction.Start();
        _level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level ?? Level.Create(_document, 0);
        var curve = Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0));
        _wall = Wall.Create(_document, curve, _level.Id, false);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task TextWithUnit_IsWrittenAsConvertedDouble()
    {
        var result = Fill("2.1 m");

        await Assert.That(result.Status).IsEqualTo(ElementStatus.Converted);
        var offset = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!;
        await Assert.That(Math.Abs(offset.AsDouble() - 2100d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task BareNumber_IsInterpretedInDisplayUnits()
    {
        var offset = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!;
        var spec = offset.Definition.GetDataType();
        var unitTypeId = _document.GetUnits().GetFormatOptions(spec).GetUnitTypeId();
        var expected = UnitUtils.ConvertToInternalUnits(3.2, unitTypeId);

        var result = Fill("3.2");

        await Assert.That(result.Status).IsEqualTo(ElementStatus.Applied);
        await Assert.That(Math.Abs(offset.AsDouble() - expected) < 1e-9).IsTrue();
    }

    [Test]
    public async Task SameDoubleValue_IsReportedUnchanged()
    {
        var first = Fill("2.1 m");
        var second = Fill("2.1 m");

        await Assert.That(first.Status).IsEqualTo(ElementStatus.Converted);
        await Assert.That(second.Status).IsEqualTo(ElementStatus.Unchanged);
    }

    [Test]
    public async Task PlainInteger_IsWrittenAsAppliedInteger()
    {
        var result = Fill("5", BuiltInParameter.WALL_KEY_REF_PARAM);

        await Assert.That(result.Status).IsEqualTo(ElementStatus.Applied);
        await Assert.That(_wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!.AsInteger()).IsEqualTo(5);
    }

    private ElementResult Fill(string value, BuiltInParameter parameterType = BuiltInParameter.WALL_BASE_OFFSET)
    {
        var parameter = _wall.FindParameter(parameterType)!;
        var target = new LevelTarget(new LevelAssignment(_level.UniqueId, true, value), _level);

        using var transaction = new Transaction(_document, "Fill parameter");
        transaction.Start();
        var result = new LevelParameterWriter().ApplyToTarget(parameter, _wall, target);
        transaction.Commit();
        return result;
    }
}
