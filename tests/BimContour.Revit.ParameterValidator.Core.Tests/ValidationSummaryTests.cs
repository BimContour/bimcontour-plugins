using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     The aggregate of a validation run: totals, status counters, categories and missing parameters.
/// </summary>
public sealed class ValidationSummaryTests
{
    private readonly ValidationRuleSet _rules = TestClassifierTable.BuildRules();

    [Test]
    public async Task Summary_CountsTotalsAndStatuses()
    {
        var summary = Analyze().Summary;

        await Assert.That(summary.Total).IsEqualTo(8);
        await Assert.That(summary.OkCount).IsEqualTo(2);
        await Assert.That(summary.MissingRequiredCount).IsEqualTo(3);
        await Assert.That(summary.InvalidValueCount).IsEqualTo(1);
        await Assert.That(summary.MissingCodeCount).IsEqualTo(1);
        await Assert.That(summary.InvalidCodeCount).IsEqualTo(0);
        await Assert.That(summary.NotParticipatingCount).IsEqualTo(1);
    }

    [Test]
    public async Task Summary_StatusCountsContainEveryStatus()
    {
        var summary = Analyze().Summary;

        foreach (var status in (ValidationStatus[])Enum.GetValues(typeof(ValidationStatus)))
            await Assert.That(summary.StatusCounts.ContainsKey(status)).IsTrue();

        await Assert.That(summary.StatusCounts[ValidationStatus.Ok]).IsEqualTo(summary.OkCount);
    }

    [Test]
    public async Task Summary_CategoriesAreOrderedByTotal()
    {
        var categories = Analyze().Summary.Categories;

        await Assert.That(categories.Count).IsEqualTo(3);
        await Assert.That(categories[0].CategoryName).IsEqualTo("Стены");
        await Assert.That(categories[0].Total).IsEqualTo(6);
        await Assert.That(categories[1].CategoryName).IsEqualTo("Перекрытия");
        await Assert.That(categories[1].Total).IsEqualTo(1);
        await Assert.That(categories[2].CategoryName).IsEqualTo("Помещения");
        await Assert.That(categories[2].Total).IsEqualTo(1);
    }

    [Test]
    public async Task Summary_CategoryCarriesStatusCounts()
    {
        var walls = Analyze().Summary.Categories[0];

        await Assert.That(walls.StatusCounts[ValidationStatus.Ok]).IsEqualTo(1);
        await Assert.That(walls.StatusCounts[ValidationStatus.MissingRequired]).IsEqualTo(2);
        await Assert.That(walls.StatusCounts[ValidationStatus.InvalidValue]).IsEqualTo(1);
        await Assert.That(walls.StatusCounts[ValidationStatus.MissingCode]).IsEqualTo(1);
        await Assert.That(walls.StatusCounts[ValidationStatus.InvalidCode]).IsEqualTo(0);
        await Assert.That(walls.StatusCounts[ValidationStatus.NotParticipating]).IsEqualTo(1);
    }

    [Test]
    public async Task Summary_TopMissingParameters_OrderedByCountThenName()
    {
        var topMissing = Analyze().Summary.TopMissingParameters;

        await Assert.That(topMissing.Count).IsEqualTo(3);
        await Assert.That(topMissing[0].ParameterName).IsEqualTo("Demo_Номер корпуса");
        await Assert.That(topMissing[0].Count).IsEqualTo(2);
        await Assert.That(topMissing[1].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(topMissing[1].Count).IsEqualTo(1);
        await Assert.That(topMissing[2].ParameterName).IsEqualTo("Demo_Тип помещения");
        await Assert.That(topMissing[2].Count).IsEqualTo(1);
    }

    [Test]
    public async Task Summary_EmptyInput_HasZeroCounts()
    {
        var report = ValidationEngine.Analyze(Array.Empty<ElementData>(), _rules);

        await Assert.That(report.Summary.Total).IsEqualTo(0);
        await Assert.That(report.Summary.Categories.Count).IsEqualTo(0);
        await Assert.That(report.Summary.TopMissingParameters.Count).IsEqualTo(0);
        await Assert.That(report.Summary.StatusCounts[ValidationStatus.Ok]).IsEqualTo(0);
    }

    private ValidationReport Analyze()
    {
        var elements = new[]
        {
            // Walls: valid, missing one, missing two, invalid value, empty code, no code parameter.
            TestClassifierTable.Element(values: TestClassifierTable.ValidWallValues()),
            TestClassifierTable.Element(values: Values(
                ("Demo_Назначение", "Собственник (офис)"),
                ("Demo_Подземная часть", "1"))),
            TestClassifierTable.Element(values: Values(
                ("Demo_Подземная часть", "1"))),
            TestClassifierTable.Element(values: Values(
                ("Demo_Назначение", "Арендатор"),
                ("Demo_Подземная часть", "1"),
                ("Demo_Номер корпуса", "2"))),
            TestClassifierTable.Element(code: null),
            TestClassifierTable.Element(codeParameterExists: false),
            // Slab: valid.
            TestClassifierTable.Element(
                code: TestClassifierTable.SlabCode,
                categoryName: "Перекрытия",
                ruleCategories: new[] { "Перекрытия" },
                values: Values(("Demo_Тип помещения", "Кладовая"))),
            // Room: no code parameter, validated by the category rules.
            TestClassifierTable.Element(
                code: null,
                categoryName: "Помещения",
                ruleCategories: new[] { "Помещения" },
                codeParameterExists: false)
        };

        return ValidationEngine.Analyze(elements, _rules);
    }

    private static (string Name, string? Value)[] Values(params (string Name, string? Value)[] values)
    {
        return values;
    }
}
