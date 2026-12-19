using System;
using Autodesk.Revit.DB;
using BimContour.Revit.FilterAssigner.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Unit semantics of filter rule values: a measurable data type judges the suffix, a
///     non-measurable or unknown one (Number/percentage, Revit 2022 null specs) reads the leading
///     number in the parameter's unit instead of rejecting the rule.
/// </summary>
public sealed class RuleValueParserTests : RevitApiTest
{
    private Document _document = null!;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);
    }

    [Test]
    public async Task MeasurableSpec_WithDocumentUnit_ParsesToInternalUnits()
    {
        var outcome = RuleValueParser.TryParseInternal(
            _document, SpecTypeId.Length, UnitTypeId.Millimeters, "2.1 m", out var value, out _);

        await Assert.That(outcome).IsEqualTo(RuleValueParser.Outcome.Parsed);
        await Assert.That(Math.Abs(value - 2.1d.FromMeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task MeasurableSpec_WithUnknownUnit_IsRejected()
    {
        var outcome = RuleValueParser.TryParseInternal(
            _document, SpecTypeId.Length, UnitTypeId.Millimeters, "2100 попугаев", out _, out var suffix);

        await Assert.That(outcome).IsEqualTo(RuleValueParser.Outcome.UnknownUnit);
        await Assert.That(suffix).IsEqualTo("попугаев");
    }

    [Test]
    public async Task NumberSpec_WithPercentSuffix_IsParsedNotRejected()
    {
        // Percent syntax is unit-aware: the document parses «50 %» instead of rejecting the suffix.
        var outcome = RuleValueParser.TryParseInternal(
            _document, SpecTypeId.Number, UnitTypeId.Millimeters, "50 %", out var value, out _);

        await Assert.That(outcome).IsEqualTo(RuleValueParser.Outcome.Parsed);
        await Assert.That(value).IsGreaterThan(0);
    }

    [Test]
    public async Task NullDataType_WithSuffix_ReadsTheBareNumber()
    {
        // Revit 2022 returns a null data type for many parameters.
        var outcome = RuleValueParser.TryParseInternal(
            _document, null, UnitTypeId.Millimeters, "50 %", out var value, out _);

        await Assert.That(outcome).IsEqualTo(RuleValueParser.Outcome.Parsed);
        await Assert.That(Math.Abs(value - 50d.FromMillimeters()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task BareNumberWithoutSuffix_IsConvertedFromTheParameterUnit()
    {
        var outcome = RuleValueParser.TryParseInternal(
            _document, SpecTypeId.Length, UnitTypeId.Millimeters, "1 234,5", out var value, out _);

        await Assert.That(outcome).IsEqualTo(RuleValueParser.Outcome.Parsed);
        await Assert.That(Math.Abs(value - 1234.5d.FromMillimeters()) < 1e-9).IsTrue();
    }
}
