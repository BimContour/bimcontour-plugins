using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     The validation stages and their priority: participation, code, required parameters, allowed
///     values.
/// </summary>
public sealed class ValidationEngineTests
{
    private readonly ValidationRuleSet _rules = TestClassifierTable.BuildRules();
    private readonly ValidationRuleSet _rulesWithPlaceholders =
        TestClassifierTable.BuildRules(new[] { TestClassifierTable.PlaceholderCode });

    [Test]
    public async Task NoCodeParameter_IsNotParticipating_EvenWithInvalidCodeAndValues()
    {
        var report = Analyze(TestClassifierTable.Element(
            codeParameterExists: false,
            code: "нет такого кода",
            values: Values(("Demo_Назначение", "Арендатор"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.NotParticipating);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(0);
        await Assert.That(record.InvalidValues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyCode_IsMissingCode()
    {
        var report = Analyze(TestClassifierTable.Element(code: "   "));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.MissingCode);
        await Assert.That(report.Records[0].Code).IsNull();
    }

    [Test]
    public async Task CodeAbsentFromTable_IsInvalidCode()
    {
        var report = Analyze(TestClassifierTable.Element(code: "99.99.99", values: TestClassifierTable.ValidWallValues()));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.InvalidCode);
        await Assert.That(record.InvalidValues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task CodeOfAnotherCategory_IsInvalidCode()
    {
        // The slab code exists in the table, but its row names the slabs category: a walls element
        // cannot carry it, so the code is invalid for the element.
        var report = Analyze(TestClassifierTable.Element(code: TestClassifierTable.SlabCode, values: TestClassifierTable.ValidWallValues()));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.InvalidCode);
    }

    [Test]
    public async Task CodeOfAnotherCategory_PlaceholderIsStillAllowed()
    {
        var report = ValidationEngine.Analyze(
            new[] { TestClassifierTable.Element(code: TestClassifierTable.PlaceholderCode, values: TestClassifierTable.ValidWallValues()) },
            _rulesWithPlaceholders);

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task PlaceholderCode_AbsentFromTheTableAndOfAnotherCategory_IsNotInvalidCode()
    {
        var report = ValidationEngine.Analyze(new[]
        {
            TestClassifierTable.Element(
                code: TestClassifierTable.PlaceholderCode,
                categoryName: "Двери",
                ruleCategories: new[] { "Двери" },
                values: TestClassifierTable.ValidWallValues())
        }, _rulesWithPlaceholders);

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.Code).IsEqualTo(TestClassifierTable.PlaceholderCode);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PlaceholderCode_DoesNotBorrowTheRulesOfOtherCodes()
    {
        // The walls code requires three parameters; the placeholder code has no rows of its own, so
        // nothing of that rule set applies to an element that carries it.
        var report = ValidationEngine.Analyze(new[]
        {
            TestClassifierTable.Element(code: TestClassifierTable.PlaceholderCode)
        }, _rulesWithPlaceholders);

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PlaceholderCode_WithValueOutsideTheList_IsInvalidValue()
    {
        var report = ValidationEngine.Analyze(new[]
        {
            TestClassifierTable.Element(
                code: TestClassifierTable.PlaceholderCode,
                values: Values(("Demo_Назначение", "Арендатор")))
        }, _rulesWithPlaceholders);

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.InvalidValue);
        await Assert.That(record.InvalidValues[0].ParameterName).IsEqualTo("Demo_Назначение");
    }

    [Test]
    public async Task PlaceholderCodeWithSpaces_IsTrimmedAndValid()
    {
        var report = ValidationEngine.Analyze(new[]
        {
            TestClassifierTable.Element(code: "  999  ")
        }, _rulesWithPlaceholders);

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.Code).IsEqualTo(TestClassifierTable.PlaceholderCode);
    }

    [Test]
    public async Task PlaceholderCodeWithoutConfiguration_IsInvalidCode()
    {
        var report = Analyze(TestClassifierTable.Element(code: TestClassifierTable.PlaceholderCode));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.InvalidCode);
    }

    [Test]
    public async Task ValidCodeWithAllRequiredFilled_IsOk()
    {
        var report = Analyze(TestClassifierTable.Element(values: TestClassifierTable.ValidWallValues()));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task CodeWithSurroundingSpaces_IsTrimmedAndValid()
    {
        var report = Analyze(TestClassifierTable.Element(code: "  05.01.02  ", values: TestClassifierTable.ValidWallValues()));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.Code).IsEqualTo(TestClassifierTable.WallCode);
    }

    [Test]
    public async Task MissingRequiredParameter_IsMissingRequiredWithNames()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", "Собственник (офис)"),
            ("Demo_Подземная часть", "1"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.MissingRequired);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(1);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Номер корпуса");
    }

    [Test]
    public async Task SeveralMissingParameters_AreSortedByName()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Подземная часть", "1"))));

        var record = report.Records[0];
        await Assert.That(record.MissingParameters.Count).IsEqualTo(2);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Назначение");
        await Assert.That(record.MissingParameters[1]).IsEqualTo("Demo_Номер корпуса");
    }

    [Test]
    public async Task RequiredParameterPresentWithNullValue_IsMissing()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", null),
            ("Demo_Подземная часть", "1"),
            ("Demo_Номер корпуса", "2"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.MissingRequired);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Назначение");
    }

