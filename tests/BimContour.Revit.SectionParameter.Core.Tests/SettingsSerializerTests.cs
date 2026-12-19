using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.SectionParameter.Core.Serialization;

namespace BimContour.Revit.SectionParameter.Core.Tests;

public sealed class SettingsSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesSettings()
    {
        var serializer = new SettingsSerializer();
        var settings = new SectionParameterSettings("Секция", new[]
        {
            new FormAssignment("key-1", isIncluded: false),
            new FormAssignment("key-2", isIncluded: true)
        });

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Секция");
        await Assert.That(restored.FormAssignments.Count).IsEqualTo(2);
        await Assert.That(restored.FormAssignments[0].Key).IsEqualTo("key-1");
        await Assert.That(restored.FormAssignments[0].IsIncluded).IsFalse();
        await Assert.That(restored.FormAssignments[1].Key).IsEqualTo("key-2");
        await Assert.That(restored.FormAssignments[1].IsIncluded).IsTrue();
    }

    [Test]
    public async Task Deserialize_LegacyPayloadWithUnknownFields_IsTolerated()
    {
        var serializer = new SettingsSerializer();

        // Payloads of the family-based version carry the form name and the form family list; both
        // are obsolete now and must not break the document's settings.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Секция\",\"FormAssignments\":[{\"Key\":\"k\",\"IsIncluded\":true,\"Name\":\"A\"}],\"FormFamilyNames\":[\"F\"],\"LastFormFamilyName\":\"F\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Секция");
        await Assert.That(restored.FormAssignments.Count).IsEqualTo(1);
        await Assert.That(restored.FormAssignments[0].Key).IsEqualTo("k");
        await Assert.That(restored.FormAssignments[0].IsIncluded).IsTrue();
    }

    [Test]
    public async Task Deserialize_PayloadWithoutAssignments_YieldsEmptyRows()
    {
        var serializer = new SettingsSerializer();

        var restored = serializer.Deserialize("{\"TargetParameterName\":\"Секция\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TargetParameterName).IsEqualTo("Секция");
        await Assert.That(restored.FormAssignments.Count).IsEqualTo(0);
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
        var settings = new SectionParameterSettings("Секция", Array.Empty<FormAssignment>());

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.FormAssignments.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Deserialize_NullAssignmentEntry_IsSkipped()
    {
        var serializer = new SettingsSerializer();

        // A null entry in the array must not discard the whole payload.
        var restored = serializer.Deserialize(
            "{\"TargetParameterName\":\"Секция\",\"FormAssignments\":[null,{\"Key\":\"k\",\"IsIncluded\":true}]}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.FormAssignments.Count).IsEqualTo(1);
        await Assert.That(restored.FormAssignments[0].Key).IsEqualTo("k");
    }
}
