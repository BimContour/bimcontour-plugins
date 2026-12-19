using System;
using System.IO;
using BimContour.Revit.Ui.Docs;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the HTML docs site generator.
/// </summary>
public sealed class DocsSiteGeneratorTests
{
    [Test]
    public async Task Generate_WritesOnePagePerDocumentAndLinksThemInTheSidebar()
    {
        var root = NewTempRoot();
        var output = NewTempRoot();
        try
        {
            Write(root, "01. Начало работы.md", "## Начало работы\n\nТекст.");
            Write(root, "02. Параметры.md", "## Параметры\n\n| Колонка | Значение |\n|---|---|\n| Имя | Название |");

            var entry = new DocsSiteGenerator().Generate("Библиотека шаблонов", root, output);

            await Assert.That(entry).IsEqualTo(Path.Combine(output, "page-1.html"));
            var firstPage = File.ReadAllText(Path.Combine(output, "page-1.html"));
            var secondPage = File.ReadAllText(Path.Combine(output, "page-2.html"));

            await Assert.That(firstPage).Contains("<h2");
            await Assert.That(firstPage).Contains("Начало работы");
            await Assert.That(secondPage).Contains("<table>");
            await Assert.That(firstPage).Contains("href=\"page-2.html\"");
            await Assert.That(secondPage).Contains("class=\"active\"");
            await Assert.That(firstPage).Contains("Библиотека шаблонов");
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(output, true);
        }
    }

    [Test]
    public async Task Generate_NestsFoldersInTheSidebar()
    {
        var root = NewTempRoot();
        var output = NewTempRoot();
        try
        {
            Write(root, "01. Руководства/01. Быстрый старт.md", "# Старт");
            Write(root, "02. Настройки.md", "# Настройки");

            var entry = new DocsSiteGenerator().Generate("Плагин", root, output);

            var firstPage = File.ReadAllText(entry);

            await Assert.That(firstPage).Contains("class=\"group\"");
            await Assert.That(firstPage).Contains("Руководства");
            await Assert.That(firstPage).Contains("href=\"page-2.html\"");
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(output, true);
        }
    }

    [Test]
    public async Task Generate_WritesNotFoundPageForAnEmptyTree()
    {
        var root = NewTempRoot();
        var output = NewTempRoot();
        try
        {
            var entry = new DocsSiteGenerator().Generate("Плагин", root, output);

            var page = File.ReadAllText(entry);

            await Assert.That(page).Contains("Документация не найдена");
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(output, true);
        }
    }

    [Test]
    public async Task Generate_EscapesDocumentNamesInTheSidebar()
    {
        var root = NewTempRoot();
        var output = NewTempRoot();
        try
        {
            Write(root, "01. A&B.md", "# Содержимое");

            var entry = new DocsSiteGenerator().Generate("Плагин", root, output);

            var page = File.ReadAllText(entry);

            await Assert.That(page).Contains("A&amp;B");
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(output, true);
        }
    }

    [Test]
    public async Task Generate_RemovesStalePagesWhenTheTreeShrinks()
    {
        var root = NewTempRoot();
        var output = NewTempRoot();
        try
        {
            Write(root, "01. Первая.md", "# Первая");
            Write(root, "02. Вторая.md", "# Вторая");
            new DocsSiteGenerator().Generate("Плагин", root, output);

            File.Delete(Path.Combine(root, "02. Вторая.md"));
            new DocsSiteGenerator().Generate("Плагин", root, output);

            await Assert.That(File.Exists(Path.Combine(output, "page-1.html"))).IsTrue();
            await Assert.That(File.Exists(Path.Combine(output, "page-2.html"))).IsFalse();
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(output, true);
        }
    }

    private static string NewTempRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "modelinitializator-docs-site", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Write(string root, string relativePath, string content)
    {
        var fullPath = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }
}
