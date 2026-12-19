using BimContour.Revit.FilterAssigner.Core.Definitions;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.Ui.Core.ElementFilter;

namespace BimContour.Revit.FilterAssigner.Core.Tests;

public sealed class ConfigurationSerializerTests
{
    private readonly ConfigurationSerializer _serializer = new();

    private static AssignmentConfiguration CreateConfiguration()
    {
        var filter = new ElementFilterDefinition(
            new[] { "OST_Walls", "OST_Floors" },
            new[]
            {
                new ParameterEqualityRule("ADSK_Марка", "Отделка", ParameterRuleOperator.Contains, 0.5),
                new ParameterEqualityRule("BottomZ", "0", ParameterRuleOperator.GreaterOrEqual)
            },
            ElementFilterLogic.Or);

        return new AssignmentConfiguration(
            "Отделка",
            AssignmentScope.ActiveView,
            filter,
            new[] { "OST_RvtLinks" },
            new[]
            {
                new AssignmentRule("Марка", "A-1", TargetKind.Instance),
                new AssignmentRule("Комментарии", "Готово", TargetKind.Type)
            });
    }

    [Test]
    public async Task Configuration_RoundTrips()
    {
        var original = CreateConfiguration();

        var restored = _serializer.Deserialize(_serializer.Serialize(original));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Name).IsEqualTo("Отделка");
        await Assert.That(restored.Scope).IsEqualTo(AssignmentScope.ActiveView);
        await Assert.That(restored.Filter.Logic).IsEqualTo(ElementFilterLogic.Or);
        await Assert.That(restored.Filter.CategoryKeys).IsEquivalentTo(new[] { "OST_Walls", "OST_Floors" });
        await Assert.That(restored.Filter.Rules.Count).IsEqualTo(2);
        await Assert.That(restored.Filter.Rules[0].ParameterName).IsEqualTo("ADSK_Марка");
        await Assert.That(restored.Filter.Rules[0].Operator).IsEqualTo(ParameterRuleOperator.Contains);
        await Assert.That(restored.Filter.Rules[0].Tolerance).IsEqualTo(0.5);
        await Assert.That(restored.Filter.Rules[1].Operator).IsEqualTo(ParameterRuleOperator.GreaterOrEqual);
        await Assert.That(restored.ExcludedCategories).IsEquivalentTo(new[] { "OST_RvtLinks" });
        await Assert.That(restored.Rules.Count).IsEqualTo(2);
        await Assert.That(restored.Rules[0].TargetParameterName).IsEqualTo("Марка");
        await Assert.That(restored.Rules[0].ConstantValue).IsEqualTo("A-1");
        await Assert.That(restored.Rules[0].TargetKind).IsEqualTo(TargetKind.Instance);
        await Assert.That(restored.Rules[1].TargetKind).IsEqualTo(TargetKind.Type);
    }

    [Test]
    public async Task Legacy_WithoutFilterJson_UsesEmptyFilter()
    {
        const string json = """
            {
              "name": "Legacy",
              "scope": "AllInProject",
              "rules": [
                { "targetParameterName": "Марка", "constantValue": "A", "targetKind": "Type" }
              ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Filter.IsEmpty).IsTrue();
        await Assert.That(restored.Rules[0].TargetKind).IsEqualTo(TargetKind.Type);
    }

    [Test]
    public async Task Legacy_WithoutExcludedCategories_UsesDefaults()
    {
        const string json = """
            {
              "name": "Legacy",
              "scope": "AllInProject",
              "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.ExcludedCategories)
            .IsEquivalentTo(AssignmentConfiguration.DefaultExcludedCategories);
    }

    [Test]
    public async Task Legacy_WithoutTargetKind_DefaultsToInstance()
    {
        const string json = """
            {
              "name": "Legacy",
              "scope": "AllInProject",
              "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules[0].TargetKind).IsEqualTo(TargetKind.Instance);
    }

    [Test]
    public async Task UnknownTargetKind_FallsBackToInstance()
    {
        const string json = """
            {
              "name": "Unknown target kind",
              "scope": "AllInProject",
              "rules": [
                { "targetParameterName": "Марка", "constantValue": "A", "targetKind": "Sideways" }
              ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules[0].TargetKind).IsEqualTo(TargetKind.Instance);
    }

    [Test]
    public async Task UnknownScope_ReturnsNull()
    {
        const string json = """
            {
              "name": "Unknown scope",
              "scope": "Tomorrow",
              "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNull();
    }

    [Test]
    public async Task CorruptFilterJson_ReturnsNull()
    {
        const string json = """
            {
              "name": "Corrupt filter",
              "scope": "AllInProject",
              "filterJson": "{not json",
              "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNull();
    }

    [Test]
    public async Task UnknownFilterLogic_ReturnsNull()
    {
        const string json = """
            {
              "name": "Bad logic",
              "scope": "AllInProject",
              "filterJson": "{\"logic\":\"Xor\"}",
              "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNull();
    }

    [Test]
    public async Task CorruptJson_ReturnsNull()
    {
        var restored = _serializer.Deserialize("{not json");

        await Assert.That(restored).IsNull();
    }

    [Test]
    public async Task NullOrWhitespace_ReturnsNull()
    {
        await Assert.That(_serializer.Deserialize(null)).IsNull();
        await Assert.That(_serializer.Deserialize("   ")).IsNull();
    }

    [Test]
    public async Task NoRules_ReturnsNull()
    {
        const string json = """{ "name": "No rules", "scope": "AllInProject", "rules": [] }""";

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNull();
    }

    [Test]
    public async Task InvalidRuleEntries_AreSkipped()
    {
        const string json = """
            {
              "name": "Mixed",
              "scope": "AllInProject",
              "rules": [
                { "targetParameterName": " ", "constantValue": "A" },
                { "targetParameterName": "Марка", "constantValue": "B" }
              ]
            }
            """;

        var restored = _serializer.Deserialize(json);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Rules.Count).IsEqualTo(1);
        await Assert.That(restored.Rules[0].ConstantValue).IsEqualTo("B");
    }

    [Test]
    public async Task List_RoundTrips()
    {
        var configurations = new List<AssignmentConfiguration>
        {
            CreateConfiguration(),
            new("Second", AssignmentScope.AllInProject, ElementFilterDefinition.Empty,
                Array.Empty<string>(), new[] { new AssignmentRule("Комментарии", "B") })
        };

        var restored = _serializer.DeserializeAll(_serializer.SerializeAll(configurations));

        await Assert.That(restored.Count).IsEqualTo(2);
        await Assert.That(restored[0].Name).IsEqualTo("Отделка");
        await Assert.That(restored[1].Name).IsEqualTo("Second");
        await Assert.That(restored[1].Rules[0].TargetKind).IsEqualTo(TargetKind.Instance);
    }

    [Test]
    public async Task Empty_List_RoundTrips()
    {
        var restored = _serializer.DeserializeAll(_serializer.SerializeAll(Array.Empty<AssignmentConfiguration>()));

        await Assert.That(restored.Count).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyOrWhitespaceList_ReturnsEmpty()
    {
        await Assert.That(_serializer.DeserializeAll(null).Count).IsEqualTo(0);
        await Assert.That(_serializer.DeserializeAll("   ").Count).IsEqualTo(0);
    }

    [Test]
    public async Task BrokenListEntry_IsSkipped()
    {
        const string json = """
            [
              {
                "name": "Good",
                "scope": "AllInProject",
                "rules": [ { "targetParameterName": "Марка", "constantValue": "A" } ]
              },
              {
                "name": "",
                "rules": [ { "targetParameterName": "Марка", "constantValue": "B" } ]
              }
            ]
            """;

        var restored = _serializer.DeserializeAll(json);

        await Assert.That(restored.Count).IsEqualTo(1);
        await Assert.That(restored[0].Name).IsEqualTo("Good");
    }
}
