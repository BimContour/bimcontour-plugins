using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The model context file is the generated «Правила параметризации модели» document: it turns the
///     codes the model already carries into rules for assigning those codes to other files of the same
///     object, and keeps the concrete types as reference examples. The builder must synthesize the
///     rules deterministically, respect the three limits, name the file after the document and never
///     let model-provided names break the markdown.
/// </summary>
public sealed class ModelContextBuilderTests
{
    private const string UsageMarker = "## Как пользоваться правилами";
    private const string RulesMarker = "## Правила по кодам";
    private const string ExamplesMarker = "## Примеры по кодам (справочно)";
    private const string TruncationMarker = "[файл сокращён:";

    private static readonly DateTime BuiltAt = new(2026, 11, 18, 9, 30, 0, DateTimeKind.Utc);

    // --- File name ---------------------------------------------------------

    [Test]
    public async Task FileNameFor_DocumentTitle_NamesFileAfterDocument()
    {
        await Assert.That(ModelContextBuilder.FileNameFor("Дом на Ленина")).IsEqualTo("Дом на Ленина.md");
    }

    [Test]
    public async Task FileNameFor_InvalidCharacters_AreSanitized()
    {
        const string title = "Дом: корпус/1";
        var expected = LibraryFileNames.SanitizeWithExtension(title, ModelContextOptions.FileExtension);

        var fileName = ModelContextBuilder.FileNameFor(title);

        await Assert.That(fileName).IsEqualTo(expected);
        await Assert.That(fileName.EndsWith(".md", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fileName.Contains(':')).IsFalse();
        await Assert.That(fileName.Contains('/')).IsFalse();
    }

    [Test]
    public async Task FileNameFor_LongTitle_IsTruncatedAndStaysAFileName()
    {
        var title = new string('Ж', 120);
        var expected = LibraryFileNames.SanitizeWithExtension(title, ModelContextOptions.FileExtension);

        var fileName = ModelContextBuilder.FileNameFor(title);

        await Assert.That(fileName).IsEqualTo(expected);
        await Assert.That(fileName.EndsWith(".md", StringComparison.Ordinal)).IsTrue();
        await Assert.That(fileName.Length <= LibraryFileNames.MaxComponentLength).IsTrue();
        await Assert.That(fileName.Contains('~')).IsTrue();

        // The name is a fixed point of the file-name rules: the same name is listed by the shared
        // library and copied into a document context without being shortened a second time.
        await Assert.That(LibraryFileNames.Sanitize(fileName)).IsEqualTo(fileName);
    }

    [Test]
    public async Task FileNameFor_TitleNearTheLimit_KeepsTheExtension()
    {
        var fit = ModelContextBuilder.FileNameFor(new string('Ж', 77));
        var truncated = ModelContextBuilder.FileNameFor(new string('Ж', 78));

        await Assert.That(fit).IsEqualTo(new string('Ж', 77) + ".md");
        await Assert.That(fit.Length).IsEqualTo(LibraryFileNames.MaxComponentLength);
        await Assert.That(truncated.EndsWith(".md", StringComparison.Ordinal)).IsTrue();
        await Assert.That(truncated.Length <= LibraryFileNames.MaxComponentLength).IsTrue();
        await Assert.That(truncated.Contains('~')).IsTrue();
    }

    [Test]
    public async Task FileNameFor_NullOrBlankTitle_UsesDefaultFileName()
    {
        await Assert.That(ModelContextOptions.DefaultFileName).IsEqualTo("Правила параметризации модели.md");

        foreach (var title in new string?[] { null, string.Empty, "   ", "\t\n" })
            await Assert.That(ModelContextBuilder.FileNameFor(title)).IsEqualTo(ModelContextOptions.DefaultFileName);
    }

    [Test]
    public async Task Build_UsesDocumentTitleForFileName()
    {
        var titled = BuildFile([Sample("21.02.01")], documentTitle: "Дом на Ленина");
        var untitled = BuildFile([Sample("21.02.01")]);

        await Assert.That(titled.FileName).IsEqualTo("Дом на Ленина.md");
        await Assert.That(untitled.FileName).IsEqualTo(ModelContextOptions.DefaultFileName);
    }

    // --- Header and sections ----------------------------------------------

    [Test]
    public async Task Build_CreatesRulesFileWithHeaderAndSections()
    {
        var file = BuildFile(
            [Sample("21.02.01"), Sample("30.01.01", instanceCount: 2)],
            documentTitle: "Дом на Ленина");

        await Assert.That(file.FileName).IsEqualTo("Дом на Ленина.md");
        await Assert.That(file.Content).Contains("# Правила назначения кодов по модели «Дом на Ленина»");
        await Assert.That(file.Content).Contains(
            "Правила выведены из текущей параметризации модели: типов 2, экземпляров 3, кодов 2.");
        await Assert.That(file.Content).Contains("в других файлах этого объекта");
        await Assert.That(file.Content).Contains(UsageMarker);
        await Assert.That(file.Content).Contains(RulesMarker);
        await Assert.That(file.Content).Contains(ExamplesMarker);
        await Assert.That(file.Content).Contains("18.11.2026 09:30");

        var rulesIndex = file.Content.IndexOf(RulesMarker, StringComparison.Ordinal);
        var examplesIndex = file.Content.IndexOf(ExamplesMarker, StringComparison.Ordinal);
        await Assert.That(rulesIndex).IsLessThan(examplesIndex);
    }

    [Test]
    public async Task Build_UsageSection_HasSevenBullets()
    {
        var file = BuildFile([Sample("21.02.01")], documentTitle: "Дом");
        var usage = UsageSection(file.Content);
        var bullets = Lines(usage).Count(line => line.StartsWith("- ", StringComparison.Ordinal));

        await Assert.That(bullets).IsEqualTo(7);
        await Assert.That(usage).Contains("Код бери только из списка позиций классификатора в запросе");
        await Assert.That(usage).Contains("не заменяют описания позиций");
        await Assert.That(usage).Contains("Геометрия и толщина подтверждают роль элемента");
    }

    [Test]
    public async Task Build_ExamplesSection_KeepsReferenceFields()
    {
        var sample = Sample("21.02.01", instanceCount: 2, materials: ["Кирпич", "Бетон"]);
        var file = BuildFile([sample], documentTitle: "Дом");
        var examples = ExamplesSection(file.Content);
        var block = CodeBlock(examples, "21.02.01");

        await Assert.That(examples).Contains("используй их как образцы");
        await Assert.That(block).Contains("### 21.02.01");
        await Assert.That(block).Contains("- Типов: 1, экземпляров: 2");
        await Assert.That(block).Contains("- Семейства и типоразмеры: «Базовая стена»: «Стена 200»");
        await Assert.That(block).Contains("- Материалы: Бетон, Кирпич");
        await Assert.That(block).Contains("- Габариты: 3000×200×5000 м");
    }

    [Test]
    public async Task Build_HeadingsAreOnlyStructuralMarkdown()
    {
        var file = BuildFile([Sample("21.02.01"), Sample("30.01.01")], documentTitle: "Дом");
        var lines = Lines(file.Content);

        await Assert.That(lines.Count(line => line.StartsWith("# ", StringComparison.Ordinal))).IsEqualTo(1);
        await Assert.That(lines.Count(line => line.StartsWith("## ", StringComparison.Ordinal)
                                               && !line.StartsWith("### ", StringComparison.Ordinal))).IsEqualTo(3);
        await Assert.That(lines.Count(line => line.StartsWith("### ", StringComparison.Ordinal))).IsEqualTo(4);
    }

    // --- Titles and grouping ----------------------------------------------

    [Test]
    public async Task Build_PositionTitle_NamesRuleAndExampleHeadings()
    {
        ClassifierPosition[] positions = [Position("09.02", "Перегородки")];
        ModelContextSample[] samples =
        [
            Sample("09.02", typeName: "Тип 1", instanceCount: 3, codeDescription: "Из модели"),
            Sample("09.02", typeName: "Тип 2", instanceCount: 4)
        ];

        var file = BuildFile(samples, positions, "Дом");
        var rule = CodeBlock(RulesSection(file.Content), "09.02");
        var example = CodeBlock(ExamplesSection(file.Content), "09.02");

        await Assert.That(FirstLine(rule)).IsEqualTo("### 09.02 — Перегородки (2 типа, 7 экз.)");
        await Assert.That(FirstLine(example)).IsEqualTo("### 09.02 — Перегородки");
    }

    [Test]
    public async Task Build_CodeDescription_NamesCodeWithoutPosition()
    {
        var sample = Sample("09.02", codeDescription: "Перегородки ГКЛ");

        var file = BuildFile([sample]);
        var rule = CodeBlock(RulesSection(file.Content), "09.02");

        await Assert.That(FirstLine(rule)).IsEqualTo("### 09.02 — Перегородки ГКЛ (1 тип, 1 экз.)");
    }

    [Test]
    public async Task Build_PositionTitle_WinsOverCodeDescription()
    {
        ClassifierPosition[] positions = [Position("09.02", "Перегородки")];
        var sample = Sample("09.02", codeDescription: "Перегородки ГКЛ");

        var file = BuildFile([sample], positions);
        var rule = CodeBlock(RulesSection(file.Content), "09.02");

        await Assert.That(FirstLine(rule)).IsEqualTo("### 09.02 — Перегородки (1 тип, 1 экз.)");
        await Assert.That(rule).DoesNotContain("Перегородки ГКЛ (");
    }

    [Test]
    public async Task Build_CodeWithoutTitle_HasCountsOnly()
    {
        var file = BuildFile([Sample("09.02")]);
        var rules = RulesSection(file.Content);
        var examples = ExamplesSection(file.Content);

        await Assert.That(FirstLine(CodeBlock(rules, "09.02"))).IsEqualTo("### 09.02 (1 тип, 1 экз.)");
        await Assert.That(FirstLine(CodeBlock(examples, "09.02"))).IsEqualTo("### 09.02");
    }

    [Test]
    public async Task Build_PositionWithBlankTitle_DoesNotNameTheRule()
    {
        ClassifierPosition[] positions = [Position("09.02", null)];
        var file = BuildFile([Sample("09.02")], positions);

        await Assert.That(FirstLine(CodeBlock(RulesSection(file.Content), "09.02")))
            .IsEqualTo("### 09.02 (1 тип, 1 экз.)");
    }

    [Test]
    public async Task Build_SortsCodesOrdinal()
    {
        ModelContextSample[] samples =
        [
            Sample("Я.01"),
            Sample("A.02"),
            Sample("10.03"),
            Sample("2.04")
        ];

        var headings = RulesSection(BuildFile(samples).Content)
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => line.StartsWith("### ", StringComparison.Ordinal))
            .Select(line => line.Substring(4).Split(' ')[0])
            .ToList();

        await Assert.That(headings.Count).IsEqualTo(4);
        await Assert.That(headings[0]).IsEqualTo("10.03");
        await Assert.That(headings[1]).IsEqualTo("2.04");
        await Assert.That(headings[2]).IsEqualTo("A.02");
        await Assert.That(headings[3]).IsEqualTo("Я.01");
    }

