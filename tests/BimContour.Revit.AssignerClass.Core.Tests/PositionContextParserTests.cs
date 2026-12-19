using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class PositionContextParserTests
{
    private static readonly HashSet<string> ValidCodes = ["21.02.01", "30.01.01"];

    [Test]
    public async Task CleanJson_IsParsed()
    {
        var result = PositionContextParser.Parse(
            """
            [
              {"code": "21.02.01", "description": "Несущие стены."},
              {"code": "30.01.01", "description": "Дверные блоки."}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(2);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
        await Assert.That(result[0].Description).IsEqualTo("Несущие стены.");
        await Assert.That(result[1].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task MarkdownFence_IsIgnored()
    {
        var content = """
                      ```json
                      [{"code": "21.02.01", "description": "Несущие стены."}]
                      ```
                      """;

        var result = PositionContextParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Description).IsEqualTo("Несущие стены.");
    }

    [Test]
    public async Task SurroundingProseWithBrackets_IsIgnored()
    {
        var content =
            "Вот ответ [см. ниже]: [{\"code\": \"30.01.01\", \"description\": \"Дверные блоки.\"}] (готово)";

        var result = PositionContextParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task UnknownCode_IsDropped()
    {
        var result = PositionContextParser.Parse(
            """
            [
              {"code": "21.02.01", "description": "Несущие стены."},
              {"code": "99.99.99", "description": "Неизвестная позиция."}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
    }

    [Test]
    public async Task EmptyDescription_IsDropped()
    {
        var result = PositionContextParser.Parse(
            """
            [
              {"code": "21.02.01", "description": "   "},
              {"code": "30.01.01", "description": "Дверные блоки."}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task BrokenJson_ReturnsNull()
    {
        var result = PositionContextParser.Parse(
            "[{\"code\": \"21.02.01\", \"description\": }]", ValidCodes);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task MissingArray_ReturnsNull()
    {
        var result = PositionContextParser.Parse("Не могу описать позиции.", ValidCodes);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task DuplicateCode_LastDescriptionWins()
    {
        var result = PositionContextParser.Parse(
            """
            [
              {"code": "21.02.01", "description": "Первый вариант."},
              {"code": "21.02.01", "description": "Второй вариант."}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Description).IsEqualTo("Второй вариант.");
    }

    [Test]
    public async Task EmptyArray_ReturnsEmptyList()
    {
        var result = PositionContextParser.Parse("[]", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(0);
    }

    [Test]
    public async Task CodeAndDescription_AreTrimmed()
    {
        var result = PositionContextParser.Parse(
            """[{"code": " 21.02.01 ", "description": "  Несущие стены.  "}]""", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
        await Assert.That(result[0].Description).IsEqualTo("Несущие стены.");
    }

    [Test]
    public async Task NonObjectElement_IsSkipped()
    {
        var result = PositionContextParser.Parse(
            """[42, "текст", {"code": "30.01.01", "description": "Дверные блоки."}]""", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task EmptyArrayInProseBeforeValidArray_ValidArrayWins()
    {
        var content =
            "Например: [] — вот ответ: [{\"code\": \"21.02.01\", \"description\": \"Несущие стены.\"}]";

        var result = PositionContextParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
    }
}
