using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     У каждого корпуса свои ТЭП: снимок знает список корпусов, фильтруется по корпусу, а
///     проверочная модель (контуры этажей) у каждого корпуса своя.
/// </summary>
public sealed class TepCorpusTests
{
    [Test]
    public async Task Snapshot_Corpora_ListsDistinctValuesAndUnknownGroup()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1"),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 2", elementId: 2),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 3),
            SnapshotFactory.Element("Стены", 1, elementId: 4)
        });

        await Assert.That(snapshot.Corpora.Count).IsEqualTo(3);
        await Assert.That(snapshot.Corpora[0]).IsEqualTo("Корпус 1");
        await Assert.That(snapshot.Corpora[1]).IsEqualTo("Корпус 2");
        await Assert.That(snapshot.Corpora[2]).IsEqualTo(TepCorpus.UnknownName);
    }

    [Test]
    public async Task Snapshot_WithoutCorpusParameter_HasSingleUnknownGroup()
    {
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", 1) });

        await Assert.That(snapshot.Corpora.Count).IsEqualTo(1);
        await Assert.That(snapshot.Corpora[0]).IsEqualTo(TepCorpus.UnknownName);
    }

    [Test]
    public async Task Snapshot_FilterByCorpus_KeepsOnlyThatCorporaElements()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1"),
            SnapshotFactory.Element("Стены", 2, corpus: "Корпус 2", elementId: 2),
            SnapshotFactory.Element("Стены", 3, elementId: 3)
        });

        TepModelSnapshot first = snapshot.FilterByCorpus("Корпус 1");
        TepModelSnapshot unknown = snapshot.FilterByCorpus(TepCorpus.UnknownName);

        await Assert.That(first.Elements.Count).IsEqualTo(1);
        await Assert.That(first.Elements[0].Corpus).IsEqualTo("Корпус 1");
        await Assert.That(unknown.Elements.Count).IsEqualTo(1);
        await Assert.That(unknown.Elements[0].FloorNumber).IsEqualTo(3);
    }

    [Test]
    public async Task Calculate_CorpusArgument_NoLongerFiltersTheModel()
    {
        // Корпус больше не влияет на расчёт: обе «корпусные» выборки дают показатели по всей модели.
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1"),
            SnapshotFactory.Element("Стены", 2, corpus: "Корпус 1", elementId: 2),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 2", elementId: 3)
        });
        var calculator = new TepCalculator();

        TepReport first = calculator.Calculate(snapshot, new TepSettings(), corpus: "Корпус 1");
        TepReport second = calculator.Calculate(snapshot, new TepSettings(), corpus: "Корпус 2");

        await Assert.That(first.Corpus).IsNull();
        await Assert.That(second.Corpus).IsNull();
        await Assert.That(first.Find("floor-count-above")!.Result.Value).IsEqualTo(2d);
        await Assert.That(second.Find("floor-count-above")!.Result.Value).IsEqualTo(2d);
    }

    [Test]
    public async Task Calculate_CorpusArgument_UsesWholeModelFootprint()
    {
        var snapshot = SnapshotFactory.Create(
            levels: new[] { SnapshotFactory.Level(1, 0), SnapshotFactory.Level(2, 3) },
            elements: new[]
            {
                SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 8, 8), corpus: "Корпус 1"),
                SnapshotFactory.Element("Перекрытия", 1, TepElementKind.Floor, footprint: PolygonFactory.Rect(0, 0, 10, 10),
                    elementId: 2, corpus: "Корпус 2")
            });
        var calculator = new TepCalculator();

        TepReport first = calculator.Calculate(snapshot, new TepSettings(), corpus: "Корпус 1");
        TepReport second = calculator.Calculate(snapshot, new TepSettings(), corpus: "Корпус 2");

        // Плиты обеих «корпусных» групп лежат друг на друге: объединение — 10×10 = 100 м².
        await Assert.That(Math.Round(first.Find("area-above-ground")!.Result.Value!.Value, 2)).IsEqualTo(100d);
        await Assert.That(Math.Round(second.Find("area-above-ground")!.Result.Value!.Value, 2)).IsEqualTo(100d);
        await Assert.That(first.FloorContours.Count).IsGreaterThan(0);
        await Assert.That(second.FloorContours.Count).IsGreaterThan(0);
    }

    [Test]
    public async Task Calculate_WholeModel_IgnoresCorpora()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1"),
            SnapshotFactory.Element("Стены", 2, corpus: "Корпус 2", elementId: 2)
        });

        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings());

        await Assert.That(report.Corpus).IsNull();
        await Assert.That(report.Find("floor-count-above")!.Result.Value).IsEqualTo(2d);
    }

    [Test]
    public async Task ClipboardText_NoCorpusLine()
    {
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", 1, corpus: "Стилобат") });
        TepReport report = new TepCalculator().Calculate(snapshot, new TepSettings(), corpus: "Стилобат");

        string text = report.BuildClipboardText();
        await Assert.That(text).Contains("ТЭП");
        await Assert.That(text.Contains("Корпус:")).IsFalse();
    }

    [Test]
    public async Task Snapshot_Corpora_OrderedByElementCount()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 2", elementId: 1),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 2),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 3),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 4),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 2", elementId: 5),
            SnapshotFactory.Element("Стены", 1, elementId: 6)
        });

        // Самый представительный корпус — первым, почти пустая группа «Без корпуса» — последней.
        await Assert.That(snapshot.Corpora[0]).IsEqualTo("Корпус 1");
        await Assert.That(snapshot.Corpora[1]).IsEqualTo("Корпус 2");
        await Assert.That(snapshot.Corpora[2]).IsEqualTo(TepCorpus.UnknownName);
        await Assert.That(snapshot.CorpusElementCounts["Корпус 1"]).IsEqualTo(3);
        await Assert.That(snapshot.CorpusElementCounts["Корпус 2"]).IsEqualTo(2);
        await Assert.That(snapshot.CorpusElementCounts[TepCorpus.UnknownName]).IsEqualTo(1);
    }

    [Test]
    public async Task Snapshot_DefaultCorpus_PrefersNamedCorpusOverUnknown()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "Стилобат"),
            SnapshotFactory.Element("Стены", 1, elementId: 2),
            SnapshotFactory.Element("Стены", 1, elementId: 3),
            SnapshotFactory.Element("Стены", 1, elementId: 4)
        });

        // «Без корпуса» больше по числу элементов, но первый расчёт должен показывать реальный корпус.
        await Assert.That(snapshot.DefaultCorpus).IsEqualTo("Стилобат");
    }

    [Test]
    public async Task Snapshot_DefaultCorpus_IsMostRepresentativeNamedCorpus()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, corpus: "C"),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 2),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 3),
            SnapshotFactory.Element("Стены", 1, corpus: "Корпус 1", elementId: 4)
        });

        // Почти пустая группа из пары элементов связи не выбирается по умолчанию.
        await Assert.That(snapshot.DefaultCorpus).IsEqualTo("Корпус 1");
    }

    [Test]
    public async Task Snapshot_Corpora_HidesGroupsWithoutModelElements()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Стены", 1, TepElementKind.Wall, corpus: "Корпус 1"),
            SnapshotFactory.Element("Обобщенные модели", 1, corpus: "C", elementId: 2),
            SnapshotFactory.Element("Обобщенные модели", 1, corpus: "C", elementId: 3),
            SnapshotFactory.Element("Обобщенные модели", 1, corpus: "C", elementId: 4)
        });

        // Группа «C» встретилась только у «прочего» (например, у элементов связи): она не корпус.
        await Assert.That(snapshot.Corpora.Contains("C")).IsFalse();
        await Assert.That(snapshot.Corpora.Contains("Корпус 1")).IsTrue();
    }

    [Test]
    public async Task Snapshot_Corpora_KeepsAllGroups_WhenNoGroupHasModelElements()
    {
        var snapshot = SnapshotFactory.Create(elements: new[]
        {
            SnapshotFactory.Element("Обобщенные модели", 1, corpus: "Корпус 1"),
            SnapshotFactory.Element("Обобщенные модели", 1, corpus: "Корпус 2", elementId: 2)
        });

        await Assert.That(snapshot.Corpora.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Snapshot_DefaultCorpus_IsUnknown_WhenNoCorpusParameter()
    {
        var snapshot = SnapshotFactory.Create(elements: new[] { SnapshotFactory.Element("Стены", 1) });

        await Assert.That(snapshot.DefaultCorpus).IsEqualTo(TepCorpus.UnknownName);
        await Assert.That(snapshot.CorpusElementCounts[TepCorpus.UnknownName]).IsEqualTo(1);
    }
}