    [Test]
    public async Task Build_GroupsSamplesByTrimmedCode()
    {
        ModelContextSample[] samples = [Sample(" 21.02.01 "), Sample("21.02.01")];

        var file = BuildFile(samples);
        var examples = CodeBlock(ExamplesSection(file.Content), "21.02.01");

        await Assert.That(file.CodeCount).IsEqualTo(1);
        await Assert.That(file.TypeCount).IsEqualTo(2);
        await Assert.That(examples).Contains("- Типов: 2, экземпляров: 2");
    }

    [Test]
    public async Task Build_BlankCodeSample_IsSkipped()
    {
        ModelContextSample[] samples =
        [
            Sample("   ", familyName: "Пропущенное семейство"),
            Sample(null, familyName: "Семейство без кода"),
            Sample("21.02.01")
        ];

        var file = BuildFile(samples);

        await Assert.That(file.CodeCount).IsEqualTo(1);
        await Assert.That(file.TypeCount).IsEqualTo(1);
        await Assert.That(file.Content).DoesNotContain("Пропущенное семейство");
        await Assert.That(file.Content).DoesNotContain("Семейство без кода");
    }

    [Test]
    public async Task Build_SampleWithZeroInstances_CountsAsOne()
    {
        var file = BuildFile([Sample("21.02.01", instanceCount: 0)]);
        var rule = CodeBlock(RulesSection(file.Content), "21.02.01");

        await Assert.That(file.InstanceCount).IsEqualTo(1);
        await Assert.That(rule).Contains("(1 тип, 1 экз.)");
    }

