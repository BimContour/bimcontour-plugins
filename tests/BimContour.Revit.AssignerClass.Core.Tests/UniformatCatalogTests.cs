using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Uniformat;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class UniformatCatalogTests
{
    private static readonly UniformatCatalog Catalog = UniformatCatalog.Load();

    [Test]
    public async Task Load_ReturnsNonEmptyEntries()
    {
        await Assert.That(Catalog.Entries.Count).IsGreaterThan(100);
    }

    [Test]
    public async Task Entries_HaveNoDuplicateCodes()
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in Catalog.Entries)
            await Assert.That(codes.Add(entry.Code)).IsTrue();
    }

    [Test]
    public async Task Entries_AreSortedByCode()
    {
        for (var index = 1; index < Catalog.Entries.Count; index++)
        {
            var previous = Catalog.Entries[index - 1].Code;
            var current = Catalog.Entries[index].Code;

            await Assert.That(string.CompareOrdinal(previous, current) <= 0).IsTrue();
        }
    }

    [Test]
    public async Task TryGetTitle_ReturnsTitlesForMajorGroupAndNestedCodes()
    {
        await Assert.That(Catalog.TryGetTitle("B")).IsEqualTo("Shell");
        await Assert.That(Catalog.TryGetTitle("B20")).IsEqualTo("Exterior Enclosure");
        await Assert.That(Catalog.TryGetTitle("B2010")).IsEqualTo("Exterior Walls");
    }

    [Test]
    public async Task TryGetTitle_UnknownCode_ReturnsNull()
    {
        await Assert.That(Catalog.TryGetTitle("XYZ")).IsNull();
    }

    [Test]
    public async Task BuildTree_HasRootsForEveryMajorGroup()
    {
        var tree = Catalog.BuildTree();

        await Assert.That(tree.Roots.Count).IsEqualTo(7);

        var expected = new[] { "A", "B", "C", "D", "E", "F", "G" };

        for (var index = 0; index < expected.Length; index++)
            await Assert.That(tree.Roots[index].Code).IsEqualTo(expected[index]);
    }

    [Test]
    public async Task BuildTree_NestsCodesByPrefix()
    {
        var tree = Catalog.BuildTree();
        var shell = tree.Roots.Single(root => root.Code == "B");
        var enclosure = shell.Children.Single(child => child.Code == "B20");

        await Assert.That(enclosure.Title).IsEqualTo("Exterior Enclosure");
        await Assert.That(enclosure.HasOwnValue).IsTrue();
        await Assert.That(enclosure.Children.Any(child => child.Code == "B2010")).IsTrue();
    }

    [Test]
    public async Task BuildTree_EveryCatalogCode_IsMarkedAsOwnValue()
    {
        var tree = Catalog.BuildTree();

        foreach (var entry in Catalog.Entries)
        {
            var node = FindNode(tree.Roots, entry.Code);
            await Assert.That(node).IsNotNull();
            await Assert.That(node!.HasOwnValue).IsTrue();
        }
    }

    private static CodeNode? FindNode(IReadOnlyList<CodeNode> nodes, string code)
    {
        foreach (var node in nodes)
        {
            if (node.Code == code) return node;

            var found = FindNode(node.Children, code);
            if (found is not null) return found;
        }

        return null;
    }
}
