using System;
using Autodesk.Revit.DB;
using BimContour.Revit.Ui.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Revit API tests for <see cref="ParameterValueConverter.ConvertConstant" /> — the conversion the
///     constant writer relies on: the target parameter's storage type decides how the user text is read.
/// </summary>
public sealed class ParameterValueConverterTests : RevitApiTest
{
    private readonly ParameterValueConverter _converter = new();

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
        _wall = Wall.Create(_document, Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0)), level.Id, false);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task Text_ToTextParameter_ReturnsTypedText()
    {
        var result = _converter.ConvertConstant("Alpha", MarkParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.TypedValue);
        await Assert.That(result.Value).IsEqualTo("Alpha");
    }

    [Test]
    public async Task UnitText_ToDoubleParameter_ReturnsInternalUnits()
    {
        // The English symbol is used: the test session runs with English unit names, and the
        // document's unit parser only recognizes the symbols of that session.
        var result = _converter.ConvertConstant("2.1 m", BaseOffsetParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.TypedValue);
        var value = (double)result.Value!;
        await Assert.That(Math.Abs(value - 2.1d.FromMeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task UnknownUnitSuffix_ToDoubleParameter_Fails()
    {
        // A unit the document's units cannot parse must not be dropped: writing 2100 would silently
        // turn centimetres into millimetres.
        var result = _converter.ConvertConstant("2100 см", BaseOffsetParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.Fail);
        await Assert.That(result.Reason).IsNotNull();
        await Assert.That(result.Reason!.Contains("см")).IsTrue();
    }

    [Test]
    public async Task ForeignUnitSuffix_ToDoubleParameter_Fails()
    {
        var result = _converter.ConvertConstant("2,1 м", BaseOffsetParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.Fail);
        await Assert.That(result.Reason).IsNotNull();
    }

    [Test]
    public async Task NonsenseUnitSuffix_ToDoubleParameter_Fails()
    {
        var result = _converter.ConvertConstant("2100 попугаев", BaseOffsetParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.Fail);
        await Assert.That(result.Reason).IsNotNull();
        await Assert.That(result.Reason!.Contains("попугаев")).IsTrue();
    }

    [Test]
    public async Task BareNumberWithGroupSeparator_ToDoubleParameter_ReturnsInternalUnits()
    {
        // No unit suffix: the number is read in the parameter's display unit (millimetres here).
        var result = _converter.ConvertConstant("1 234,5", BaseOffsetParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.TypedValue);
        var value = (double)result.Value!;
        await Assert.That(Math.Abs(value - 1234.5d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task IntegerText_ToIntegerParameter_ReturnsInteger()
    {
        var result = _converter.ConvertConstant("5", KeyReferenceParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.TypedValue);
        await Assert.That(result.Value).IsEqualTo(5);
    }

    [Test]
    public async Task UnparsableIntegerText_FallsBackToSetValueString()
    {
        var result = _converter.ConvertConstant("абв", KeyReferenceParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.SetValueString);
        await Assert.That(result.Value).IsEqualTo("абв");
    }

    [Test]
    public async Task EmptyText_ToIntegerParameter_Fails()
    {
        var result = _converter.ConvertConstant(string.Empty, KeyReferenceParameter());

        await Assert.That(result.Kind).IsEqualTo(WriteKind.Fail);
        await Assert.That(result.Reason).IsNotNull();
    }

    private Parameter MarkParameter() =>
        _wall.FindParameter(BuiltInParameter.ALL_MODEL_MARK)!;

    private Parameter BaseOffsetParameter() =>
        _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!;

    private Parameter KeyReferenceParameter() =>
        _wall.FindParameter(BuiltInParameter.WALL_KEY_REF_PARAM)!;
}