    // --- Synthesized rule fields ------------------------------------------

    [Test]
    public async Task Build_Rule_ListsCategoriesFamiliesMaterialsAndThickness()
    {
        ModelContextSample[] samples =
        [
            Sample(
                "09.02",
                familyName: "Базовая стена",
                typeName: "Вн_ГКЛ_100",
                category: "OST_Walls",
                categoryDisplayName: "Стены",
                materials: ["ГКЛ"],
                geometrySummary: "толщина 100 мм"),
            Sample(
                "09.02",
                familyName: "Базовая стена",
                typeName: "Вн_ГКЛ_125",
                materials: ["ГКЛ"],
                geometrySummary: "толщина 125 мм")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(rule).Contains("- Категории: «Стены» (OST_Walls)");
        await Assert.That(rule).Contains("- Семейства: «Базовая стена»");
        await Assert.That(rule).Contains("- Типоразмеры: `Вн_ГКЛ_*`");
        await Assert.That(rule).Contains("- Материалы: ГКЛ");
        await Assert.That(rule).Contains("- Толщина: 100–125 мм");
    }

    [Test]
    public async Task Build_CategoriesAndMaterials_AreUnionsSortedOrdinal()
    {
        ModelContextSample[] samples =
        [
            Sample("11.02.01.02", category: "OST_Walls", categoryDisplayName: "Стены", materials: ["Стекло"]),
            Sample("11.02.01.02", category: "OST_CurtainWallPanels", categoryDisplayName: "Панели витража", materials: ["Металл"]),
            Sample("11.02.01.02", category: "OST_Walls", categoryDisplayName: "Стены", materials: ["Стекло"])
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "11.02.01.02");

        await Assert.That(rule).Contains("- Категории: «Панели витража» (OST_CurtainWallPanels); «Стены» (OST_Walls)");
        await Assert.That(rule).Contains("- Материалы: Металл, Стекло");
    }

    [Test]
    public async Task Build_TypePatterns_SingleTypeKeepsExactName()
    {
        var sample = Sample("21.02.01", typeName: "Стена 200");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "21.02.01");

        await Assert.That(rule).Contains("- Типоразмеры: `Стена 200`");
    }