    [Test]
    public async Task ComputedFields_AreNotRequired()
    {
        var report = Analyze(TestClassifierTable.Element(values: TestClassifierTable.ValidWallValues()));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.MissingParameters.Contains("Объем")).IsFalse();
        await Assert.That(record.MissingParameters.Contains("Площадь")).IsFalse();
    }

    [Test]
    public async Task ValueOutsideTheList_IsInvalidValue()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", "Арендатор"),
            ("Demo_Подземная часть", "1"),
            ("Demo_Номер корпуса", "2"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.InvalidValue);
        await Assert.That(record.InvalidValues.Count).IsEqualTo(1);
        await Assert.That(record.InvalidValues[0].ParameterName).IsEqualTo("Demo_Назначение");
        await Assert.That(record.InvalidValues[0].Value).IsEqualTo("Арендатор");
    }

    [Test]
    public async Task ValueInDifferentCaseAndSpaces_IsOk()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", "  собственник (ОФИС)  "),
            ("Demo_Подземная часть", "1"),
            ("Demo_Номер корпуса", "2"))));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task EmptyValueOfListedParameter_IsNotInvalidValue()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", "Собственник (офис)"),
            ("Demo_Подземная часть", "1"),
            ("Demo_Номер корпуса", "2"),
            ("Demo_Тип помещения", "   "))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.Ok);
        await Assert.That(record.InvalidValues.Count).IsEqualTo(0);
    }

    [Test]
    public async Task MissingAndInvalidTogether_ReportMissingRequiredAndKeepInvalidValues()
    {
        var report = Analyze(TestClassifierTable.Element(values: Values(
            ("Demo_Назначение", "Арендатор"),
            ("Demo_Подземная часть", "1"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.MissingRequired);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Номер корпуса");
        await Assert.That(record.InvalidValues.Count).IsEqualTo(1);
        await Assert.That(record.InvalidValues[0].Value).IsEqualTo("Арендатор");
    }

    [Test]
    public async Task CategoryAbsentFromTable_HasNoRequiredParameters()
    {
        var report = Analyze(TestClassifierTable.Element(
            ruleCategories: new[] { "Помещения" },
            categoryName: "Помещения"));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task EmptyRuleCategories_HasNoRequiredParameters()
    {
        var report = Analyze(TestClassifierTable.Element(ruleCategories: Array.Empty<string>()));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task RuleCategoryOfAnotherCode_UsesItsOwnRequiredParameters()
    {
        var report = Analyze(TestClassifierTable.Element(
            code: TestClassifierTable.SlabCode,
            categoryName: "Перекрытия",
            ruleCategories: new[] { "Перекрытия" },
            values: Values(("Demo_Тип помещения", "Кладовая"))));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task RequiredParametersOfSeveralAliases_AreUnited()
    {
        var rules = ValidationRuleSetBuilder.Build(TestClassifierTable.Create(
            TestClassifierTable.Row(TestClassifierTable.WallCode, "Крыши",
                TestClassifierTable.Field("Demo_Назначение", isChecked: true)),
            TestClassifierTable.Row(TestClassifierTable.WallCode, "Кровля",
                TestClassifierTable.Field("Demo_Номер корпуса", isChecked: true))));

        var element = TestClassifierTable.Element(
            ruleCategories: new[] { "Крыши", "Кровля" },
            values: Values(("Demo_Назначение", "Собственник (офис)")));

        var report = ValidationEngine.Analyze(new[] { element }, rules);

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.MissingRequired);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(1);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Номер корпуса");
    }

    [Test]
    public async Task CodeLessCategory_WithAllRequiredFilled_IsOk()
    {
        var report = Analyze(TestClassifierTable.Element(
            code: null,
            categoryName: "Помещения",
            ruleCategories: new[] { "Помещения" },
            codeParameterExists: false,
            values: Values(("Demo_Тип помещения", "Кладовая"))));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task CodeLessCategory_WithMissingRequired_IsMissingRequired()
    {
        var report = Analyze(TestClassifierTable.Element(
            code: null,
            categoryName: "Помещения",
            ruleCategories: new[] { "Помещения" },
            codeParameterExists: false));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.MissingRequired);
        await Assert.That(record.MissingParameters.Count).IsEqualTo(1);
        await Assert.That(record.MissingParameters[0]).IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task CodeLessCategory_WithValueOutsideTheList_IsInvalidValue()
    {
        var report = Analyze(TestClassifierTable.Element(
            code: null,
            categoryName: "Помещения",
            ruleCategories: new[] { "Помещения" },
            codeParameterExists: false,
            values: Values(("Demo_Тип помещения", "Арендатор"))));

        var record = report.Records[0];
        await Assert.That(record.Status).IsEqualTo(ValidationStatus.InvalidValue);
        await Assert.That(record.InvalidValues[0].ParameterName).IsEqualTo("Demo_Тип помещения");
    }

    [Test]
    public async Task EmptyCode_ForCategoryWithoutTableRows_IsMissingCode()
    {
        var report = Analyze(TestClassifierTable.Element(code: null, ruleCategories: Array.Empty<string>()));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.MissingCode);
    }

    [Test]
    public async Task CodeLessCategory_WithFilledCode_ValidatesTheCode()
    {
        var report = Analyze(TestClassifierTable.Element(
            code: "99.99.99",
            categoryName: "Помещения",
            ruleCategories: new[] { "Помещения" },
            codeParameterExists: false));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.InvalidCode);
    }

    [Test]
    public async Task CodeLessCategory_WithTableCodeOfAnotherCategory_IsNotInvalidCode()
    {
        // The rooms block has no code rows at all, so the table says nothing about a room's code:
        // a filled table code is only checked for existence, not for a category mapping.
        var report = Analyze(TestClassifierTable.Element(
            code: TestClassifierTable.WallCode,
            categoryName: "Помещения",
            ruleCategories: new[] { "Помещения" },
            codeParameterExists: false,
            values: Values(("Demo_Тип помещения", "Кладовая"))));

        await Assert.That(report.Records[0].Status).IsEqualTo(ValidationStatus.Ok);
    }

    [Test]
    public async Task Analyze_KeepsInputOrderAndIdentity()
    {
        var first = TestClassifierTable.Element(values: TestClassifierTable.ValidWallValues());
        var second = TestClassifierTable.Element(code: "99.99.99");

        var report = ValidationEngine.Analyze(new[] { first, second }, _rules);

        await Assert.That(report.Records.Count).IsEqualTo(2);
        await Assert.That(report.Records[0].UniqueId).IsEqualTo(first.UniqueId);
        await Assert.That(report.Records[0].ElementId).IsEqualTo(first.ElementId);
        await Assert.That(report.Records[1].Status).IsEqualTo(ValidationStatus.InvalidCode);
    }

    [Test]
    public async Task Analyze_NullArguments_ThrowArgumentNullException()
    {
        await Assert.That(() => ValidationEngine.Analyze(null!, _rules)).Throws<ArgumentNullException>();
        await Assert.That(() => ValidationEngine.Analyze(Array.Empty<ElementData>(), null!))
            .Throws<ArgumentNullException>();
    }

    private static (string Name, string? Value)[] Values(params (string Name, string? Value)[] values)
    {
        return values;
    }

    private ValidationReport Analyze(ElementData element)
    {
        return ValidationEngine.Analyze(new[] { element }, _rules);
    }
}
