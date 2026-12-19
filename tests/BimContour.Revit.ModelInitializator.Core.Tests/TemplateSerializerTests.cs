using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Serialization;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for reading the legacy JSON template format.
/// </summary>
public sealed class TemplateSerializerTests
{
    private readonly TemplateSerializer _serializer = new();

    [Test]
    public async Task Deserialize_SchedulePayload_ReadsDefinition()
    {
        const string json = """
            {"type":"schedule","name":"Ведомость помещений","category":"OST_Rooms","viewTemplate":"Шаблон ведомости",
             "fields":[{"name":"Номер","parameter":"BUILTIN:ROOM_NUMBER"},{"name":"Площадь","parameter":"BUILTIN:ROOM_AREA"}],
             "filters":[{"field":"Площадь","operator":"GreaterThan","value":"10"}],
             "sortGroup":[{"field":"Номер","ascending":true,"group":false}]}
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored.Kind).IsEqualTo(TemplateKind.Schedule);
        await Assert.That(restored.Name).IsEqualTo("Ведомость помещений");

        var definition = (ScheduleDefinition)restored.Definition;
        await Assert.That(definition.Category).IsEqualTo("OST_Rooms");
        await Assert.That(definition.ViewTemplate).IsEqualTo("Шаблон ведомости");
        await Assert.That(definition.Fields.Count).IsEqualTo(2);
        await Assert.That(definition.Fields[1].Parameter.Kind).IsEqualTo(ParameterKind.BuiltIn);
        await Assert.That(definition.Fields[1].Parameter.Value).IsEqualTo("ROOM_AREA");
        await Assert.That(definition.Filters[0].Operator).IsEqualTo(FilterOperator.GreaterThan);
        await Assert.That(definition.Filters[0].Value).IsEqualTo("10");
        await Assert.That(definition.SortGroup[0].Ascending).IsTrue();
    }

    [Test]
    public async Task Deserialize_ViewPayload_ReadsDefinition()
    {
        const string json = """
            {"type":"view","name":"План типового этажа","viewType":"FloorPlan","category":"OST_Floors","level":"Этаж 2",
             "viewTemplate":"Шаблон плана","scale":100,"discipline":"Architectural",
             "filters":[{"name":"Несущие стены"}],
             "categoryVisibility":[{"category":"OST_Walls","hidden":false}]}
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored.Kind).IsEqualTo(TemplateKind.View);

        var definition = (ViewDefinition)restored.Definition;
        await Assert.That(definition.Kind).IsEqualTo(ViewKind.FloorPlan);
        await Assert.That(definition.Category).IsEqualTo("OST_Floors");
        await Assert.That(definition.Level).IsEqualTo("Этаж 2");
        await Assert.That(definition.Scale).IsEqualTo(100);
        await Assert.That(definition.Discipline).IsEqualTo("Architectural");
        await Assert.That(definition.Filters[0].Name).IsEqualTo("Несущие стены");
        await Assert.That(definition.CategoryVisibility[0].Category).IsEqualTo("OST_Walls");
    }

    [Test]
    public async Task Deserialize_SharedParameter_ReadsKey()
    {
        const string json = """
            {"type":"schedule","name":"Ведомость","category":"OST_Walls",
             "fields":[{"name":"Марка","parameter":"SHARED:2f3a1c9e-0000-0000-0000-000000000000"}],
             "filters":[],"sortGroup":[]}
            """;

        var restored = (ScheduleDefinition)_serializer.Deserialize(json).Definition;

        await Assert.That(restored.Fields[0].Parameter.Kind).IsEqualTo(ParameterKind.Shared);
        await Assert.That(restored.Fields[0].Parameter.Value).IsEqualTo("2f3a1c9e-0000-0000-0000-000000000000");
    }

    [Test]
    public async Task Deserialize_UnknownType_Throws()
    {
        var json = "{\"type\":\"unknown\",\"name\":\"x\"}";

        await Assert.That(() => _serializer.Deserialize(json)).Throws<FormatException>();
    }

    [Test]
    public async Task Deserialize_BadParameterReference_Throws()
    {
        var json = "{\"type\":\"schedule\",\"name\":\"x\",\"category\":\"OST_Rooms\",\"fields\":[{\"name\":\"a\",\"parameter\":\"NOPE:1\"}]}";

        await Assert.That(() => _serializer.Deserialize(json)).Throws<FormatException>();
    }
}
