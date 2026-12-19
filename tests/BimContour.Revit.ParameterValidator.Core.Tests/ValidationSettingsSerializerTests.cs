using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Serialization;

namespace BimContour.Revit.ParameterValidator.Core.Tests;

/// <summary>
///     The Extensible Storage payload of the plugin settings.
/// </summary>
public sealed class ValidationSettingsSerializerTests
{
    [Test]
    public async Task RoundTrip_PreservesSettings()
    {
        var serializer = new ValidationSettingsSerializer();
        var settings = new ValidationSettings
        {
            TableFilePath = @"C:\Tables\Classifier.xlsx",
            CodeParameterName = "Код по классификатору",
            PlaceholderCodes = "999, 888",
            ExcludedCategoryIds = new List<long> { 101, 202 }
        };

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TableFilePath).IsEqualTo(settings.TableFilePath);
        await Assert.That(restored.CodeParameterName).IsEqualTo(settings.CodeParameterName);
        await Assert.That(restored.PlaceholderCodes).IsEqualTo("999, 888");
        await Assert.That(restored.ExcludedCategoryIds.Count).IsEqualTo(2);
        await Assert.That(restored.ExcludedCategoryIds[0]).IsEqualTo(101);
        await Assert.That(restored.ExcludedCategoryIds[1]).IsEqualTo(202);
    }

    [Test]
    public async Task RoundTrip_EmptySettings_PreservesDefaults()
    {
        var serializer = new ValidationSettingsSerializer();

        var restored = serializer.Deserialize(serializer.Serialize(new ValidationSettings()));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TableFilePath).IsEqualTo(string.Empty);
        await Assert.That(restored.CodeParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(restored.PlaceholderCodes).IsEqualTo("999");
        await Assert.That(restored.ExcludedCategoryIds.Count).IsEqualTo(0);
        await Assert.That(restored.ValidateDetailComponents).IsFalse();
    }

    [Test]
    public async Task RoundTrip_DetailComponentsOption_IsPreserved()
    {
        var serializer = new ValidationSettingsSerializer();
        var settings = new ValidationSettings { ValidateDetailComponents = true };

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.ValidateDetailComponents).IsTrue();
    }

    [Test]
    public async Task RoundTrip_EmptyPlaceholderCodes_ArePreserved()
    {
        var serializer = new ValidationSettingsSerializer();
        var settings = new ValidationSettings { PlaceholderCodes = string.Empty };

        var restored = serializer.Deserialize(serializer.Serialize(settings));

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.PlaceholderCodes).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Deserialize_PayloadWithoutFields_FallsBackToDefaults()
    {
        var serializer = new ValidationSettingsSerializer();

        var restored = serializer.Deserialize("{\"TableFilePath\":\"table.xlsx\"}");

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored!.TableFilePath).IsEqualTo("table.xlsx");
        await Assert.That(restored.CodeParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(restored.PlaceholderCodes).IsEqualTo("999");
        await Assert.That(restored.ExcludedCategoryIds.Count).IsEqualTo(0);
        await Assert.That(restored.ValidateDetailComponents).IsFalse();
    }

    [Test]
    public async Task Deserialize_EmptyOrMalformedPayload_ReturnsNull()
    {
        var serializer = new ValidationSettingsSerializer();

        await Assert.That(serializer.Deserialize(null)).IsNull();
        await Assert.That(serializer.Deserialize(string.Empty)).IsNull();
        await Assert.That(serializer.Deserialize("   ")).IsNull();
        await Assert.That(serializer.Deserialize("{not json")).IsNull();
    }

    [Test]
    public async Task Serialize_NullSettings_ThrowsArgumentNullException()
    {
        var serializer = new ValidationSettingsSerializer();

        await Assert.That(() => serializer.Serialize(null!)).Throws<ArgumentNullException>();
    }
}
