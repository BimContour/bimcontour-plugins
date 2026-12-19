using System;
using BimContour.Revit.CodeSchedules.Core.CheckViews;

namespace BimContour.Revit.CodeSchedules.Core.Tests;

/// <summary>
///     Formats the check-view command summaries: the per-status counts, the distinct problem
///     reasons and the error flag.
/// </summary>
public sealed class CheckViewSummaryTests
{
    [Test]
    public async Task FormatCreate_CountsEveryStatusAndListsReasons()
    {
        var outcomes = new[]
        {
            Outcome("05.01.02", CheckViewOutcomeStatus.Created),
            Outcome("05.01.03", CheckViewOutcomeStatus.AlreadyExists),
            Outcome("05.01.04", CheckViewOutcomeStatus.CreatedWithoutFilter, "Параметр не найден."),
            Outcome("05.01.05", CheckViewOutcomeStatus.CreatedWithoutFilter, "Параметр не найден."),
            Outcome("05.01.06", CheckViewOutcomeStatus.Failed, "Категория не найдена.")
        };

        var summary = CheckViewSummary.FormatCreate(outcomes);

        await Assert.That(summary).IsEqualTo(
            "Создано: 1, уже существовали: 1, без фильтра: 2, ошибок: 1, "
            + "причины: Параметр не найден; Категория не найдена.");
    }

    [Test]
    public async Task FormatCreate_NoProblems_OmitsReasons()
    {
        var outcomes = new[]
        {
            Outcome("05.01.02", CheckViewOutcomeStatus.Created),
            Outcome("05.01.03", CheckViewOutcomeStatus.AlreadyExists)
        };

        var summary = CheckViewSummary.FormatCreate(outcomes);

        await Assert.That(summary).IsEqualTo("Создано: 1, уже существовали: 1, без фильтра: 0, ошибок: 0.");
    }

    [Test]
    public async Task HasProblems_OnlyForFailuresAndMissingFilters()
    {
        await Assert.That(CheckViewSummary.HasProblems(new[]
        {
            Outcome("05.01.02", CheckViewOutcomeStatus.Created),
            Outcome("05.01.03", CheckViewOutcomeStatus.AlreadyExists),
            Outcome("05.01.04", CheckViewOutcomeStatus.Opened),
            Outcome("05.01.05", CheckViewOutcomeStatus.Missing)
        })).IsFalse();

        await Assert.That(CheckViewSummary.HasProblems(new[]
        {
            Outcome("05.01.04", CheckViewOutcomeStatus.CreatedWithoutFilter, "Параметр не найден.")
        })).IsTrue();

        await Assert.That(CheckViewSummary.HasProblems(new[]
        {
            Outcome("05.01.06", CheckViewOutcomeStatus.Failed, "Ошибка.")
        })).IsTrue();
    }

    [Test]
    public async Task FormatOpen_CountsOpenedMissingAndFailed()
    {
        var outcomes = new[]
        {
            Outcome("05.01.02", CheckViewOutcomeStatus.Opened),
            Outcome("05.01.03", CheckViewOutcomeStatus.Missing),
            Outcome("05.01.04", CheckViewOutcomeStatus.Failed, "Ошибка.")
        };

        var summary = CheckViewSummary.FormatOpen(outcomes);

        await Assert.That(summary).IsEqualTo("Открыто: 1, отсутствуют: 1, ошибок: 1.");
    }

    [Test]
    public async Task Format_NullOutcomes_Throws()
    {
        await Assert.That(() => CheckViewSummary.FormatCreate(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CheckViewSummary.FormatOpen(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => CheckViewSummary.HasProblems(null!)).Throws<ArgumentNullException>();
    }

    private static CheckViewOutcome Outcome(string key, CheckViewOutcomeStatus status, string message = "")
        => new(key, status, message);
}
