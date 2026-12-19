using System;
using System.IO;
using System.Linq;
using BimContour.Revit.Ui.Docs;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the instruction docs catalog.
/// </summary>
public sealed class DocsCatalogTests
{
    [Test]
    public async Task Build_SortsByNumberAndStripsItFromName()
    {
        var root = NewTempRoot();
        try
        {
            Write(root, "03. Спецификации.md");
            Write(root, "01. Начало работы.md");
            Write(root, "10. Приложение.md");
            Write(root, "02. Параметры.md");

            var nodes = new DocsCatalog().Build(root);

            await Assert.That(nodes.Select(n => n.Name)).IsEquivalentTo(
                new[] { "Начало работы", "Параметры", "Спецификации", "Приложение" },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Build_NestsDocumentsUnderFoldersBeforeFiles()
    {
        var root = NewTempRoot();
        try
        {
            Write(root, "02. Настройки.md");
            Write(root, "01. Руководства/01. Быстрый старт.md");
            Write(root, "01. Руководства/02. Перенос эталонов.md");

            var nodes = new DocsCatalog().Build(root);

            await Assert.That(nodes.Select(n => n.Name)).IsEquivalentTo(
                new[] { "Руководства", "Настройки" },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
            await Assert.That(nodes[0].IsFolder).IsTrue();
            await Assert.That(nodes[0].Children.Select(n => n.Name)).IsEquivalentTo(
                new[] { "Быстрый старт", "Перенос эталонов" },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Build_IgnoresNonMarkdownFiles()
    {
        var root = NewTempRoot();
        try
        {
            Write(root, "01. Инструкция.md");
            Write(root, "notes.txt");
            Write(root, "image.png");

            var nodes = new DocsCatalog().Build(root);

            await Assert.That(nodes.Select(n => n.Name)).IsEquivalentTo(
                new[] { "Инструкция" },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task Build_ReturnsEmptyForMissingDirectory()
    {
        var missing = Path.Combine(Path.GetTempPath(), "modelinitializator-docs-missing-" + Guid.NewGuid().ToString("N"));

        var nodes = new DocsCatalog().Build(missing);

        await Assert.That(nodes.Count).IsEqualTo(0);
    }

    private static string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "modelinitializator-docs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Write(string root, string relativePath)
    {
        var fullPath = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, "# " + relativePath);
    }
}
