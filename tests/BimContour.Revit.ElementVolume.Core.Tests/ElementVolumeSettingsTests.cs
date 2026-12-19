using BimContour.Revit.ElementVolume.Core.Settings;

namespace BimContour.Revit.ElementVolume.Core.Tests;

public sealed class ElementVolumeSettingsTests
{
    [Test]
    public async Task Defaults_DescribeTheReferenceModel()
    {
        var defaults = new ElementVolumeSettings(
            ElementVolumeSettings.DefaultParameterName,
            ElementVolumeSettings.DefaultExcludedMaterials,
            ElementVolumeSettings.DefaultCreateProjectParameter);

        await Assert.That(defaults.ParameterName).IsEqualTo("Объем");
        await Assert.That(defaults.ExcludedMaterials).IsEqualTo(
            "Керамогранит; Отделоч; Отделка; Плитка; Штукатурка; Краска; Обои");
        await Assert.That(defaults.CreateProjectParameter).IsTrue();
    }

    [Test]
    public async Task Defaults_FormAWorkingFilter()
    {
        var settings = new ElementVolumeSettings(
            ElementVolumeSettings.DefaultParameterName,
            ElementVolumeSettings.DefaultExcludedMaterials,
            ElementVolumeSettings.DefaultCreateProjectParameter);

        var filter = settings.CreateMaterialFilter();

        await Assert.That(filter.IsExcluded("_06_Керамогранит_Серый светлый_600х600мм")).IsTrue();
        await Assert.That(filter.IsExcluded("_01_Бетон")).IsFalse();
        await Assert.That(filter.IsExcluded("_05_Клей плиточный")).IsFalse();
    }

    [Test]
    public async Task Validate_EmptyParameterName_IsReported()
    {
        var settings = new ElementVolumeSettings(string.Empty, "Плитка", true);
        var whitespace = new ElementVolumeSettings("   ", "Плитка", true);

        await Assert.That(settings.Validate()).IsEqualTo(ElementVolumeSettingsError.EmptyParameterName);
        await Assert.That(whitespace.Validate()).IsEqualTo(ElementVolumeSettingsError.EmptyParameterName);
    }

    [Test]
    public async Task Validate_CompleteSettings_AreValid()
    {
        var settings = new ElementVolumeSettings("Объем", "Плитка", true);

        await Assert.That(settings.Validate()).IsEqualTo(ElementVolumeSettingsError.None);
    }

    [Test]
    public async Task EffectiveNames_AreTrimmed()
    {
        var settings = new ElementVolumeSettings("  Объем  ", "Плитка", true);

        await Assert.That(settings.EffectiveParameterName).IsEqualTo("Объем");
    }

    [Test]
    public async Task NullArguments_DoNotThrow()
    {
        var settings = new ElementVolumeSettings(null!, null!, false);

        await Assert.That(settings.ParameterName).IsEqualTo(string.Empty);
        await Assert.That(settings.ExcludedMaterials).IsEqualTo(string.Empty);
        await Assert.That(settings.CreateMaterialFilter().IsEmpty).IsTrue();
    }
}
