using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the legacy library folder migration.
/// </summary>
public sealed class LibraryLayoutMigratorTests
{
    private string _root = null!;

    [Before(Test)]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "ModelInitializator.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [After(Test)]
    public void DeleteRoot()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task Migrate_LegacyOnly_MovesDirectory()
    {
        WriteFile(Path.Combine(_root, "schedules", "Ведомость.rvt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "schedules"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_NoRoot_DoesNothing()
    {
        var fromNull = LibraryLayoutMigrator.Migrate(null!);
        var fromWhitespace = LibraryLayoutMigrator.Migrate(" ");

        await Assert.That(fromNull.Count).IsEqualTo(0);
        await Assert.That(fromWhitespace.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Migrate_NoLegacy_DoesNothing()
    {
        WriteFile(Path.Combine(_root, "Что-то", "файл.txt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "Спецификации"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(_root, "Виды"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(_root, "Шаблоны"))).IsFalse();
    }

    [Test]
    public async Task Migrate_CurrentOnly_DoesNothing()
    {
        WriteFile(Path.Combine(_root, "Виды", "План.rvt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "views"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "План.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_BothPresent_NameCollisionGetsSuffix()
    {
        WriteFile(Path.Combine(_root, "schedules", "Ведомость.rvt"), "legacy");
        WriteFile(Path.Combine(_root, "Спецификации", "Ведомость.rvt"), "current");

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "schedules"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость (2).rvt"))).IsTrue();
        await Assert.That(File.ReadAllText(Path.Combine(_root, "Спецификации", "Ведомость.rvt")))
            .IsEqualTo("current");
        await Assert.That(File.ReadAllText(Path.Combine(_root, "Спецификации", "Ведомость (2).rvt")))
            .IsEqualTo("legacy");
    }

    [Test]
    public async Task Migrate_NestedFolders_MergeRecursively()
    {
        WriteFile(Path.Combine(_root, "views", "Планы", "План.rvt"));
        WriteFile(Path.Combine(_root, "views", "Планы", "План2.rvt"));
        WriteFile(Path.Combine(_root, "Виды", "Планы", "Другой.rvt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "views"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "Планы", "Другой.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "Планы", "План.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "Планы", "План2.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_EmptyLegacy_IsDeleted()
    {
        WriteFile(Path.Combine(_root, "Спецификации", "Ведомость.rvt"));
        Directory.CreateDirectory(Path.Combine(_root, "schedules"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "schedules"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_AllThreePairs_AreMigrated()
    {
        WriteFile(Path.Combine(_root, "schedules", "Ведомость.rvt"));
        WriteFile(Path.Combine(_root, "views", "План.rvt"));
        WriteFile(Path.Combine(_root, "viewTemplates", "Шаблон.rvt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "schedules"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(_root, "views"))).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(_root, "viewTemplates"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "План.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Шаблоны", "Шаблон.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_OneFailedPair_DoesNotStopOthers()
    {
        WriteFile(Path.Combine(_root, "schedules"));
        WriteFile(Path.Combine(_root, "views", "План.rvt"));

        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(1);
        await Assert.That(File.Exists(Path.Combine(_root, "schedules"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(_root, "views"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Виды", "План.rvt"))).IsTrue();
    }

    [Test]
    public async Task Migrate_SecondRun_IsIdempotent()
    {
        WriteFile(Path.Combine(_root, "schedules", "Ведомость.rvt"));

        LibraryLayoutMigrator.Migrate(_root);
        var errors = LibraryLayoutMigrator.Migrate(_root);

        await Assert.That(errors.Count).IsEqualTo(0);
        await Assert.That(Directory.Exists(Path.Combine(_root, "schedules"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость.rvt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(_root, "Спецификации", "Ведомость (2).rvt"))).IsFalse();
    }

    private static void WriteFile(string path, string content = "content")
    {
        var directory = Path.GetDirectoryName(path);
        if (directory is not null) Directory.CreateDirectory(directory);
        File.WriteAllText(path, content);
    }
}
