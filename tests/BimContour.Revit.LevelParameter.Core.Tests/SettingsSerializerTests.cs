using BimContour.Revit.LevelParameter.Core.Definitions;
using BimContour.Revit.LevelParameter.Core.Serialization;

namespace BimContour.Revit.LevelParameter.Core.Tests;

public sealed class SettingsSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesSettings()
    {
        var serializer = new SettingsSerializer();
        var settings = new LevelParameterSettings("Этаж", LevelScope.ActiveView, new[]
        {
            new LevelAssignment("key-1", isIncluded: false, value: "Подвал"),
            new LevelAssignment("key-2", isIncluded: true, value: "2")
        }, new long[] { 101, 202 });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Этаж");
        await Assert.That(restored.Scope).IsEqualTo(LevelScope.ActiveView);
        await Assert.That(restored.Assignments.Count).IsEqualTo(2);
        await Assert.That(restored.Assignments[0].Key).IsEqualTo("key-1");
        await Assert.That(restored.Assignments[0].IsIncluded).IsFalse();
        await Assert.That(restored.Assignments[0].Value).IsEqualTo("Подвал");
        await Assert.That(restored.Assignments[1].Key).IsEqualTo("key-2");
        await Assert.That(restored.Assignments[1].IsIncluded).IsTrue();
        await Assert.That(restored.Assignments[1].Value).IsEqualTo("2");
        await Assert.That(restored.ExcludedCategoryIds.Count).IsEqualTo(2);
        await Assert.That(restored.ExcludedCategoryIds[0]).IsEqualTo(101L);
        await Assert.That(restored.ExcludedCategoryIds[1]).IsEqualTo(202L);
    }

    [Test]
    public async Task Deserialize_PayloadWithoutExcludedCategories_YieldsEmptyList()
    {
        var serializer = new SettingsSerializer();

        // Settings written before the exclusion feature carry no category list.
        var restored = serializer.Deserialize(
            "{\"Scope\":\"AllInProject\",\"TargetParameterName\":\"Этаж\",\"Assignments\":[]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.ExcludedCategoryIds.Count).IsEqualTo(0);
    }

    [Test]
    public async Task RoundTrip_PreservesViewTemplateIds()
    {
        var serializer = new SettingsSerializer();
        var settings = new LevelParameterSettings(
            "Этаж",
            LevelScope.AllInProject,
            Array.Empty<LevelAssignment>(),
            Array.Empty<long>(),
            planTemplateId: 111,
            threeDTemplateId: 222);

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.PlanTemplateId).IsEqualTo(111L);
        await Assert.That(restored.ThreeDTemplateId).IsEqualTo(222L);
    }

    [Test]
    public async Task Deserialize_PayloadWithoutTemplateIds_YieldsNullIds()
    {
        var serializer = new SettingsSerializer();

        // Settings written before the view-template feature carry no template ids.
        var restored = serializer.Deserialize(
            "{\"Scope\":\"AllInProject\",\"TargetParameterName\":\"Этаж\",\"Assignments\":[]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.PlanTemplateId).IsNull();
        await Assert.That(restored.ThreeDTemplateId).IsNull();
    }

    [Test]
    public async Task RoundTrip_PreservesPlanApplyFilter()
    {
        var serializer = new SettingsSerializer();
        var settings = new LevelParameterSettings(
            "Этаж",
            LevelScope.AllInProject,
            Array.Empty<LevelAssignment>(),
            Array.Empty<long>(),
            planApplyFilter: false);

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.PlanApplyFilter).IsFalse();
    }

    [Test]
    public async Task Deserialize_PayloadWithoutPlanApplyFilter_YieldsTrue()
    {
        var serializer = new SettingsSerializer();

        // Settings written before the filter checkbox carry no flag; the filter used to be applied
        // always, so a missing field must read as «on».
        var restored = serializer.Deserialize(
            "{\"Scope\":\"AllInProject\",\"TargetParameterName\":\"Этаж\",\"Assignments\":[]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.PlanApplyFilter).IsTrue();
    }

    [Test]
    public async Task Deserialize_EmptyOrMalformedPayload_ReturnsNull()
    {
        var serializer = new SettingsSerializer();

        await Assert.That(serializer.Deserialize(string.Empty)).IsNull();
        await Assert.That(serializer.Deserialize("{not json")).IsNull();
    }

    [Test]
    public async Task Deserialize_EmptyAssignments_ReturnsSettingsWithoutRows()
    {
        var serializer = new SettingsSerializer();
        var settings = new LevelParameterSettings("Этаж", LevelScope.AllInProject, Array.Empty<LevelAssignment>(), Array.Empty<long>());

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Assignments.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Deserialize_UndefinedScopeValue_FallsBackToAllInProject()
    {
        var serializer = new SettingsSerializer();

        // "5" is not a defined LevelScope, but Enum.TryParse accepts numeric strings.
        var restored = serializer.Deserialize("{\"Scope\":\"5\",\"TargetParameterName\":\"Этаж\",\"Assignments\":[]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Scope).IsEqualTo(LevelScope.AllInProject);
    }

    [Test]
    public async Task Deserialize_NullAssignmentEntry_IsSkipped()
    {
        var serializer = new SettingsSerializer();

        // A null entry in the array must not discard the whole payload.
        var restored = serializer.Deserialize(
            "{\"Scope\":\"AllInProject\",\"TargetParameterName\":\"Этаж\",\"Assignments\":[null,{\"Key\":\"k\",\"IsIncluded\":true,\"Value\":\"1\"}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.Assignments.Count).IsEqualTo(1);
        await Assert.That(restored.Assignments[0].Key).IsEqualTo("k");
    }
}
