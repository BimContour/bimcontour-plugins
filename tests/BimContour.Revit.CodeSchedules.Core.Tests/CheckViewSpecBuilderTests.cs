using System;
using System.Collections.Generic;
using BimContour.Revit.CodeSchedules.Core.CheckViews;
using BimContour.Revit.CodeSchedules.Core.Schedules;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Builds one check-view row per schedule spec with a classifier code: code-less positions are
///     skipped, duplicate codes collapse to one row and names are sanitized for Revit.
/// </summary>
public sealed class CheckViewSpecBuilderTests
{
    [Test]
    public async Task Build_CodeSpec_ProducesRowWithNames()
    {
        var specs = new[] { Spec("05.01.02", "Форшахта", "Стены") };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows).Count().IsEqualTo(1);
        await Assert.That(rows[0].Key).IsEqualTo("05.01.02");
        await Assert.That(rows[0].Code).IsEqualTo("05.01.02");
        await Assert.That(rows[0].Description).IsEqualTo("Форшахта");
        await Assert.That(rows[0].CategoryNames).IsEquivalentTo(new[] { "Стены" });
        await Assert.That(rows[0].ViewName).IsEqualTo("05.01.02 Форшахта");
        await Assert.That(rows[0].TemplateName).IsEqualTo("Шаблон 05.01.02 Форшахта");
    }

    [Test]
    public async Task Build_NoDescription_UsesCodeAlone()
    {
        var specs = new[]
        {
            Spec("05.01.02", "", "Стены"),
            Spec("05.01.03", "   ", "Стены")
        };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows[0].ViewName).IsEqualTo("05.01.02");
        await Assert.That(rows[0].TemplateName).IsEqualTo("Шаблон 05.01.02");
        await Assert.That(rows[1].ViewName).IsEqualTo("05.01.03");
        await Assert.That(rows[1].TemplateName).IsEqualTo("Шаблон 05.01.03");
    }

    [Test]
    public async Task Build_CodeLessSpecs_AreSkipped()
    {
        var specs = new[]
        {
            Spec(null, "Помещения", "Помещения"),
            Spec("05.01.02", "Форшахта", "Стены")
        };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows).Count().IsEqualTo(1);
        await Assert.That(rows[0].Code).IsEqualTo("05.01.02");
    }

    [Test]
    public async Task Build_DuplicateCodes_CollapseToOneRow()
    {
        var specs = new[]
        {
            Spec("05.01.02", "Форшахта", "Стены"),
            Spec("05.01.02", "Форшахта", "Перекрытия")
        };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows).Count().IsEqualTo(1);
    }

    [Test]
    public async Task Build_PreservesSpecOrder()
    {
        var specs = new[]
        {
            Spec("05.01.03", "Стена в грунте", "Стены"),
            Spec("05.01.02", "Форшахта", "Стены")
        };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows[0].Code).IsEqualTo("05.01.03");
        await Assert.That(rows[1].Code).IsEqualTo("05.01.02");
    }

    [Test]
    public async Task ViewName_SanitizesProhibitedCharacters()
    {
        var rows = CheckViewSpecBuilder.Build(new[] { Spec("05:01|02", "Форшахта", "Стены") });

        await Assert.That(rows[0].ViewName).IsEqualTo("05 01 02 Форшахта");
        await Assert.That(rows[0].TemplateName).IsEqualTo("Шаблон 05 01 02 Форшахта");
    }

    [Test]
    public async Task Build_SanitizedNamesColliding_GetNumericSuffix()
    {
        var specs = new[]
        {
            Spec("05:01", "Форшахта", "Стены"),
            Spec("05|01", "Форшахта", "Стены")
        };

        var rows = CheckViewSpecBuilder.Build(specs);

        await Assert.That(rows[0].ViewName).IsEqualTo("05 01 Форшахта");
        await Assert.That(rows[1].ViewName).IsEqualTo("05 01 Форшахта (2)");
        await Assert.That(rows[0].TemplateName).IsEqualTo("Шаблон 05 01 Форшахта");
        await Assert.That(rows[1].TemplateName).IsEqualTo("Шаблон 05 01 Форшахта (2)");
        await Assert.That(rows[0].Key).IsNotEqualTo(rows[1].Key);
    }

    [Test]
    public async Task Build_PlainSpec_HasNoValueFilter()
    {
        // The value filter is optional: the code's plain check view still carries no value filter
        // after the constructor gained its seventh argument.
        var rows = CheckViewSpecBuilder.Build(new[] { Spec("05.01.02", "Форшахта", "Стены") });

        await Assert.That(rows[0].ValueFilter).IsNull();
    }

    [Test]
    public async Task Build_NullSpecs_Throws()
    {
        await Assert.That(() => CheckViewSpecBuilder.Build(null!)).Throws<ArgumentNullException>();
    }

    private static ScheduleSpec Spec(string? code, string description, params string[] categories)
        => new("Спецификация", code, description, categories, Array.Empty<string>(), Array.Empty<string>());
}
