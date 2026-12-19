using BimContour.Revit.SmartContour.Core.Dimensions;

namespace BimContour.Revit.SmartContour.Core.Tests;

/// <summary>The dimension result texts and row formatting.</summary>
public sealed class DimensionChainResultTests
{
    [Test]
    public async Task Summary_ContainsTheRunCounters()
    {
        var summary = DimensionChainText.Summary(chainCount: 3, createdCount: 2, skippedCount: 1, tickCount: 10);

        await Assert.That(summary.Contains("цепочек 3", StringComparison.Ordinal)).IsTrue();
        await Assert.That(summary.Contains("создано 2", StringComparison.Ordinal)).IsTrue();
        await Assert.That(summary.Contains("пропущено 1", StringComparison.Ordinal)).IsTrue();
        await Assert.That(summary.Contains("тиков 10", StringComparison.Ordinal)).IsTrue();
    }

    [Test]
    public async Task StatusAndDimensionId_UseDashForSkippedChain()
    {
        await Assert.That(DimensionChainText.StatusLabel(true)).IsEqualTo("Создан");
        await Assert.That(DimensionChainText.StatusLabel(false)).IsEqualTo("Пропущен");
        await Assert.That(DimensionChainText.DimensionId(42)).IsEqualTo("42");
        await Assert.That(DimensionChainText.DimensionId(null)).IsEqualTo("—");
    }

    [Test]
    public async Task Row_FormatsLengthInMillimetres()
    {
        var row = new DimensionChainRow(
            1,
            sideCount: 2,
            tickCount: 3,
            lineLengthMillimeters: 1234.5,
            highestPointText: "1000; 2000",
            statusLabel: "Создан",
            dimensionIdText: "42",
            note: string.Empty);

        await Assert.That(row.LengthText).IsEqualTo("1234.5");
        await Assert.That(row.StatusLabel).IsEqualTo("Создан");
    }
}
