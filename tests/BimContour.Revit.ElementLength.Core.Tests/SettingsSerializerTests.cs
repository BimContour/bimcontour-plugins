using BimContour.Revit.ElementLength.Core.Definitions;
using BimContour.Revit.ElementLength.Core.Serialization;

namespace BimContour.Revit.ElementLength.Core.Tests;

public sealed class SettingsSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesTheSettings()
    {
        var settings = new ElementLengthSettings(
            "Demo_Масса погонного метра",
            [12345L, 67890L],
            [new GroupMassAssignment("200x200#25", 59.7), new GroupMassAssignment("300x200#26", 60.8)]);

        var serializer = new SettingsSerializer();
        var roundTripped = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped!.MassParameterName).IsEqualTo("Demo_Масса погонного метра");
        await Assert.That(roundTripped.IncludedCategoryIds).IsEquivalentTo([12345L, 67890L]);
        await Assert.That(roundTripped.MassAssignments).Count().IsEqualTo(2);
        await Assert.That(roundTripped.MassAssignments[0].GroupKey).IsEqualTo("200x200#25");
        await Assert.That(roundTripped.MassAssignments[0].MassPerMeterKg).IsEqualTo(59.7);
    }

    [Test]
    public async Task RoundTrip_PreservesTheDensity()
    {
        var settings = new ElementLengthSettings(
            "Demo_Масса погонного метра",
            [1L],
            [new GroupMassAssignment("200x200#25", 59.7, 2700.0)]);

        var roundTripped = new SettingsSerializer().Deserialize(new SettingsSerializer().Serialize(settings));

        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped!.MassAssignments[0].DensityKgPerCubicMeter).IsEqualTo(2700.0);
    }

    [Test]
    public async Task MissingDensity_FallsBackToTheDefaultSteelDensity()
    {
        // The payload of a document saved before the density column existed — the field is absent.
        var payload = "{\"MassParameterName\":\"Demo_Масса погонного метра\",\"MassAssignments\":[{\"GroupKey\":\"200x200#25\",\"MassPerMeterKg\":59.7}]}";

        var roundTripped = new SettingsSerializer().Deserialize(payload);

        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped!.MassAssignments[0].DensityKgPerCubicMeter).IsEqualTo(7850.0);
    }

    [Test]
    public async Task LegacyPayloadWithExcludedCategories_IsIgnored()
    {
        // A document saved before the «Кроме категорий» step was removed — the payload still
        // carries the field. It must not break the load, and the exclusions must not be written
        // back: the old value is ignored, the rest of the settings survive.
        var payload = "{\"MassParameterName\":\"Demo_Масса погонного метра\",\"IncludedCategoryIds\":[12345],\"ExcludedCategoryIds\":[11111],\"MassAssignments\":[{\"GroupKey\":\"200x200#25\",\"MassPerMeterKg\":59.7,\"DensityKgPerCubicMeter\":7850}]}";

        var serializer = new SettingsSerializer();
        var restored = serializer.Deserialize(payload);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.IncludedCategoryIds).IsEquivalentTo([12345L]);
        await Assert.That(restored.MassAssignments).Count().IsEqualTo(1);
        await Assert.That(serializer.Serialize(restored)).DoesNotContain("11111");
    }

    [Test]
    public async Task EmptyPayload_ReturnsNull()
    {
        await Assert.That(new SettingsSerializer().Deserialize(null)).IsNull();
        await Assert.That(new SettingsSerializer().Deserialize(string.Empty)).IsNull();
    }

    [Test]
    public async Task MalformedPayload_ReturnsNull()
    {
        await Assert.That(new SettingsSerializer().Deserialize("{not json")).IsNull();
    }

    [Test]
    public async Task NonPositiveMasses_AreDroppedOnLoad()
    {
        var settings = new ElementLengthSettings(
            "Demo_Масса погонного метра",
            [1L],
            [new GroupMassAssignment("200x200#25", 59.7), new GroupMassAssignment("300x200#26", -3.0)]);

        var roundTripped = new SettingsSerializer().Deserialize(new SettingsSerializer().Serialize(settings));

        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped!.MassAssignments).Count().IsEqualTo(1);
    }

    [Test]
    public async Task EmptySettings_RoundTrip()
    {
        var settings = new ElementLengthSettings(string.Empty, [], []);

        var roundTripped = new SettingsSerializer().Deserialize(new SettingsSerializer().Serialize(settings));

        await Assert.That(roundTripped).IsNotNull();
        await Assert.That(roundTripped!.IncludedCategoryIds).Count().IsEqualTo(0);
        await Assert.That(roundTripped.MassAssignments).Count().IsEqualTo(0);
    }
}
