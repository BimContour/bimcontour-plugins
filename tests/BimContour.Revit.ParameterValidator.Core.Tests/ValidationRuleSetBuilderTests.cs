using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     Deriving the rules from the classifier table rows: valid codes, required parameters and allowed values.
/// </summary>
public sealed class ValidationRuleSetBuilderTests
{
    private readonly ValidationRuleSet _rules = TestClassifierTable.BuildRules();

    [Test]
    public async Task Build_ValidCodes_CollectsEveryTextCode()
    {
        await Assert.That(_rules.ValidCodes.Count).IsEqualTo(2);
        await Assert.That(_rules.ValidCodes.Contains(TestClassifierTable.WallCode)).IsTrue();
        await Assert.That(_rules.ValidCodes.Contains(TestClassifierTable.SlabCode)).IsTrue();
    }

    [Test]
    public async Task Build_PlaceholderCodes_AreAcceptedForAnyCategoryAndKeptOutOfTableCodes()
    {
        var rules = ValidationRuleSetBuilder.Build(
            TestClassifierTable.Create(
                TestClassifierTable.Row(TestClassifierTable.WallCode, "Стены",
                    TestClassifierTable.Field("Demo_Назначение", isChecked: true))),
            new[] { " 999 ", "", "   " });

        await Assert.That(rules.PlaceholderCodes.Count).IsEqualTo(1);
        await Assert.That(rules.PlaceholderCodes.Contains(TestClassifierTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.ValidCodes.Count).IsEqualTo(1);
        await Assert.That(rules.ValidCodes.Contains(TestClassifierTable.PlaceholderCode)).IsFalse();

        await Assert.That(rules.IsValidCode(TestClassifierTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.IsValidCode("  999  ")).IsTrue();
        await Assert.That(rules.IsValidCode("  ")).IsFalse();
        await Assert.That(rules.IsValidCode(null)).IsFalse();
    }

    [Test]
    public async Task Build_PlaceholderCodes_AreComparedCaseInsensitively()
    {
        var rules = ValidationRuleSetBuilder.Build(
            TestClassifierTable.Create(TestClassifierTable.Row(TestClassifierTable.WallCode, "Стены")),
            new[] { "Нет" });

        await Assert.That(rules.IsValidCode("НЕТ")).IsTrue();
    }

    [Test]
    public async Task Build_WithoutPlaceholderCodes_OnlyTableCodesAreValid()
    {
        await Assert.That(_rules.PlaceholderCodes.Count).IsEqualTo(0);
        await Assert.That(_rules.IsValidCode(TestClassifierTable.WallCode)).IsTrue();
        await Assert.That(_rules.IsValidCode(TestClassifierTable.PlaceholderCode)).IsFalse();
    }

    [Test]
    public async Task GetRequiredParameters_UnionsCheckedFieldsOfMatchingRows()
    {
        var required = _rules.GetRequiredParameters(TestClassifierTable.WallCode, new[] { "Стены" });

        await Assert.That(required.Count).IsEqualTo(3);
        await Assert.That(required.Contains("Demo_Назначение")).IsTrue();
        await Assert.That(required.Contains("Demo_Подземная часть")).IsTrue();
        await Assert.That(required.Contains("Demo_Номер корпуса")).IsTrue();
    }

    [Test]
    public async Task GetRequiredParameters_ExcludesComputedFields()
    {
        var required = _rules.GetRequiredParameters(TestClassifierTable.WallCode, new[] { "Стены" });

        await Assert.That(required.Contains("Объем")).IsFalse();
        await Assert.That(required.Contains("Площадь")).IsFalse();
    }

    [Test]
    public async Task GetRequiredParameters_TrimsCodeAndCategory()
    {
        var required = _rules.GetRequiredParameters("  05.01.02  ", new[] { "  Стены  " });

        await Assert.That(required.Count).IsEqualTo(3);
    }

    [Test]
    public async Task GetRequiredParameters_UnionsAliasesOfOneCategory()
    {
        var rules = ValidationRuleSetBuilder.Build(TestClassifierTable.Create(
            TestClassifierTable.Row(TestClassifierTable.WallCode, "Крыши",
                TestClassifierTable.Field("Demo_Назначение", isChecked: true)),
            TestClassifierTable.Row(TestClassifierTable.WallCode, "Кровля",
                TestClassifierTable.Field("Demo_Номер корпуса", isChecked: true),
                TestClassifierTable.Field("Объем", isChecked: true))));

        var required = rules.GetRequiredParameters(TestClassifierTable.WallCode, new[] { "Крыши", "Кровля" });

        await Assert.That(required.Count).IsEqualTo(2);
        await Assert.That(required.Contains("Demo_Назначение")).IsTrue();
        await Assert.That(required.Contains("Demo_Номер корпуса")).IsTrue();
        await Assert.That(required.Contains("Объем")).IsFalse();
    }

    [Test]
    public async Task GetRequiredParameters_UnknownCategoryOrCode_ReturnsEmpty()
    {
        await Assert.That(_rules.GetRequiredParameters(TestClassifierTable.WallCode, new[] { "Помещения" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters("99.99.99", new[] { "Стены" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters(null, new[] { "Стены" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters(TestClassifierTable.WallCode, Array.Empty<string>()).Count).IsEqualTo(0);
    }

    [Test]
    public async Task RowsWithoutCode_GiveNoRequiredParameters()
    {
        await Assert.That(_rules.GetRequiredParameters(null, new[] { "Помещения" }).Count).IsEqualTo(0);
    }

    [Test]
    public async Task GetCategoryRequiredParameters_UnionsCodeLessRowsOfAliases()
    {
        var rules = ValidationRuleSetBuilder.Build(TestClassifierTable.Create(
            TestClassifierTable.Row(null, "Крыши",
                TestClassifierTable.Field("Demo_Назначение", isChecked: true),
                TestClassifierTable.Field("Объем", isChecked: true)),
            TestClassifierTable.Row(null, "Кровля",
                TestClassifierTable.Field("Demo_Номер корпуса", isChecked: true))));

        var required = rules.GetCategoryRequiredParameters(new[] { "Крыши", "Кровля" });

        await Assert.That(required.Count).IsEqualTo(2);
        await Assert.That(required.Contains("Demo_Назначение")).IsTrue();
        await Assert.That(required.Contains("Demo_Номер корпуса")).IsTrue();
        await Assert.That(required.Contains("Объем")).IsFalse();
    }

    [Test]
    public async Task GetCategoryRequiredParameters_UnknownCategory_ReturnsEmpty()
    {
        await Assert.That(_rules.GetCategoryRequiredParameters(new[] { "Стены" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetCategoryRequiredParameters(Array.Empty<string>()).Count).IsEqualTo(0);
    }

    [Test]
    public async Task HasCategoryRules_TrueOnlyForCategoriesWithCodeLessRows()
    {
        await Assert.That(_rules.HasCategoryRules(new[] { "Помещения" })).IsTrue();
        await Assert.That(_rules.HasCategoryRules(new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.HasCategoryRules(Array.Empty<string>())).IsFalse();
        await Assert.That(_rules.HasCategoryRules(new[] { "Стены", "Помещения" })).IsTrue();
    }

    [Test]
    public async Task HasCodeCategoryRows_TrueOnlyForCategoriesWithCodeRows()
    {
        await Assert.That(_rules.HasCodeCategoryRows(new[] { "Стены" })).IsTrue();
        await Assert.That(_rules.HasCodeCategoryRows(new[] { "  Стены  " })).IsTrue();
        await Assert.That(_rules.HasCodeCategoryRows(new[] { "Помещения" })).IsFalse();
        await Assert.That(_rules.HasCodeCategoryRows(Array.Empty<string>())).IsFalse();
        await Assert.That(_rules.HasCodeCategoryRows(new[] { "Помещения", "Стены" })).IsTrue();
    }

    [Test]
    public async Task IsCodeAllowedForCategories_RequiresTheCategoryOfTheCodeRow()
    {
        await Assert.That(_rules.IsCodeAllowedForCategories(TestClassifierTable.WallCode, new[] { "Стены" })).IsTrue();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestClassifierTable.SlabCode, new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestClassifierTable.WallCode, new[] { "Перекрытия", "Стены" })).IsTrue();
        await Assert.That(_rules.IsCodeAllowedForCategories("99.99.99", new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(null, new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestClassifierTable.WallCode, Array.Empty<string>())).IsFalse();
    }

    [Test]
    public async Task IsCodeAllowedForCategories_PlaceholderCode_IsAllowedForAnyCategory()
    {
        var rules = TestClassifierTable.BuildRules(new[] { TestClassifierTable.PlaceholderCode });

        await Assert.That(rules.IsPlaceholderCode(TestClassifierTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.IsPlaceholderCode(" 999 ")).IsTrue();
        await Assert.That(rules.IsPlaceholderCode(TestClassifierTable.WallCode)).IsFalse();
        await Assert.That(rules.IsPlaceholderCode(null)).IsFalse();

        await Assert.That(rules.IsCodeAllowedForCategories(TestClassifierTable.PlaceholderCode, new[] { "Стены" })).IsTrue();
        await Assert.That(rules.IsCodeAllowedForCategories(TestClassifierTable.PlaceholderCode, new[] { "Помещения" })).IsTrue();
    }

    [Test]
    public async Task ValidValues_IncludeRowsWithoutCode()
    {
        var values = _rules.ValidValues["Demo_Тип помещения"];

        await Assert.That(values.Count).IsEqualTo(2);
        await Assert.That(values.Contains("Кладовая")).IsTrue();
        await Assert.That(values.Contains("Собственник (офис)")).IsTrue();
    }

    [Test]
    public async Task ValidValues_IgnoreCase()
    {
        var values = _rules.ValidValues["Demo_Назначение"];

        await Assert.That(values.Contains("СОБСТВЕННИК (ОФИС)")).IsTrue();
    }

    [Test]
    public async Task IsValueChecked_TrueOnlyForParametersWithListedValues()
    {
        await Assert.That(_rules.IsValueChecked("Demo_Назначение")).IsTrue();
        await Assert.That(_rules.IsValueChecked("Demo_Тип помещения")).IsTrue();
        await Assert.That(_rules.IsValueChecked("Demo_Подземная часть")).IsFalse();
        await Assert.That(_rules.IsValueChecked("Неизвестный параметр")).IsFalse();
        await Assert.That(_rules.IsValueChecked("  ")).IsFalse();
    }

    [Test]
    public async Task Build_NullTable_ThrowsArgumentNullException()
    {
        await Assert.That(() => ValidationRuleSetBuilder.Build(null!)).Throws<ArgumentNullException>();
    }
}
