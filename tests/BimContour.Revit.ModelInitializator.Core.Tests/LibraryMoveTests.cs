using BimContour.Revit.ModelInitializator.Core.Library;

namespace BimContour.Revit.ModelInitializator.Core.Tests;

/// <summary>
///     Provides unit tests for the rules of moving references and folders inside the library.
/// </summary>
public sealed class LibraryMoveTests
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "LibraryRoot");

    [Test]
    public async Task File_SameKindFolder_CanMove()
    {
        var file = Path.Combine(_root, LibraryLayout.ViewsDirectory, "План.rvt");
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");

        await Assert.That(LibraryMove.CanMoveFile(file, target, _root)).IsTrue();
    }

    [Test]
    public async Task File_DifferentKindFolder_CannotMove()
    {
        var file = Path.Combine(_root, LibraryLayout.ViewsDirectory, "План.rvt");
        var target = Path.Combine(_root, LibraryLayout.ViewTemplatesDirectory, "Шаблоны");

        await Assert.That(LibraryMove.CanMoveFile(file, target, _root)).IsFalse();
    }

    [Test]
    public async Task File_SameFolder_CannotMove()
    {
        var file = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы", "План.rvt");
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");

        await Assert.That(LibraryMove.CanMoveFile(file, target, _root)).IsFalse();
    }

    [Test]
    public async Task Folder_IntoOwnSubtree_CannotMove()
    {
        var source = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");
        var target = Path.Combine(source, "Этажи");

        await Assert.That(LibraryMove.CanMoveFolder(source, target, _root)).IsFalse();
        await Assert.That(LibraryMove.CanMoveFolder(source, source, _root)).IsFalse();
    }

    [Test]
    public async Task Folder_DifferentKind_CannotMove()
    {
        var source = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");
        var target = Path.Combine(_root, LibraryLayout.SchedulesDirectory, "Ведомости");

        await Assert.That(LibraryMove.CanMoveFolder(source, target, _root)).IsFalse();
    }

    [Test]
    public async Task Folder_CurrentParent_IsNoOp()
    {
        var source = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory);

        await Assert.That(LibraryMove.CanMoveFolder(source, target, _root)).IsFalse();
    }

    [Test]
    public async Task Folder_SiblingTarget_CanMove()
    {
        var source = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Разрезы");

        await Assert.That(LibraryMove.CanMoveFolder(source, target, _root)).IsTrue();
    }

    [Test]
    public async Task Folder_RootOfSameKind_CannotMove()
    {
        var source = Path.Combine(_root, LibraryLayout.ViewsDirectory);
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");

        await Assert.That(LibraryMove.CanMoveFolder(source, target, _root)).IsFalse();
    }

    [Test]
    public async Task Paths_OutsideLibrary_AreRejected()
    {
        var file = Path.Combine(Path.GetTempPath(), "Other", LibraryLayout.ViewsDirectory, "План.rvt");
        var target = Path.Combine(_root, LibraryLayout.ViewsDirectory, "Планы");

        await Assert.That(LibraryMove.CanMoveFile(file, target, _root)).IsFalse();
    }
}
