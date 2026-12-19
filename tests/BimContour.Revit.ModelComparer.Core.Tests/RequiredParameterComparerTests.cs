using BimContour.Revit.ModelComparer.Core.Comparison;
using BimContour.Revit.ModelComparer.Core.Parameters;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Comparing the required parameters of one code over the matched pairs: the values are compared
///     ordinal after trim, a missing value snapshot or parameter entry counts as empty, and the rows
///     keep the order of the pairs.
/// </summary>
public sealed class RequiredParameterComparerTests
{
    private readonly RequiredParameterComparer _comparer = new();

    [Test]
    public async Task Compare_ChangedAndUnchangedValues_ProduceOneRowPerPairInPairOrder()
    {
        var pairs = new[]
        {
            TestData.Pair(1, 11, "uid-a", "12.03", "12.03"),
            TestData.Pair(2, 12, "uid-b", "12.03", "12.03"),
            TestData.Pair(3, 13, "uid-c", "12.03", "12.03")
        };

        var report = _comparer.Compare(
            "12.03",
            new[] { "Demo_Номер корпуса" },
            pairs,
            new Dictionary<long, ElementParameterValues>
            {
                [1] = Values(1, ("Demo_Номер корпуса", "old")),
                [2] = Values(2, ("Demo_Номер корпуса", "same")),
                [3] = Values(3, ("Demo_Номер корпуса", "A"))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [11] = Values(11, ("Demo_Номер корпуса", "new")),
                [12] = Values(12, ("Demo_Номер корпуса", "same")),
                [13] = Values(13, ("Demo_Номер корпуса", "A"))
            });

        await Assert.That(string.Join(";", report.Rows.Select(row => row.Pair!.UniqueId)))
            .IsEqualTo("uid-a;uid-b;uid-c");
        await Assert.That(report.Rows[0].HasChanges).IsTrue();
        await Assert.That(report.Rows[0].ChangedCount).IsEqualTo(1);
        await Assert.That(report.Rows[1].HasChanges).IsFalse();
        await Assert.That(report.Rows[2].HasChanges).IsFalse();
        await Assert.That(report.RowsWithChanges).IsEqualTo(1);
    }

    [Test]
    public async Task Compare_Values_AreTrimmedAndComparedOrdinal()
    {
        var pair = TestData.Pair(1, 11, "uid-a", "12.03", "12.03");

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1", "P2", "P3" },
            new[] { pair },
            new Dictionary<long, ElementParameterValues>
            {
                [1] = Values(1, ("P1", " value "), ("P2", "abc"), ("P3", "   "))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [11] = Values(11, ("P1", "value"), ("P2", "ABC"))
            });

        var values = report.Rows[0].Values;
        await Assert.That(values[0].IsChanged).IsFalse();
        await Assert.That(values[0].OriginalValue).IsEqualTo("value");

        // The value comparison is ordinal: the case matters.
        await Assert.That(values[1].IsChanged).IsTrue();

