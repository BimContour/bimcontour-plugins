using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class AiResultCacheTests
{
    private static readonly ElementDescriptor Descriptor = new(
        42, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200",
        typeElementId: 100);

    private static ElementDescriptor WithGeometry(
        string? roomNames = null,
        string? elevationAboveLevel = null,
        string? neighbours = null)
    {
        return new ElementDescriptor(
            42, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200",
            typeElementId: 100,
            roomNames: roomNames,
            elevationAboveLevel: elevationAboveLevel,
            neighbours: neighbours);
    }

    [Test]
    public async Task SameDescriptorAndContext_ProducesSameKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");

        await Assert.That(first).IsEqualTo(second);
    }

    [Test]
    public async Task DifferentContext_ProducesDifferentKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(Descriptor, "context-v2", "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentModel_ProducesDifferentKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(Descriptor, "context-v1", "gpt-4o");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentDescriptorField_ProducesDifferentKey()
    {
        var cache = new AiResultCache();
        var other = new ElementDescriptor(
            42, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 300",
            typeElementId: 100);

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(other, "context-v1", "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentTypeElementId_ProducesDifferentKey()
    {
        var cache = new AiResultCache();
        var other = new ElementDescriptor(
            42, "type-1", "OST_Walls", "Стены", "Базовая стена", "Стена 200",
            typeElementId: 101);

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(other, "context-v1", "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentRoomNames_ProduceDifferentKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(WithGeometry(roomNames: "Кухня"), "context-v1", "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentElevationAboveLevel_ProduceDifferentKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(
            WithGeometry(elevationAboveLevel: "+1.20 м над отметкой уровня"),
            "context-v1",
            "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task DifferentNeighbours_ProduceDifferentKey()
    {
        var cache = new AiResultCache();

        var first = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        var second = cache.BuildKey(WithGeometry(neighbours: "Стены, Двери"), "context-v1", "deepseek-flash");

        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task SameGeometryFields_ProduceSameKey()
    {
        var cache = new AiResultCache();
        var first = WithGeometry("Кухня / Коридор", "+1.20 м над отметкой уровня", "Стены, Двери");
        var second = WithGeometry("Кухня / Коридор", "+1.20 м над отметкой уровня", "Стены, Двери");

        var firstKey = cache.BuildKey(first, "context-v1", "deepseek-flash");
        var secondKey = cache.BuildKey(second, "context-v1", "deepseek-flash");

        await Assert.That(firstKey).IsEqualTo(secondKey);
    }

    [Test]
    public async Task StoreThenTryGet_ReturnsCode()
    {
        var cache = new AiResultCache();
        var key = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");

        cache.Store(key, "21.02.01");

        await Assert.That(cache.TryGet(key, out var code)).IsTrue();
        await Assert.That(code).IsEqualTo("21.02.01");
        await Assert.That(cache.Count).IsEqualTo(1);
    }

    [Test]
    public async Task UnknownKey_Misses()
    {
        var cache = new AiResultCache();

        await Assert.That(cache.TryGet("missing", out var code)).IsFalse();
        await Assert.That(code).IsEqualTo(string.Empty);
    }

    [Test]
    public async Task Store_OverCapacity_ClearsTheCache()
    {
        var cache = new AiResultCache();

        for (var index = 0; index < AiResultCache.MaxEntries; index++)
            cache.Store("key-" + index, "code");

        await Assert.That(cache.Count).IsEqualTo(AiResultCache.MaxEntries);

        cache.Store("overflow", "21.02.01");

        // The cap drops the whole cache instead of evicting single entries; the new entry remains.
        await Assert.That(cache.Count).IsEqualTo(1);
        await Assert.That(cache.TryGet("overflow", out var code)).IsTrue();
        await Assert.That(code).IsEqualTo("21.02.01");
    }

    [Test]
    public async Task Clear_DropsEveryEntry()
    {
        var cache = new AiResultCache();
        var key = cache.BuildKey(Descriptor, "context-v1", "deepseek-flash");
        cache.Store(key, "21.02.01");

        cache.Clear();

        await Assert.That(cache.Count).IsEqualTo(0);
        await Assert.That(cache.TryGet(key, out _)).IsFalse();
    }
}
