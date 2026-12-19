using BimContour.Revit.StubCode.Core.Definitions;
using BimContour.Revit.StubCode.Core.Settings;

namespace BimContour.Revit.StubCode.Core.Tests;

/// <summary>The normalized run options: the defaults, the trimming and the required stub code.</summary>
public sealed class StubCodeOptionsTests
{
    [Test]
    public async Task CreateDefault_UsesTheStubCodeDefaults()
    {
        var options = StubCodeOptions.CreateDefault();

        await Assert.That(options.ParameterName).IsEqualTo(StubCodeDefaults.ParameterName);
        await Assert.That(options.ParameterName).IsEqualTo("Код по классификатору");
        await Assert.That(options.StubCode).IsEqualTo(StubCodeDefaults.StubCode);
        await Assert.That(options.StubCode).IsEqualTo("999");
        await Assert.That(options.OverwriteExisting).IsFalse();
    }

    [Test]
    public async Task Normalize_TrimsTheValues()
    {
        var options = StubCodeOptions.Normalize("  Мой параметр  ", "  999  ", true);

        await Assert.That(options.ParameterName).IsEqualTo("Мой параметр");
        await Assert.That(options.StubCode).IsEqualTo("999");
        await Assert.That(options.OverwriteExisting).IsTrue();
    }

    [Test]
    public async Task Normalize_BlankParameterName_FallsBackToTheDefault()
    {
        var options = StubCodeOptions.Normalize("   ", "999", false);

        await Assert.That(options.ParameterName).IsEqualTo(StubCodeDefaults.ParameterName);
    }

    [Test]
    public async Task Normalize_NullParameterName_FallsBackToTheDefault()
    {
        var options = StubCodeOptions.Normalize(null, "999", false);

        await Assert.That(options.ParameterName).IsEqualTo(StubCodeDefaults.ParameterName);
    }

    [Test]
    public async Task Normalize_KeepsTheOverwriteMode()
    {
        var options = StubCodeOptions.Normalize("Параметр", "999", true);

        await Assert.That(options.OverwriteExisting).IsTrue();
    }

    [Test]
    public async Task Normalize_EmptyStubCode_ThrowsArgumentException()
    {
        await Assert.That(() => StubCodeOptions.Normalize("Параметр", "   ", false)).Throws<ArgumentException>();
        await Assert.That(() => StubCodeOptions.Normalize("Параметр", null, false)).Throws<ArgumentException>();
    }
}
