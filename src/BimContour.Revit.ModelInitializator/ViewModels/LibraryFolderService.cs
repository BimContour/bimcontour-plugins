using System;
using System.IO;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.ModelInitializator.Services;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     The folder commands of a reference-library tab: create, rename, delete and move references
///     between folders. Create makes a uniquely named folder without a prompt; the other commands
///     prompt the user. Rename, delete and move update the library and notify subscribers.
/// </summary>
internal sealed class LibraryFolderService
{
    private readonly NativeTemplateStore _native;
    private readonly NotificationService _notify;
    private readonly LibraryEvents _libraryEvents;
    private readonly InputPromptService _input;

    public LibraryFolderService(
        NativeTemplateStore native,
        NotificationService notify,
        LibraryEvents libraryEvents,
        InputPromptService input)
    {
        _native = native;
        _notify = notify;
        _libraryEvents = libraryEvents;
        _input = input;
    }

    public string? CreateFolder(LibraryNodeViewModel? folder)
    {
        if (folder is not { IsFolder: true } || folder.FolderPath is not { Length: > 0 } folderPath) return null;

        try
        {
            return _native.CreateFolder(folderPath, "Новая папка");
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось создать папку «Новая папка»: {exception.Message}");
            return null;
        }
    }

    public void RenameFolder(LibraryNodeViewModel? folder)
    {
        if (folder is null || folder.IsRoot) return;
        if (folder is not { IsFolder: true } || folder.FolderPath is not { Length: > 0 } folderPath) return;

        var name = _input.Prompt("Переименовать папку", "Новое имя:", folder.Name);
        if (name is null || name.Trim().Length == 0 || string.Equals(name, folder.Name, StringComparison.Ordinal))
            return;

        try
        {
            _native.RenameFolder(folderPath, name);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переименовать папку «{folder.Name}»: {exception.Message}");
            return;
        }

        _libraryEvents.RaiseChanged();
    }

    public void DeleteFolder(LibraryNodeViewModel? folder)
    {
        if (folder is null || folder.IsRoot) return;
        if (folder is not { IsFolder: true } || folder.FolderPath is not { Length: > 0 } folderPath) return;

        if (!_input.Confirm($"Удалить папку «{folder.Name}» со всем содержимым?", "Удаление папки")) return;

        try
        {
            _native.DeleteFolder(folderPath);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось удалить папку «{folder.Name}»: {exception.Message}");
            return;
        }

        _libraryEvents.RaiseChanged();
    }

    public void MoveToFolder(
        LibraryNodeViewModel? source,
        LibraryNodeViewModel? target,
        string? libraryPath)
    {
        if (source is null || target is not { IsFolder: true } || target.FolderPath is not { Length: > 0 } targetPath)
            return;

        if (source.IsFolder)
            MoveFolder(source, targetPath, libraryPath);
        else
            MoveLeaf(source, targetPath, libraryPath);
    }

    private void MoveFolder(LibraryNodeViewModel source, string targetPath, string? libraryPath)
    {
        if (source.IsRoot || source.FolderPath is not { Length: > 0 } sourcePath) return;
        if (string.IsNullOrWhiteSpace(libraryPath) || !LibraryMove.CanMoveFolder(sourcePath, targetPath, libraryPath!))
            return;

        try
        {
            _native.MoveFolder(sourcePath, targetPath);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переместить папку «{source.Name}»: {exception.Message}");
            return;
        }

        _notify.Info($"Папка «{source.Name}» перемещена.");
        _libraryEvents.RaiseChanged();
    }

    private void MoveLeaf(LibraryNodeViewModel source, string targetPath, string? libraryPath)
    {
        if (source.Item is not { IsNative: true } item) return;
        if (string.IsNullOrWhiteSpace(libraryPath) || !LibraryMove.CanMoveFile(item.FilePath, targetPath, libraryPath!))
            return;

        try
        {
            _native.MoveToFolder(item.FilePath, targetPath);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переместить «{item.Name}»: {exception.Message}");
            return;
        }

        _notify.Info($"Эталон «{item.Name}» перемещён.");
        _libraryEvents.RaiseChanged();
    }

    /// <summary>
    ///     Moves a reference into an existing folder of its kind, given as a path relative to the
    ///     kind's directory (empty for the kind's root).
    /// </summary>
    public void MoveLeafTo(LibraryNodeViewModel source, string relativeTarget, string libraryPath)
    {
        if (source.Item is not { IsNative: true } item)
        {
            _notify.Info("Перемещение доступно только для эталонов .rvt.");
            return;
        }

        var targetPath = Path.Combine(libraryPath, NativeTemplateStore.TypeDirectory(item.Kind), relativeTarget);
        if (!LibraryMove.CanMoveFile(item.FilePath, targetPath, libraryPath))
        {
            _notify.Info("Эталон уже находится в этой папке.");
            return;
        }

        try
        {
            _native.MoveToFolder(item.FilePath, targetPath);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переместить «{item.Name}»: {exception.Message}");
            return;
        }

        _notify.Info($"Эталон «{item.Name}» перемещён.");
        _libraryEvents.RaiseChanged();
    }

    /// <summary>
    ///     Asks for a folder name, creates the folder under the reference kind's root and moves the
    ///     reference into it.
    /// </summary>
    public void MoveLeafToNewFolder(LibraryNodeViewModel source, string libraryPath)
    {
        if (source.Item is not { IsNative: true } item)
        {
            _notify.Info("Перемещение доступно только для эталонов .rvt.");
            return;
        }

        var name = _input.Prompt("Новая папка", "Имя папки:", string.Empty);
        if (name is null || name.Trim().Length == 0) return;

        var parent = Path.Combine(libraryPath, NativeTemplateStore.TypeDirectory(item.Kind));
        string createdPath;
        try
        {
            createdPath = _native.CreateFolder(parent, name);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось создать папку «{name}»: {exception.Message}");
            return;
        }

        try
        {
            _native.MoveToFolder(item.FilePath, createdPath);
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось переместить «{item.Name}»: {exception.Message}");
            return;
        }

        _notify.Info($"Эталон «{item.Name}» перемещён в «{Path.GetFileName(createdPath)}».");
        _libraryEvents.RaiseChanged();
    }
}
