using BimContour.Revit.CodeSchedules.Core.Naming;
using BimContour.Revit.CodeSchedules.Core.Schedules;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     The schedule name joins the classifier code and its description and is sanitized for Revit.
/// </summary>
public sealed class ScheduleNamerTests
{
    [Test]
    public async Task Build_CodeAndDescription_AreJoined()
    {
        await Assert.That(ScheduleNamer.Build("05.01.02", "Форшахта")).IsEqualTo("05.01.02 Форшахта");
    }

    [Test]
    public async Task Build_NullCode_UsesDescription()
    {
        await Assert.That(ScheduleNamer.Build(null, "Помещения")).IsEqualTo("Помещения");
    }

    [Test]
    public async Task Build_EmptyParts_FallBackToGenericName()
    {
        await Assert.That(ScheduleNamer.Build(null, "   ")).IsEqualTo("Спецификация");
    }

    [Test]
    public async Task Build_ProhibitedCharacters_AreReplacedWithSpaces()
    {
        await Assert.That(ScheduleNamer.Build("05.01|02", "Форшахта")).IsEqualTo("05.01 02 Форшахта");
    }

    [Test]
    public async Task Sanitize_RepeatedWhitespace_IsCollapsed()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("  A   B  ")).IsEqualTo("A B");
    }

    [Test]
    public async Task Sanitize_OnlyProhibited_FallsBack()
    {
        await Assert.That(RevitNameSanitizer.Sanitize("|:", "Запасной")).IsEqualTo("Запасной");
    }
}
