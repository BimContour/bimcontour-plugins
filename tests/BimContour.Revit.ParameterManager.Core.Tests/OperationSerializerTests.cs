using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Core.Serialization;

namespace BimContour.Revit.ParameterManager.Core.Tests;

public sealed class OperationSerializerTests
{
    private readonly OperationSerializer _serializer = new();

    [Test]
    public async Task Operation_WithParametersAndFilter_RoundTrips()
    {
        var operation = new TransferOperation(
            "Copy",
            TransferMode.ParameterToParameter,
            new ElementScope(ScopeKind.ByFilter, new ElementFilterDefinition(
                new[] { "OST_Walls", "OST_Floors" },
                new[]
                {
                    new ElementFilterRule("Demo_Марка", ElementFilterOperator.Contains, "Отделка"),
                    new ElementFilterRule("Описание", ElementFilterOperator.Equals, "Пол")
                })),
            new[]
            {
                new TransferParameter(new ParameterRef("Старая марка"), new ParameterRef("Новая марка")),
                new TransferParameter(new ParameterRef("Старое описание"), new ParameterRef("Новое описание"))
            });

        var restored = _serializer.Deserialize(_serializer.Serialize(operation));

        await Assert.That(restored.Name).IsEqualTo("Copy");
        await Assert.That(restored.Mode).IsEqualTo(TransferMode.ParameterToParameter);
        await Assert.That(restored.Scope.Kind).IsEqualTo(ScopeKind.ByFilter);
        await Assert.That(restored.Scope.Filter).IsNotNull();
        await Assert.That(restored.Scope.Filter!.Categories.Count).IsEqualTo(2);
        await Assert.That(restored.Scope.Filter.Categories[1]).IsEqualTo("OST_Floors");
        await Assert.That(restored.Scope.Filter.Rules.Count).IsEqualTo(2);
        await Assert.That(restored.Scope.Filter.Rules[0].ParameterName).IsEqualTo("Demo_Марка");
        await Assert.That(restored.Scope.Filter.Rules[0].Operator).IsEqualTo(ElementFilterOperator.Contains);
        await Assert.That(restored.Scope.Filter.Rules[1].Value).IsEqualTo("Пол");
        await Assert.That(restored.Parameters.Count).IsEqualTo(2);
        await Assert.That(restored.Parameters[0].Source.Name).IsEqualTo("Старая марка");
        await Assert.That(restored.Parameters[0].Target.Name).IsEqualTo("Новая марка");
        await Assert.That(restored.Parameters[1].Source.Name).IsEqualTo("Старое описание");
    }

    [Test]
    public async Task HostToNested_RoundTrips()
    {
        var operation = new TransferOperation(
            "Nested",
            TransferMode.HostToNested,
            new ElementScope(ScopeKind.AllInProject),
            new[] { new TransferParameter(new ParameterRef("Demo_Марка"), new ParameterRef("Demo_Марка")) });

        var restored = _serializer.Deserialize(_serializer.Serialize(operation));

        await Assert.That(restored.Name).IsEqualTo("Nested");
        await Assert.That(restored.Mode).IsEqualTo(TransferMode.HostToNested);
        await Assert.That(restored.Scope.Kind).IsEqualTo(ScopeKind.AllInProject);
        await Assert.That(restored.Parameters.Count).IsEqualTo(1);
        await Assert.That(restored.Parameters[0].Source.Name).IsEqualTo("Demo_Марка");
        await Assert.That(restored.Parameters[0].Target.Name).IsEqualTo("Demo_Марка");
    }

    [Test]
    public async Task Legacy_SingleParameterPayload_Deserializes()
    {
        const string json =
            "{\"Name\":\"Copy\",\"Mode\":\"ParameterToParameter\"," +
            "\"Scope\":{\"Kind\":\"ByFilter\",\"FilterName\":\"Filter A\"}," +
            "\"SourceParameter\":\"Старая марка\",\"TargetParameter\":\"Новая марка\"}";

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored.Name).IsEqualTo("Copy");
        await Assert.That(restored.Mode).IsEqualTo(TransferMode.ParameterToParameter);
        await Assert.That(restored.Scope.Kind).IsEqualTo(ScopeKind.ByFilter);
        await Assert.That(restored.Parameters.Count).IsEqualTo(1);
        await Assert.That(restored.Parameters[0].Source.Name).IsEqualTo("Старая марка");
        await Assert.That(restored.Parameters[0].Target.Name).IsEqualTo("Новая марка");
    }

    [Test]
    public async Task SourceFromType_RoundTrips()
    {
        var operation = new TransferOperation(
            "Type",
            TransferMode.ParameterToParameter,
            new ElementScope(ScopeKind.AllInProject),
            new[]
            {
                new TransferParameter(new ParameterRef("Код"), new ParameterRef("Код 2"), sourceFromType: true)
            });

        var restored = _serializer.Deserialize(_serializer.Serialize(operation));

        await Assert.That(restored.Parameters[0].SourceFromType).IsTrue();
    }

    [Test]
    public async Task Legacy_ParameterPayload_WithoutSourceFromType_DefaultsToFalse()
    {
        const string json =
            "{\"Name\":\"Copy\",\"Mode\":\"ParameterToParameter\",\"Scope\":{\"Kind\":\"AllInProject\"}," +
            "\"Parameters\":[{\"Source\":\"Старая марка\",\"Target\":\"Новая марка\"}]}";

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored.Parameters[0].SourceFromType).IsFalse();
    }

    [Test]
    public async Task List_RoundTrips()
    {
        var operations = new List<TransferOperation>
        {
            new("A", TransferMode.ParameterToParameter, new ElementScope(ScopeKind.AllInProject),
                new[] { new TransferParameter(new ParameterRef("X"), new ParameterRef("Y")) }),
            new("B", TransferMode.HostToNested, new ElementScope(ScopeKind.ActiveView),
                new[] { new TransferParameter(new ParameterRef("Z"), new ParameterRef("Z")) })
        };

        var restored = _serializer.DeserializeAll(_serializer.SerializeAll(operations));

        await Assert.That(restored.Count).IsEqualTo(2);
        await Assert.That(restored[1].Name).IsEqualTo("B");
        await Assert.That(restored[1].Mode).IsEqualTo(TransferMode.HostToNested);
    }

    [Test]
    public async Task Empty_List_RoundTrips()
    {
        var restored = _serializer.DeserializeAll(_serializer.SerializeAll(new List<TransferOperation>()));

        await Assert.That(restored.Count).IsEqualTo(0);
    }
}