        // A whitespace value is empty, and so is a missing parameter.
        await Assert.That(values[2].OriginalValue).IsEqualTo(string.Empty);
        await Assert.That(values[2].ModifiedValue).IsEqualTo(string.Empty);
        await Assert.That(values[2].IsChanged).IsFalse();
    }

    [Test]
    public async Task Compare_MissingElementAndMissingParameter_AreEmptyValues()
    {
        var pair = TestData.Pair(7, 77, "uid-a", "12.03", "12.03");

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1", "P2" },
            new[] { pair },
            new Dictionary<long, ElementParameterValues>
            {
                [7] = Values(7, ("P2", "old"))
            },
            new Dictionary<long, ElementParameterValues>());

        var row = report.Rows[0];
        await Assert.That(row.Values[0].OriginalValue).IsEqualTo(string.Empty);
        await Assert.That(row.Values[0].ModifiedValue).IsEqualTo(string.Empty);
        await Assert.That(row.Values[0].IsChanged).IsFalse();
        await Assert.That(row.Values[1].OriginalValue).IsEqualTo("old");
        await Assert.That(row.Values[1].ModifiedValue).IsEqualTo(string.Empty);
        await Assert.That(row.Values[1].IsChanged).IsTrue();
    }

    [Test]
    public async Task Compare_ReadsTheValuesFromTheSideOfThePair()
    {
        var pair = TestData.Pair(7, 77, "uid-a", "12.03", "12.03");

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1" },
            new[] { pair },
            new Dictionary<long, ElementParameterValues>
            {
                [7] = Values(7, ("P1", "old")),
                [77] = Values(77, ("P1", "wrong side"))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [7] = Values(7, ("P1", "wrong side")),
                [77] = Values(77, ("P1", "new"))
            });

        await Assert.That(report.Rows[0].Values[0].OriginalValue).IsEqualTo("old");
        await Assert.That(report.Rows[0].Values[0].ModifiedValue).IsEqualTo("new");
    }

    [Test]
    public async Task Compare_ValuesFollowTheParameterNamesOrder()
    {
        var pair = TestData.Pair(1, 11, "uid-a", "12.03", "12.03");

        var report = _comparer.Compare(
            "12.03",
            new[] { "Второй", "Первый" },
            new[] { pair },
            new Dictionary<long, ElementParameterValues>
            {
                [1] = Values(1, ("Первый", "1-old"), ("Второй", "2-old"))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [11] = Values(11, ("Первый", "1-new"), ("Второй", "2-new"))
            });

        var values = report.Rows[0].Values;
        await Assert.That(string.Join(";", values.Select(value => value.ParameterName)))
            .IsEqualTo("Второй;Первый");
        await Assert.That(string.Join(";", values.Select(value => value.OriginalValue)))
            .IsEqualTo("2-old;1-old");
        await Assert.That(string.Join(";", values.Select(value => value.ModifiedValue)))
            .IsEqualTo("2-new;1-new");
    }

    [Test]
    public async Task Compare_RowsWithChanges_CountsOnlyChangedRows()
    {
        var pairs = new[]
        {
            TestData.Pair(1, 11, "uid-a"),
            TestData.Pair(2, 12, "uid-b"),
            TestData.Pair(3, 13, "uid-c")
        };

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1" },
            pairs,
            new Dictionary<long, ElementParameterValues>
            {
                [1] = Values(1, ("P1", "same")),
                [2] = Values(2, ("P1", "old")),
                [3] = Values(3, ("P1", "same"))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [11] = Values(11, ("P1", "same")),
                [12] = Values(12, ("P1", "new")),
                [13] = Values(13, ("P1", "same"))
            });

        await Assert.That(report.Rows.Count).IsEqualTo(3);
        await Assert.That(report.RowsWithChanges).IsEqualTo(1);
        await Assert.That(report.Rows[1].ChangedCount).IsEqualTo(1);
    }

    [Test]
    public async Task Compare_EmptyInputs_ProducesAnEmptyReport()
    {
        var report = _comparer.Compare(
            "12.03",
            Array.Empty<string>(),
            Array.Empty<MatchedElementPair>(),
            new Dictionary<long, ElementParameterValues>(),
            new Dictionary<long, ElementParameterValues>());

        await Assert.That(report.Code).IsEqualTo("12.03");
        await Assert.That(report.ParameterNames).IsEmpty();
        await Assert.That(report.Rows).IsEmpty();
        await Assert.That(report.RowsWithChanges).IsEqualTo(0);
    }

    [Test]
    public async Task Compare_WithoutParameters_ProducesUnchangedRows()
    {
        var pairs = new[] { TestData.Pair(1, 11, "uid-a"), TestData.Pair(2, 12, "uid-b") };

        var report = _comparer.Compare(
            "12.03",
            Array.Empty<string>(),
            pairs,
            new Dictionary<long, ElementParameterValues>(),
            new Dictionary<long, ElementParameterValues>());

        await Assert.That(report.Rows.Count).IsEqualTo(2);
        await Assert.That(report.Rows.All(row => row.Values.Count == 0)).IsTrue();
        await Assert.That(report.Rows.All(row => !row.HasChanges)).IsTrue();
        await Assert.That(report.RowsWithChanges).IsEqualTo(0);
    }

    [Test]
    public async Task Compare_CopiesTheCodeAndTheParameterNamesToTheReport()
    {
        var parameterNames = new[] { "P1", "P2" };
        var pair = TestData.Pair(1, 11, "uid-a", "12.03", "12.03");

        var report = _comparer.Compare(
            "12.03",
            parameterNames,
            new[] { pair },
            new Dictionary<long, ElementParameterValues> { [1] = Values(1) },
            new Dictionary<long, ElementParameterValues> { [11] = Values(11) });

        await Assert.That(report.Code).IsEqualTo("12.03");
        await Assert.That(string.Join(";", report.ParameterNames)).IsEqualTo("P1;P2");
        await Assert.That(report.Rows[0].Pair).IsSameReferenceAs(pair);
    }

    [Test]
    public async Task Compare_NullCode_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                null!,
                Array.Empty<string>(),
                Array.Empty<MatchedElementPair>(),
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullParameterNames_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                null!,
                Array.Empty<MatchedElementPair>(),
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullPairs_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                Array.Empty<string>(),
                null!,
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullOriginalValues_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                Array.Empty<string>(),
                Array.Empty<MatchedElementPair>(),
                null!,
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullModifiedValues_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                Array.Empty<string>(),
                Array.Empty<MatchedElementPair>(),
                new Dictionary<long, ElementParameterValues>(),
                null!))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullPairInTheList_ThrowsArgumentException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                new[] { "P1" },
                new MatchedElementPair[] { null! },
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Compare_OneSidedRows_FollowThePairsAndReadTheirExistingModel()
    {
        var pair = TestData.Pair(1, 11, "uid-pair", "12.03", "12.03");
        var removed = new ComparisonRow(
            ComparisonRowKind.OnlyInOriginal,
            TestData.Snapshot(2, "uid-removed"),
            null);
        var added = new ComparisonRow(
            ComparisonRowKind.OnlyInModified,
            null,
            TestData.Snapshot(22, "uid-added"));

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1" },
            new[] { pair },
            new[] { removed, added },
            new Dictionary<long, ElementParameterValues>
            {
                [1] = Values(1, ("P1", "pair-old")),
                [2] = Values(2, ("P1", "removed"))
            },
            new Dictionary<long, ElementParameterValues>
            {
                [11] = Values(11, ("P1", "pair-new")),
                [22] = Values(22, ("P1", "added"))
            });

        await Assert.That(report.Rows.Count).IsEqualTo(3);
        await Assert.That(report.Rows[0].IsMatchedPair).IsTrue();
        await Assert.That(report.Rows[0].Values[0].OriginalValue).IsEqualTo("pair-old");
        await Assert.That(report.Rows[0].Values[0].ModifiedValue).IsEqualTo("pair-new");

        await Assert.That(report.Rows[1].IsOnlyInOriginal).IsTrue();
        await Assert.That(report.Rows[1].IsMatchedPair).IsFalse();
        await Assert.That(report.Rows[1].Pair).IsNull();
        await Assert.That(report.Rows[1].DisplayElement.UniqueId).IsEqualTo("uid-removed");
        await Assert.That(report.Rows[1].OriginalElementId).IsEqualTo(2);
        await Assert.That(report.Rows[1].ModifiedElementId).IsEqualTo(0);
        await Assert.That(report.Rows[1].Values[0].OriginalValue).IsEqualTo("removed");
        await Assert.That(report.Rows[1].Values[0].ModifiedValue).IsEqualTo("removed");
        await Assert.That(report.Rows[1].HasChanges).IsFalse();

        await Assert.That(report.Rows[2].IsOnlyInModified).IsTrue();
        await Assert.That(report.Rows[2].DisplayElement.UniqueId).IsEqualTo("uid-added");
        await Assert.That(report.Rows[2].OriginalElementId).IsEqualTo(0);
        await Assert.That(report.Rows[2].ModifiedElementId).IsEqualTo(22);
        await Assert.That(report.Rows[2].Values[0].OriginalValue).IsEqualTo("added");
        await Assert.That(report.Rows[2].Values[0].ModifiedValue).IsEqualTo("added");

        await Assert.That(report.OnlyInOriginalCount).IsEqualTo(1);
        await Assert.That(report.OnlyInModifiedCount).IsEqualTo(1);
        await Assert.That(report.RowsWithChanges).IsEqualTo(1);
    }

    [Test]
    public async Task Compare_OneSidedRowsWithMissingValues_AreEmptyValues()
    {
        var removed = new ComparisonRow(
            ComparisonRowKind.OnlyInOriginal,
            TestData.Snapshot(2, "uid-removed"),
            null);

        var report = _comparer.Compare(
            "12.03",
            new[] { "P1" },
            Array.Empty<MatchedElementPair>(),
            new[] { removed },
            new Dictionary<long, ElementParameterValues>(),
            new Dictionary<long, ElementParameterValues>());

        await Assert.That(report.Rows.Count).IsEqualTo(1);
        await Assert.That(report.Rows[0].Values[0].OriginalValue).IsEqualTo(string.Empty);
        await Assert.That(report.Rows[0].Values[0].IsChanged).IsFalse();
        await Assert.That(report.RowsWithChanges).IsEqualTo(0);
    }

    [Test]
    public async Task Compare_NullOneSidedRows_ThrowsArgumentNullException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                Array.Empty<string>(),
                Array.Empty<MatchedElementPair>(),
                null!,
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task Compare_NullRowInOneSidedList_ThrowsArgumentException()
    {
        await Assert.That(() => _comparer.Compare(
                "12.03",
                new[] { "P1" },
                Array.Empty<MatchedElementPair>(),
                new ComparisonRow[] { null! },
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task Compare_PairedRowInOneSidedList_ThrowsArgumentException()
    {
        var paired = new ComparisonRow(
            ComparisonRowKind.CodeChanged,
            TestData.Snapshot(1, "uid-pair", "12.03"),
            TestData.Snapshot(11, "uid-pair", "12.04"));

        await Assert.That(() => _comparer.Compare(
                "12.03",
                new[] { "P1" },
                Array.Empty<MatchedElementPair>(),
                new[] { paired },
                new Dictionary<long, ElementParameterValues>(),
                new Dictionary<long, ElementParameterValues>()))
            .Throws<ArgumentException>();
    }

    private static ElementParameterValues Values(long elementId, params (string Name, string Value)[] values) =>
        new(elementId, values.ToDictionary(item => item.Name, item => item.Value));
}
