using BimContour.Revit.ParameterValidator.Core.Ks;
using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     Deriving the rules from the KS table rows: valid codes, required parameters and allowed values.
/// </summary>
public sealed class ValidationRuleSetBuilderTests
{
    private readonly ValidationRuleSet _rules = TestKsTable.BuildRules();

    [Test]
    public async Task Build_ValidCodes_CollectsEveryTextCode()
    {
        await Assert.That(_rules.ValidCodes.Count).IsEqualTo(2);
        await Assert.That(_rules.ValidCodes.Contains(TestKsTable.WallCode)).IsTrue();
        await Assert.That(_rules.ValidCodes.Contains(TestKsTable.SlabCode)).IsTrue();
    }

    [Test]
    public async Task Build_PlaceholderCodes_AreAcceptedForAnyCategoryAndKeptOutOfTableCodes()
    {
        var rules = ValidationRuleSetBuilder.Build(
            TestKsTable.Create(
                TestKsTable.Row(TestKsTable.WallCode, "Стены",
                    TestKsTable.Field("KS_Назначение", isChecked: true))),
            new[] { " 999 ", "", "   " });

        await Assert.That(rules.PlaceholderCodes.Count).IsEqualTo(1);
        await Assert.That(rules.PlaceholderCodes.Contains(TestKsTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.ValidCodes.Count).IsEqualTo(1);
        await Assert.That(rules.ValidCodes.Contains(TestKsTable.PlaceholderCode)).IsFalse();

        await Assert.That(rules.IsValidCode(TestKsTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.IsValidCode("  999  ")).IsTrue();
        await Assert.That(rules.IsValidCode("  ")).IsFalse();
        await Assert.That(rules.IsValidCode(null)).IsFalse();
    }

    [Test]
    public async Task Build_PlaceholderCodes_AreComparedCaseInsensitively()
    {
        var rules = ValidationRuleSetBuilder.Build(
            TestKsTable.Create(TestKsTable.Row(TestKsTable.WallCode, "Стены")),
            new[] { "Нет" });

        await Assert.That(rules.IsValidCode("НЕТ")).IsTrue();
    }

    [Test]
    public async Task Build_WithoutPlaceholderCodes_OnlyTableCodesAreValid()
    {
        await Assert.That(_rules.PlaceholderCodes.Count).IsEqualTo(0);
        await Assert.That(_rules.IsValidCode(TestKsTable.WallCode)).IsTrue();
        await Assert.That(_rules.IsValidCode(TestKsTable.PlaceholderCode)).IsFalse();
    }

    [Test]
    public async Task GetRequiredParameters_UnionsCheckedFieldsOfMatchingRows()
    {
        var required = _rules.GetRequiredParameters(TestKsTable.WallCode, new[] { "Стены" });

        await Assert.That(required.Count).IsEqualTo(3);
        await Assert.That(required.Contains("KS_Назначение")).IsTrue();
        await Assert.That(required.Contains("KS_Подземная часть")).IsTrue();
        await Assert.That(required.Contains("KS_Номер корпуса")).IsTrue();
    }

    [Test]
    public async Task GetRequiredParameters_ExcludesComputedFields()
    {
        var required = _rules.GetRequiredParameters(TestKsTable.WallCode, new[] { "Стены" });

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
        var rules = ValidationRuleSetBuilder.Build(TestKsTable.Create(
            TestKsTable.Row(TestKsTable.WallCode, "Крыши",
                TestKsTable.Field("KS_Назначение", isChecked: true)),
            TestKsTable.Row(TestKsTable.WallCode, "Кровля",
                TestKsTable.Field("KS_Номер корпуса", isChecked: true),
                TestKsTable.Field("Объем", isChecked: true))));

        var required = rules.GetRequiredParameters(TestKsTable.WallCode, new[] { "Крыши", "Кровля" });

        await Assert.That(required.Count).IsEqualTo(2);
        await Assert.That(required.Contains("KS_Назначение")).IsTrue();
        await Assert.That(required.Contains("KS_Номер корпуса")).IsTrue();
        await Assert.That(required.Contains("Объем")).IsFalse();
    }

    [Test]
    public async Task GetRequiredParameters_UnknownCategoryOrCode_ReturnsEmpty()
    {
        await Assert.That(_rules.GetRequiredParameters(TestKsTable.WallCode, new[] { "Помещения" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters("99.99.99", new[] { "Стены" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters(null, new[] { "Стены" }).Count).IsEqualTo(0);
        await Assert.That(_rules.GetRequiredParameters(TestKsTable.WallCode, Array.Empty<string>()).Count).IsEqualTo(0);
    }

    [Test]
    public async Task RowsWithoutCode_GiveNoRequiredParameters()
    {
        await Assert.That(_rules.GetRequiredParameters(null, new[] { "Помещения" }).Count).IsEqualTo(0);
    }

    [Test]
    public async Task GetCategoryRequiredParameters_UnionsCodeLessRowsOfAliases()
    {
        var rules = ValidationRuleSetBuilder.Build(TestKsTable.Create(
            TestKsTable.Row(null, "Крыши",
                TestKsTable.Field("KS_Назначение", isChecked: true),
                TestKsTable.Field("Объем", isChecked: true)),
            TestKsTable.Row(null, "Кровля",
                TestKsTable.Field("KS_Номер корпуса", isChecked: true))));

        var required = rules.GetCategoryRequiredParameters(new[] { "Крыши", "Кровля" });

        await Assert.That(required.Count).IsEqualTo(2);
        await Assert.That(required.Contains("KS_Назначение")).IsTrue();
        await Assert.That(required.Contains("KS_Номер корпуса")).IsTrue();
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
        await Assert.That(_rules.IsCodeAllowedForCategories(TestKsTable.WallCode, new[] { "Стены" })).IsTrue();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestKsTable.SlabCode, new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestKsTable.WallCode, new[] { "Перекрытия", "Стены" })).IsTrue();
        await Assert.That(_rules.IsCodeAllowedForCategories("99.99.99", new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(null, new[] { "Стены" })).IsFalse();
        await Assert.That(_rules.IsCodeAllowedForCategories(TestKsTable.WallCode, Array.Empty<string>())).IsFalse();
    }

    [Test]
    public async Task IsCodeAllowedForCategories_PlaceholderCode_IsAllowedForAnyCategory()
    {
        var rules = TestKsTable.BuildRules(new[] { TestKsTable.PlaceholderCode });

        await Assert.That(rules.IsPlaceholderCode(TestKsTable.PlaceholderCode)).IsTrue();
        await Assert.That(rules.IsPlaceholderCode(" 999 ")).IsTrue();
        await Assert.That(rules.IsPlaceholderCode(TestKsTable.WallCode)).IsFalse();
        await Assert.That(rules.IsPlaceholderCode(null)).IsFalse();

        await Assert.That(rules.IsCodeAllowedForCategories(TestKsTable.PlaceholderCode, new[] { "Стены" })).IsTrue();
        await Assert.That(rules.IsCodeAllowedForCategories(TestKsTable.PlaceholderCode, new[] { "Помещения" })).IsTrue();
    }

    [Test]
    public async Task ValidValues_IncludeRowsWithoutCode()
    {
        var values = _rules.ValidValues["KS_Тип помещения"];

        await Assert.That(values.Count).IsEqualTo(2);
        await Assert.That(values.Contains("Кладовая")).IsTrue();
        await Assert.That(values.Contains("Собственник (офис)")).IsTrue();
    }

    [Test]
    public async Task ValidValues_IgnoreCase()
    {
        var values = _rules.ValidValues["KS_Назначение"];

        await Assert.That(values.Contains("СОБСТВЕННИК (ОФИС)")).IsTrue();
    }

    [Test]
    public async Task IsValueChecked_TrueOnlyForParametersWithListedValues()
    {
        await Assert.That(_rules.IsValueChecked("KS_Назначение")).IsTrue();
        await Assert.That(_rules.IsValueChecked("KS_Тип помещения")).IsTrue();
        await Assert.That(_rules.IsValueChecked("KS_Подземная часть")).IsFalse();
        await Assert.That(_rules.IsValueChecked("Неизвестный параметр")).IsFalse();
        await Assert.That(_rules.IsValueChecked("  ")).IsFalse();
    }

    [Test]
    public async Task Build_NullTable_ThrowsArgumentNullException()
    {
        await Assert.That(() => ValidationRuleSetBuilder.Build(null!)).Throws<ArgumentNullException>();
    }
}
