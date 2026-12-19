using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;

namespace BimContour.Revit.AssignerClass.Core.Tests;

/// <summary>
///     The overwrite confirmation of the «Коды»/«Позиции» tabs asks the store whether a set exists.
///     The lookup must use the same sanitized path as saving, so a raw name and its encoded form are
///     the same set.
/// </summary>
public sealed class LibraryStoreExistsTests
{
    private string _root = null!;

    [Before(Test)]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "assigner-tests-" + Guid.NewGuid().ToString("N"));
    }

    [After(Test)]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task CodeStore_Exists_AcceptsRawAndSanitizedName()
    {
        var store = new CodeLibraryStore(_root);
        store.Save("a/b", [new CodeEntry("21.01")]);

        await Assert.That(store.Exists("a/b")).IsTrue();
        await Assert.That(store.Exists("a%2Fb")).IsTrue();
        await Assert.That(store.Exists("a_b")).IsFalse();
        await Assert.That(store.Exists("missing")).IsFalse();
    }

    [Test]
    public async Task PositionsStore_Exists_AcceptsRawAndSanitizedName()
    {
        var store = new PositionsLibraryStore(_root);
        store.Save("a/b", [new ClassifierPosition("21.01", null)]);

        await Assert.That(store.Exists("a/b")).IsTrue();
        await Assert.That(store.Exists("a%2Fb")).IsTrue();
        await Assert.That(store.Exists("a_b")).IsFalse();
    }
}
