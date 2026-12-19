using BimContour.Revit.AssignerClass.Core.Definitions;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Core.Tree;

namespace BimContour.Revit.AssignerClass.Core.Tests;

public sealed class RevitClassifierStoreTests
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
    public async Task Save_WritesTheClassificationFileIntoItsOwnFolder()
    {
        var store = new RevitClassifierStore(_root);
        var tree = CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы")]);

        var path = store.Save("Demo классификатор", tree);

        await Assert.That(path).IsEqualTo(Path.Combine(_root, "Классификаторы", "Demo классификатор.txt"));
        await Assert.That(File.Exists(path)).IsTrue();

        var text = File.ReadAllText(path);
        await Assert.That(text.StartsWith("999\t", StringComparison.Ordinal)).IsTrue();
        await Assert.That(text).Contains("21.02.01\tЛестницы\t3\t");
    }

    [Test]
    public async Task Save_OverwritesTheSameFileSoTheProjectKeepsItsPath()
    {
        var store = new RevitClassifierStore(_root);

        var first = store.Save("Classifier", CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Старое")]));
        var second = store.Save("Classifier", CodeTreeBuilder.Build([new CodeEntry("21.02.02", "Новое")]));

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(Directory.GetFiles(store.DirectoryPath, "*.txt").Length).IsEqualTo(1);

        var text = File.ReadAllText(second);
        await Assert.That(text).Contains("21.02.02\tНовое\t3\t");
        await Assert.That(text).DoesNotContain("Старое");
    }

    [Test]
    public async Task Save_WritesTheFileAsUtf16SoRevitReadsCyrillic()
    {
        var store = new RevitClassifierStore(_root);

        var path = store.Save("Classifier", CodeTreeBuilder.Build([new CodeEntry("21.02.01", "Лестницы")]));

        var bytes = File.ReadAllBytes(path);
        await Assert.That(bytes[0]).IsEqualTo((byte)0xFF);
        await Assert.That(bytes[1]).IsEqualTo((byte)0xFE);

        // A reader that honours the byte-order mark decodes the titles back; Revit fails to and
        // needs this encoding to show «Лестницы» instead of mojibake.
        var text = File.ReadAllText(path);
        await Assert.That(text).Contains("21.02.01\tЛестницы\t3\t");
    }

    [Test]
    public async Task PathFor_EncodesInvalidNameCharacters()
    {
        var store = new RevitClassifierStore(_root);

        var path = store.PathFor("Demo/классификатор");

        await Assert.That(Path.GetFileName(path)).IsEqualTo("Demo%2Fклассификатор.txt");
    }
}
