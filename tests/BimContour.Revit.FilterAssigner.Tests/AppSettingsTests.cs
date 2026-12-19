using BimContour.Revit.FilterAssigner.Models;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.FilterAssigner.Tests;

/// <summary>
///     Tests for the global assignment settings: overwriting existing values is the default, and a
///     settings payload written before that default (the unversioned format) is migrated once.
/// </summary>
public sealed class AppSettingsTests : RevitApiTest
{
    [Test]
    public async Task Default_OverwriteExistingValues_IsEnabled()
    {
        var settings = new AppSettings();

        await Assert.That(settings.OverwriteExistingValues).IsTrue();
        await Assert.That(settings.SettingsVersion).IsEqualTo(0);
    }

    [Test]
    public async Task Normalize_UnversionedPayload_EnablesOverwriteAndStampsVersion()
    {
        var settings = new AppSettings { OverwriteExistingValues = false };

        AppSettings.Normalize(settings);

        await Assert.That(settings.OverwriteExistingValues).IsTrue();
        await Assert.That(settings.SettingsVersion).IsEqualTo(AppSettings.CurrentSettingsVersion);
    }

    [Test]
    public async Task Normalize_VersionedPayload_KeepsOverwriteDisabledByUser()
    {
        var settings = new AppSettings
        {
            OverwriteExistingValues = false,
            SettingsVersion = AppSettings.CurrentSettingsVersion
        };

        AppSettings.Normalize(settings);

        await Assert.That(settings.OverwriteExistingValues).IsFalse();
        await Assert.That(settings.SettingsVersion).IsEqualTo(AppSettings.CurrentSettingsVersion);
    }
}