    [Test]
    public async Task Build_TypePatterns_MultipleTypesSharePrefixAtTokenBoundary()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_100"),
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_125")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(rule).Contains("- Типоразмеры: `Вн_ГКЛ_*`");
        await Assert.That(rule).DoesNotContain("`Вн_ГКЛ_1*`");
    }

    [Test]
    public async Task Build_TypePatterns_WithoutPrefixOrToken_ListsNames()
    {
        ModelContextSample[] samples =
        [
            Sample("21.02.01", familyName: "Панели", typeName: "Альфа"),
            Sample("21.02.01", familyName: "Панели", typeName: "Бета"),
            Sample("21.02.01", familyName: "Панели", typeName: "Гамма")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "21.02.01");

        await Assert.That(rule).Contains("- Типоразмеры: `Альфа`, `Бета`, `Гамма`");
        await Assert.That(rule).DoesNotContain("…");
    }

    [Test]
    public async Task Build_TypePatterns_FallbackListsUpToFiveNames()
    {
        ModelContextSample[] samples =
        [
            Sample("21.02.01", familyName: "Панели", typeName: "Альфа"),
            Sample("21.02.01", familyName: "Панели", typeName: "Бета"),
            Sample("21.02.01", familyName: "Панели", typeName: "Гамма"),
            Sample("21.02.01", familyName: "Панели", typeName: "Дельта"),
            Sample("21.02.01", familyName: "Панели", typeName: "Дзета"),
            Sample("21.02.01", familyName: "Панели", typeName: "Эпсилон")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "21.02.01");

        await Assert.That(rule).Contains(
            "- Типоразмеры: `Альфа`, `Бета`, `Гамма`, `Дельта`, `Дзета`, …");
        await Assert.That(rule).DoesNotContain("Эпсилон");
    }

    [Test]
    public async Task Build_TypePatterns_SplitMixedFamilyIntoPrefixAndTokenGroups()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_100_1"),
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_100_2"),
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_Газобетон_100"),
            Sample("09.02", familyName: "Базовая стена", typeName: "Нр_Газобетон_200")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(rule).Contains("- Типоразмеры: `Вн_ГКЛ_100_*`, `*Газобетон*`");
    }

    [Test]
    public async Task Build_Families_CappedAtFiveWithRemainder()
    {
        var samples = Enumerable.Range(1, 7)
            .Select(index => Sample(
                "09.02",
                familyName: "Семейство " + index,
                typeName: "Тип " + index))
            .ToArray();

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(rule).Contains(
            "- Семейства: «Семейство 1», «Семейство 2», «Семейство 3», «Семейство 4», «Семейство 5», и ещё 2");
    }

    [Test]
    public async Task Build_TypePatterns_CappedByMaxTypesPerCode()
    {
        var samples = Enumerable.Range(1, 5)
            .Select(index => Sample(
                "09.02",
                familyName: "Семейство " + index,
                typeName: "Тип " + index))
            .ToArray();
        var options = new ModelContextOptions(maxTypesPerCode: 2);

        var rule = CodeBlock(RulesSection(BuildFile(samples, options: options).Content), "09.02");

        await Assert.That(rule).Contains("- Типоразмеры: `Тип 1`, `Тип 2`, и ещё 3");
    }

    [Test]
    public async Task Build_Keywords_AreTokensUniqueToTheCode()
    {
        ModelContextSample[] samples =
        [
            Sample("11.01.03.01", familyName: "Панели", typeName: "Панель остеклением"),
            Sample("11.01.03.05", familyName: "Решётки", typeName: "Панель металл")
        ];

        var rules = RulesSection(BuildFile(samples).Content);
        var panels = CodeBlock(rules, "11.01.03.01");
        var grilles = CodeBlock(rules, "11.01.03.05");

        await Assert.That(LineStartingWith(panels, "- Ключевые слова: ")).IsEqualTo("- Ключевые слова: остеклением");
        await Assert.That(LineStartingWith(grilles, "- Ключевые слова: ")).IsEqualTo("- Ключевые слова: металл");
    }

    [Test]
    public async Task Build_Keywords_CappedAtSix()
    {
        var sample = Sample("09.02", typeName: "альфа бета гамма дельта зета каппа омега сигма");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Ключевые слова: "))
            .IsEqualTo("- Ключевые слова: альфа, бета, гамма, дельта, зета, каппа, …");
    }

    [Test]
    public async Task Build_Keywords_SkipNumericTokens()
    {
        var sample = Sample("09.02", typeName: "Остеклением 10мм 64мм 2700 3360");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Ключевые слова: "))
            .IsEqualTo("- Ключевые слова: остеклением");
    }

    [Test]
    public async Task Build_Materials_CappedAtEight()
    {
        var materials = Enumerable.Range(0, 10)
            .Select(index => "Материал " + (char)('A' + index))
            .ToList();
        var sample = Sample("09.02", materials: materials);

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Материалы: ")).IsEqualTo(
            "- Материалы: Материал A, Материал B, Материал C, Материал D, Материал E, Материал F, Материал G, Материал H, …");
        await Assert.That(rule).DoesNotContain("Материал I");
    }

    [Test]
    public async Task Build_Thickness_ReadFromGeometrySummary()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", geometrySummary: "объём 1 м³; граней 12; толщина 12,5 мм; материалы граней: ГКЛ"),
            Sample("09.02", geometrySummary: "толщина 250 мм")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Толщина: ")).IsEqualTo("- Толщина: 12.5–250 мм");
    }

    [Test]
    public async Task Build_Thickness_SingleValueHasNoRange()
    {
        var sample = Sample("09.02", geometrySummary: "объём 1 м³; толщина 250 мм");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Толщина: ")).IsEqualTo("- Толщина: 250 мм");
    }

    [Test]
    public async Task Build_Thickness_AboveThreeHundredMillimeters_IsIgnored()
    {
        var sample = Sample("11.01.03.01", geometrySummary: "объём 0,1 м³; граней 6; толщина 760 мм");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "11.01.03.01");

        await Assert.That(rule).DoesNotContain("- Толщина: ");
    }

    [Test]
    public async Task Build_Thickness_KeepsOnlyPlausibleValues()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", geometrySummary: "толщина 100 мм"),
            Sample("09.02", geometrySummary: "толщина 760 мм")
        ];

        var rule = CodeBlock(RulesSection(BuildFile(samples).Content), "09.02");

        await Assert.That(LineStartingWith(rule, "- Толщина: ")).IsEqualTo("- Толщина: 100 мм");
    }

    [Test]
    public async Task Build_WithoutThickness_HasNoThicknessLine()
    {
        var sample = Sample("09.02", geometrySummary: "объём 1 м³; граней 12");

        var rule = CodeBlock(RulesSection(BuildFile([sample]).Content), "09.02");

        await Assert.That(rule).DoesNotContain("- Толщина: ");
    }

    // --- «Не путать с» hints ----------------------------------------------

    [Test]
    public async Task Build_OverlappingCodes_GetNotConfusedWithHintsByMaterials()
    {
        ModelContextSample[] samples =
        [
            Sample(
                "11.01.03.01",
                familyName: "Системная панель",
                typeName: "С остеклением",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Стекло"]),
            Sample(
                "11.01.03.05",
                familyName: "Системная панель",
                typeName: "Решётка",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Металл"])
        ];
        ClassifierPosition[] positions =
        [
            Position("11.01.03.01", "Панели витража"),
            Position("11.01.03.05", "Решётка металлическая")
        ];

        var rules = RulesSection(BuildFile(samples, positions).Content);
        var panels = CodeBlock(rules, "11.01.03.01");
        var grilles = CodeBlock(rules, "11.01.03.05");

        await Assert.That(panels).Contains(
            "- Не путать с 11.01.03.05 «Решётка металлическая»: здесь материалы — Стекло; у 11.01.03.05 — Металл.");
        await Assert.That(grilles).Contains(
            "- Не путать с 11.01.03.01 «Панели витража»: здесь материалы — Металл; у 11.01.03.01 — Стекло.");
    }

    [Test]
    public async Task Build_OverlappingCodesWithSameMaterials_FallBackToKeywordDifference()
    {
        ModelContextSample[] samples =
        [
            Sample(
                "11.01.03.01",
                familyName: "Системная панель",
                typeName: "Панель остеклением",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Металл"]),
            Sample(
                "11.01.03.05",
                familyName: "Системная панель",
                typeName: "Панель решетка",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Металл"])
        ];

        var rules = RulesSection(BuildFile(samples).Content);
        var panels = CodeBlock(rules, "11.01.03.01");

        await Assert.That(panels).Contains("здесь ключевые слова — остеклением; у 11.01.03.05 — решетка");
    }

    [Test]
    public async Task Build_UnrelatedCodes_HaveNoConfusionHints()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", category: "OST_Walls", categoryDisplayName: "Стены", familyName: "Перегородки"),
            Sample("12.04", category: "OST_Doors", categoryDisplayName: "Двери", familyName: "Вращающаяся дверь")
        ];

        var rules = RulesSection(BuildFile(samples).Content);

        await Assert.That(rules).DoesNotContain("Не путать с");
    }

    // --- Reference examples ------------------------------------------------

    [Test]
    public async Task Build_Examples_ReportTypesInstancesFamiliesMaterialsDimensions()
    {
        ModelContextSample[] samples =
        [
            Sample("21.02.01", typeName: "Тип 1", instanceCount: 3, materials: ["Кирпич"]),
            Sample("21.02.01", typeName: "Тип 2", instanceCount: 4, materials: ["Бетон"])
        ];

        var example = CodeBlock(ExamplesSection(BuildFile(samples).Content), "21.02.01");

        await Assert.That(example).Contains("- Типов: 2, экземпляров: 7");
        await Assert.That(example).Contains("«Базовая стена»: «Тип 1», «Тип 2»");
        await Assert.That(example).Contains("- Материалы: Бетон, Кирпич");
        await Assert.That(example).Contains("- Габариты: 3000×200×5000 м");
    }

    [Test]
    public async Task Build_Examples_CappedByMaxTypesPerCode()
    {
        ModelContextSample[] samples =
        [
            Sample("21.02.01", typeName: "Тип 1"),
            Sample("21.02.01", typeName: "Тип 2"),
            Sample("21.02.01", typeName: "Тип 3")
        ];
        var options = new ModelContextOptions(maxTypesPerCode: 2);

        var example = CodeBlock(ExamplesSection(BuildFile(samples, options: options).Content), "21.02.01");

        await Assert.That(example).Contains("«Тип 1», «Тип 2»");
        await Assert.That(example).Contains("и ещё 1 типов");
        await Assert.That(example).DoesNotContain("«Тип 3»");
    }

    // --- Limits ------------------------------------------------------------

    [Test]
    public async Task Build_MaxCodes_DropsExtraCodesAndMarksIncomplete()
    {
        ModelContextSample[] samples = [Sample("1.01"), Sample("2.01"), Sample("3.01"), Sample("4.01")];

        var file = BuildFile(samples, options: new ModelContextOptions(maxCodes: 2));

        await Assert.That(file.CodeCount).IsEqualTo(2);
        await Assert.That(file.IsComplete).IsFalse();
        await Assert.That(file.Content).Contains("показаны первые 2 из 4 кодов");
        await Assert.That(file.Content).DoesNotContain("### 3.01");
        await Assert.That(file.Content).DoesNotContain("### 4.01");
        await Assert.That(file.Summary).Contains("(файл сокращён по лимиту)");
    }

    [Test]
    public async Task Build_MaxCharacters_FitsLimitAndMarksIncomplete()
    {
        var samples = Enumerable.Range(1, 20)
            .Select(index => Sample(
                $"{index:00}.01.01",
                familyName: "Семейство " + index,
                typeName: "Типоразмер " + index,
                instanceCount: index))
            .ToArray();

        var file = BuildFile(samples, options: new ModelContextOptions(maxCharacters: 2500));

        await Assert.That(file.Content.Length <= 2500).IsTrue();
        await Assert.That(file.IsComplete).IsFalse();
        await Assert.That(file.Content).Contains(TruncationMarker);
        await Assert.That(file.CodeCount < samples.Length).IsTrue();
    }

    [Test]
    public async Task Build_MaxCharacters_SingleOversizedRule_IsCutWithNote()
    {
        var sample = Sample("21.02.01", familyName: new string('Ж', 5000));
        var options = new ModelContextOptions(maxCharacters: 1200);

        var file = BuildFile([sample], options: options);

        await Assert.That(file.Content.Length <= 1200).IsTrue();
        await Assert.That(file.Content).Contains("[файл сокращён: показана только часть правил и примеров]");
        await Assert.That(file.IsComplete).IsFalse();
        await Assert.That(file.CodeCount).IsEqualTo(1);
        await Assert.That(file.TypeCount).IsEqualTo(1);
    }

    // --- Summary, determinism, markdown safety ----------------------------

    [Test]
    public async Task Build_Summary_ReportsCodesTypesAndInstancesOfCompleteFile()
    {
        ModelContextSample[] samples =
        [
            Sample("21.02.01", typeName: "Тип 1", instanceCount: 2),
            Sample("21.02.01", typeName: "Тип 2", instanceCount: 3),
            Sample("30.01.01", typeName: "Тип 3", instanceCount: 4)
        ];

        var file = BuildFile(samples);

        await Assert.That(file.CodeCount).IsEqualTo(2);
        await Assert.That(file.TypeCount).IsEqualTo(3);
        await Assert.That(file.InstanceCount).IsEqualTo(9);
        await Assert.That(file.IsComplete).IsTrue();
        await Assert.That(file.Summary).IsEqualTo("кодов 2, типов 3, экземпляров 9");
        await Assert.That(file.Content).Contains("типов 3, экземпляров 9, кодов 2");
    }

    [Test]
    public async Task Build_IsDeterministicForReorderedSamples()
    {
        ModelContextSample[] forward =
        [
            Sample("30.01.01", familyName: "Б", typeName: "Б", instanceCount: 2),
            Sample("21.02.01", familyName: "А", typeName: "А", instanceCount: 1),
            Sample("21.02.01", familyName: "А", typeName: "В", instanceCount: 3)
        ];
        ModelContextSample[] reversed = [forward[2], forward[1], forward[0]];
        ClassifierPosition[] positions = [Position("21.02.01", "Лестницы")];

        var first = BuildFile(forward, positions, "Дом на Ленина");
        var second = BuildFile(reversed, positions, "Дом на Ленина");

        await Assert.That(second.Content).IsEqualTo(first.Content);
        await Assert.That(second.TypeCount).IsEqualTo(first.TypeCount);
        await Assert.That(second.InstanceCount).IsEqualTo(first.InstanceCount);
    }

    [Test]
    public async Task Build_ModelNamesWithPipeAndLineBreademo_StayInsideMarkdown()
    {
        var sample = Sample(
            "21.02.01",
            familyName: "#Семья | труба",
            typeName: "Тип\nс переносом",
            categoryDisplayName: "Стены | новые",
            materials: ["Сталь|нерж", "Бетон\nкерамзит"],
            boundingBoxDims: "1000 | 200");

        var file = BuildFile([sample]);
        var lines = Lines(file.Content);

        await Assert.That(file.Content.Contains('|')).IsFalse();
        await Assert.That(file.Content).DoesNotContain("Тип\nс переносом");
        await Assert.That(lines.Any(line => line.StartsWith("#Семья", StringComparison.Ordinal))).IsFalse();
        await Assert.That(file.Content).Contains("«#Семья / труба»: «Тип с переносом»");
        await Assert.That(file.Content).Contains("Сталь/нерж");
        await Assert.That(file.Content).Contains("Бетон керамзит");
        await Assert.That(file.Content).Contains("Габариты: 1000 / 200");
        await Assert.That(lines.Count(line => line.StartsWith("### ", StringComparison.Ordinal))).IsEqualTo(2);
    }

    // --- Null and edge paths ----------------------------------------------

    [Test]
    public async Task Build_NullSamples_Throws()
    {
        await Assert.That(() => ModelContextBuilder.Build(null!, null, null, BuiltAt))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Build_EmptySamples_ReturnsNull()
    {
        var file = ModelContextBuilder.Build(Array.Empty<ModelContextSample>(), null, null, BuiltAt);

        await Assert.That(file).IsNull();
    }

    [Test]
    public async Task Build_SamplesWithoutCodes_ReturnsNull()
    {
        ModelContextSample[] samples = [Sample(null), Sample(string.Empty), Sample("   ")];

        var file = ModelContextBuilder.Build(samples, null, null, BuiltAt);

        await Assert.That(file).IsNull();
    }

    [Test]
    public async Task Build_NullPositions_BuildsFileWithoutTitles()
    {
        var file = BuildFile([Sample("21.02.01")], positions: null);

        await Assert.That(file.CodeCount).IsEqualTo(1);
        await Assert.That(FirstLine(CodeBlock(RulesSection(file.Content), "21.02.01")))
            .IsEqualTo("### 21.02.01 (1 тип, 1 экз.)");
    }

    [Test]
    public async Task Build_NullOrBlankDocumentTitle_UsesNeutralPhrase()
    {
        foreach (var documentTitle in new string?[] { null, string.Empty, "   " })
        {
            var file = BuildFile([Sample("21.02.01")], documentTitle: documentTitle);

            await Assert.That(file.Content).DoesNotContain("«»");
            await Assert.That(file.Content).Contains("по модели активного документа");
        }
    }

    [Test]
    public async Task ModelContextOptions_DefaultsAndNonPositiveLimits()
    {
        var options = new ModelContextOptions();

        await Assert.That(options.MaxCharacters).IsEqualTo(40_000);
        await Assert.That(options.MaxCodes).IsEqualTo(300);
        await Assert.That(options.MaxTypesPerCode).IsEqualTo(10);
        await Assert.That(() => new ModelContextOptions(maxCharacters: 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ModelContextOptions(maxCodes: 0)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => new ModelContextOptions(maxTypesPerCode: -1)).Throws<ArgumentOutOfRangeException>();
    }

    // --- Acceptance: the rules the user's model produces ------------------

    [Test]
    public async Task Build_SynthesizesRulesFromParameterizedModel()
    {
        ModelContextSample[] samples =
        [
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_100", instanceCount: 400),
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_ГКЛ_125", instanceCount: 500),
            Sample("09.02", familyName: "Базовая стена", typeName: "Вн_Газобетон_100", instanceCount: 256),
            Sample(
                "11.01.03.01",
                familyName: "Системная панель",
                typeName: "С остеклением",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Стекло"],
                instanceCount: 120),
            Sample(
                "11.01.03.01",
                familyName: "Системная панель",
                typeName: "С остеклением 2",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Стекло"],
                instanceCount: 80),
            Sample(
                "11.01.03.05",
                familyName: "Системная панель",
                typeName: "Решётка",
                category: "OST_CurtainWallPanels",
                categoryDisplayName: "Панели витража",
                materials: ["Металл"],
                instanceCount: 60),
            Sample(
                "12.04",
                familyName: "Вращающаяся дверь",
                typeName: "Вращающаяся дверь",
                category: "OST_Doors",
                categoryDisplayName: "Двери",
                materials: ["Металл"],
                instanceCount: 2)
        ];
        ClassifierPosition[] positions =
        [
            Position("09.02", "Перегородки"),
            Position("11.01.03.01", "Панели витража"),
            Position("11.01.03.05", "Решётка металлическая"),
            Position("12.04", "Вращающаяся дверь")
        ];

        var file = BuildFile(samples, positions, "Дом на Ленина");
        var rules = RulesSection(file.Content);
        var partitions = CodeBlock(rules, "09.02");
        var panels = CodeBlock(rules, "11.01.03.01");
        var grilles = CodeBlock(rules, "11.01.03.05");
        var doors = CodeBlock(rules, "12.04");

        // Partitions: the prefixes of the type names become one rule, the unique word «газобетон»
        // distinguishes the aerated-concrete type from the gypsum-board types.
        await Assert.That(partitions).Contains("### 09.02 — Перегородки (3 типа, 1156 экз.)");
        await Assert.That(partitions).Contains("- Типоразмеры: `Вн_ГКЛ_*`, `Вн_Газобетон_100`");
        await Assert.That(partitions).Contains("- Ключевые слова: газобетон");

        // Glazing panels: the type-pattern and the glass material; the metal grille is the neighbour
        // rule, and each rule explains what tells it from the other.
        await Assert.That(panels).Contains("- Типоразмеры: `С остеклением*`");
        await Assert.That(panels).Contains("- Материалы: Стекло");
        await Assert.That(panels).Contains("- Не путать с 11.01.03.05 «Решётка металлическая»");
        await Assert.That(grilles).Contains("- Материалы: Металл");
        await Assert.That(grilles).Contains("- Не путать с 11.01.03.01 «Панели витража»");

        // The door is a separate category with its own family.
        await Assert.That(doors).Contains("- Категории: «Двери» (OST_Doors)");
        await Assert.That(doors).Contains("- Семейства: «Вращающаяся дверь»");

        // The reference examples follow the rules and keep the previous readable format.
        await Assert.That(CodeBlock(ExamplesSection(file.Content), "09.02"))
            .Contains("- Типов: 3, экземпляров: 1156");
        await Assert.That(file.CodeCount).IsEqualTo(4);
        await Assert.That(file.TypeCount).IsEqualTo(7);
        await Assert.That(file.InstanceCount).IsEqualTo(1418);
        await Assert.That(file.IsComplete).IsTrue();
        await Assert.That(file.FileName).IsEqualTo("Дом на Ленина.md");
    }

    // --- Helpers -----------------------------------------------------------

    private static ModelContextFile BuildFile(
        IEnumerable<ModelContextSample>? samples,
        IReadOnlyList<ClassifierPosition>? positions = null,
        string? documentTitle = null,
        ModelContextOptions? options = null) =>
        ModelContextBuilder.Build(samples, positions, documentTitle, BuiltAt, options)!;

    private static ModelContextSample Sample(
        string? code,
        string familyName = "Базовая стена",
        string typeName = "Стена 200",
        string category = "OST_Walls",
        string categoryDisplayName = "Стены",
        int instanceCount = 1,
        IReadOnlyList<string>? materials = null,
        string? codeDescription = null,
        string? geometrySummary = null,
        string boundingBoxDims = "3000×200×5000 м") =>
        new(
            new ElementDescriptor(
                1,
                "type-" + typeName,
                category,
                categoryDisplayName,
                familyName,
                typeName,
                currentTypeCode: code,
                materials: materials,
                boundingBoxDims: boundingBoxDims,
                geometrySummary: geometrySummary),
            instanceCount,
            codeDescription);

    private static ClassifierPosition Position(string code, string? title) =>
        new(code, description: null, title: title);

    private static List<string> Lines(string content) =>
        content.Split('\n').Select(line => line.TrimEnd('\r')).ToList();

    private static string FirstLine(string block) => Lines(block)[0];

    private static string Slice(string content, string startMarker, string endMarker)
    {
        var start = content.IndexOf(startMarker, StringComparison.Ordinal);
        if (start < 0) return string.Empty;

        var end = content.IndexOf(endMarker, start + startMarker.Length, StringComparison.Ordinal);

        return end < 0 ? content.Substring(start) : content.Substring(start, end - start);
    }

    private static string UsageSection(string content) => Slice(content, UsageMarker, RulesMarker);

    private static string RulesSection(string content) => Slice(content, RulesMarker, ExamplesMarker);

    private static string ExamplesSection(string content) => Slice(content, ExamplesMarker, TruncationMarker);

    private static string CodeBlock(string section, string code)
    {
        var lines = Lines(section);
        var start = lines.FindIndex(line => IsCodeHeading(line, code));
        if (start < 0) return string.Empty;

        var block = new List<string>();

        for (var index = start; index < lines.Count; index++)
        {
            if (index > start
                && (lines[index].StartsWith("### ", StringComparison.Ordinal)
                    || lines[index].StartsWith("## ", StringComparison.Ordinal)))
                break;

            block.Add(lines[index]);
        }

        return string.Join("\n", block);
    }

    private static bool IsCodeHeading(string line, string code)
    {
        var prefix = "### " + code;
        if (!line.StartsWith(prefix, StringComparison.Ordinal)) return false;

        return line.Length == prefix.Length || line[prefix.Length] == ' ';
    }

    private static string LineStartingWith(string block, string prefix) =>
        Lines(block).FirstOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal)) ?? string.Empty;
}
