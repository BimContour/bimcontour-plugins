using BimContour.Revit.AssignerClass.Core.Ai;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AiResponseParserTests
{
    private static readonly HashSet<string> ValidCodes = ["21.02.01", "30.01.01"];

    [Test]
    public async Task CleanJson_IsParsed()
    {
        var result = AiResponseParser.Parse(
            "[{\"elementId\": 1, \"code\": \"21.02.01\"}]", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
    }

    [Test]
    public async Task MarkdownFence_IsIgnored()
    {
        var content = """
                      ```json
                      [{"elementId": 2, "code": "30.01.01"}]
                      ```
                      """;

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(2);
    }

    [Test]
    public async Task SurroundingText_IsIgnored()
    {
        var content =
            "Вот результат: [{\"elementId\": 3, \"code\": \"21.02.01\"}] надеюсь, подойдёт";

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(3);
    }

    [Test]
    public async Task BrokenJson_ReturnsNull()
    {
        var result = AiResponseParser.Parse("[{\"elementId\": 1, \"code\": }]", ValidCodes);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task MissingArray_ReturnsNull()
    {
        var result = AiResponseParser.Parse("Не могу назначить коды.", ValidCodes);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task StubCode_IsParsedWhenAllowed()
    {
        var result = AiResponseParser.Parse(
            "[{\"elementId\": 1, \"code\": \"999\"}]", ["999"]);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("999");
    }

    [Test]
    public async Task UnknownCode_IsDropped()
    {
        var result = AiResponseParser.Parse(
            """
            [
              {"elementId": 1, "code": "21.02.01"},
              {"elementId": 2, "code": "99.99.99"}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(1);
    }

    [Test]
    public async Task NonNumericElementId_IsDropped()
    {
        var result = AiResponseParser.Parse(
            """
            [
              {"elementId": "abc", "code": "21.02.01"},
              {"elementId": 5, "code": "30.01.01"}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(5);
    }

    [Test]
    public async Task ConfidenceAndReason_AreOptional()
    {
        var result = AiResponseParser.Parse(
            """
            [
              {"elementId": 1, "code": "21.02.01"},
              {"elementId": 2, "code": "30.01.01", "confidence": 0.85, "reason": "по описанию"}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(2);
        await Assert.That(result[0].Confidence).IsNull();
        await Assert.That(result[0].Reason).IsNull();
        await Assert.That(result[1].Confidence).IsEqualTo(0.85);
        await Assert.That(result[1].Reason).IsEqualTo("по описанию");
    }

    [Test]
    public async Task DuplicateElementId_LastWins()
    {
        var result = AiResponseParser.Parse(
            """
            [
              {"elementId": 7, "code": "21.02.01"},
              {"elementId": 7, "code": "30.01.01"}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task EmptyContent_ReturnsNull()
    {
        var result = AiResponseParser.Parse("   ", ValidCodes);

        await Assert.That(result).IsNull();
    }

    [Test]
    public async Task MarkdownLinkBeforeArray_IsSkipped()
    {
        var content =
            "См. [описание](https://example.com) и ответ: [{\"elementId\": 11, \"code\": \"21.02.01\"}]";

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(11);
    }

    [Test]
    public async Task BracketsInTrailingText_DoNotBreakArray()
    {
        var content = "[{\"elementId\": 12, \"code\": \"21.02.01\"}] (см. [примечание])";

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(12);
    }

    [Test]
    public async Task EmptyArray_ReturnsEmptyList()
    {
        var result = AiResponseParser.Parse("[]", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NullElement_IsSkipped()
    {
        var result = AiResponseParser.Parse("[null]", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(0);
    }

    [Test]
    public async Task NonPositiveElementId_IsDropped()
    {
        var result = AiResponseParser.Parse(
            """
            [
              {"elementId": 0, "code": "21.02.01"},
              {"elementId": -5, "code": "21.02.01"},
              {"elementId": 6, "code": "30.01.01"}
            ]
            """,
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(6);
    }

    [Test]
    public async Task NonObjectElement_IsSkipped()
    {
        var result = AiResponseParser.Parse(
            """[42, "text", {"elementId": 9, "code": "21.02.01"}]""",
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(9);
    }

    [Test]
    public async Task WhitespaceCode_IsTrimmedAndAccepted()
    {
        var result = AiResponseParser.Parse(
            """[{"elementId": 10, "code": " 21.02.01 "}]""",
            ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].Code).IsEqualTo("21.02.01");
    }

    [Test]
    public async Task ManyUnbalancedBracketsBeforeArray_StillParses()
    {
        var content = new string('[', 100) + "[{\"elementId\": 42, \"code\": \"21.02.01\"}]";

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(42);
    }

    [Test]
    public async Task EmptyArrayInProseBeforeValidArray_ValidArrayWins()
    {
        var content = "Например: [] — вот ответ: [{\"elementId\": 5, \"code\": \"30.01.01\"}]";

        var result = AiResponseParser.Parse(content, ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(1);
        await Assert.That(result[0].ElementId).IsEqualTo(5);
        await Assert.That(result[0].Code).IsEqualTo("30.01.01");
    }

    [Test]
    public async Task EmptyArrayOnly_ReturnsEmptyList()
    {
        var result = AiResponseParser.Parse("Пример: []", ValidCodes);

        await Assert.That(result).IsNotNull();
        await Assert.That(result!.Count).IsEqualTo(0);
    }
}
