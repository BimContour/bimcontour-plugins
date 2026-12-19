using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Validation;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     Builds classifier tables and element snapshots for the validation tests without an .xlsx workbook.
/// </summary>
internal static class TestClassifierTable
{
    public const string WallCode = "05.01.02";
    public const string SlabCode = "05.01.03";
    public const string PlaceholderCode = "999";

    private static readonly IReadOnlyList<string> WallRuleCategories = new[] { "Стены" };

    public static ClassifierTable Create(params ClassifierRow[] rows)
    {
        return new ClassifierTable("Общая", rows, Array.Empty<string>());
    }

    public static ClassifierRow Row(string? code, string category, params ClassifierFieldState[] fields)
    {
        return new ClassifierRow(string.Empty, string.Empty, category, code, string.Empty, fields);
    }

    public static ClassifierFieldState Field(string name, bool isChecked = false, string? value = null)
    {
        return new ClassifierFieldState(name, isChecked, value);
    }

    /// <summary>
    ///     The shared rule set: the walls code requires the parameters of two rows and lists one
    ///     allowed value; the slab code requires its own parameter; a code-less rooms row contributes
    ///     allowed values only. <paramref name="placeholderCodes" /> are accepted for any category.
    /// </summary>
    public static ValidationRuleSet BuildRules(IEnumerable<string>? placeholderCodes = null)
    {
        return ValidationRuleSetBuilder.Build(Create(
            Row(WallCode, "Стены",
                Field("Demo_Назначение", isChecked: true, value: "Собственник (офис)"),
                Field("Demo_Подземная часть", isChecked: true),
                Field("Объем", isChecked: true)),
            Row(WallCode, "Стены",
                Field("Demo_Номер корпуса", isChecked: true),
                Field("Площадь", isChecked: true)),
            Row(SlabCode, "Перекрытия",
                Field("Demo_Тип помещения", isChecked: true, value: "Собственник (офис)")),
            Row(null, "Помещения",
                Field("Demo_Тип помещения", isChecked: true, value: "Кладовая"))), placeholderCodes);
    }

    public static ElementData Element(
        string? code = WallCode,
        string categoryName = "Стены",
        IReadOnlyList<string>? ruleCategories = null,
        bool codeParameterExists = true,
        params (string Name, string? Value)[] values)
    {
        var valueMap = values.ToDictionary(pair => pair.Name, pair => pair.Value);
        return new ElementData(
            "unique-id",
            1,
            "Имя",
            "Семейство",
            "Тип",
            categoryName,
            ruleCategories ?? WallRuleCategories,
            codeParameterExists,
            code,
            valueMap);
    }

    /// <summary>The parameter values that make a walls element valid.</summary>
    public static (string Name, string? Value)[] ValidWallValues()
    {
        return new (string Name, string? Value)[]
        {
            ("Demo_Назначение", "Собственник (офис)"),
            ("Demo_Подземная часть", "1"),
            ("Demo_Номер корпуса", "2")
        };
    }
}
