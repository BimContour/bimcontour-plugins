using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A node of a library tab's tree: either a collapsible folder or a leaf (a reference).
/// </summary>
public sealed partial class LibraryNodeViewModel : ObservableObject
{
    /// <summary>
    ///     Creates a folder node.
    /// </summary>
    public LibraryNodeViewModel(string name, string folderPath, string relativePath)
    {
        Name = name;
        FolderPath = folderPath;
        RelativePath = relativePath;
        IsFolder = true;
    }

    /// <summary>
    ///     Creates a leaf node for the given reference.
    /// </summary>
    public LibraryNodeViewModel(LibraryItemViewModel item)
    {
        Name = item.Name;
        Item = item;
        IsFolder = false;
    }

    public string Name { get; }

    /// <summary>
    ///     The folder's absolute path; <see langword="null" /> for leaves.
    /// </summary>
    public string? FolderPath { get; }

    /// <summary>
    ///     The folder's path relative to its kind's directory (empty for the root); <see langword="null" />
    ///     for leaves.
    /// </summary>
    public string? RelativePath { get; }

    /// <summary>
    ///     The reference this leaf represents; <see langword="null" /> for folders.
    /// </summary>
    public LibraryItemViewModel? Item { get; }

    public bool IsFolder { get; }

    /// <summary>
    ///     Marks the kind's root node («Виды», «Спецификации», «Шаблоны»): it cannot be renamed or
    ///     deleted, and new folders may be created in it.
    /// </summary>
    public bool IsRoot { get; set; }

    public ObservableCollection<LibraryNodeViewModel> Children { get; } = new();

    /// <summary>
    ///     The owning view model, used by the context menu to reach shared commands.
    /// </summary>
    public LibraryViewModel? Owner { get; set; }

    /// <summary>
    ///     The entries of the leaf's «Переместить в папку» menu; empty for folders.
    /// </summary>
    public IReadOnlyList<FolderMoveOption> MoveOptions { get; init; } = Array.Empty<FolderMoveOption>();

    [ObservableProperty]
    private bool _isExpanded = true;

    /// <summary>
    ///     Whether the folder is being renamed inline in the tree.
    /// </summary>
    [ObservableProperty]
    private bool _isEditing;

    /// <summary>
    ///     The name being typed while the folder is renamed inline in the tree.
    /// </summary>
    [ObservableProperty]
    private string _editText = string.Empty;

    /// <summary>
    ///     Moves this leaf into the folder chosen from its «Переместить в папку» menu.
    /// </summary>
    [RelayCommand]
    private void MoveToFolder(FolderMoveOption? option)
    {
        if (option is not null) Owner?.MoveLeafToFolder(this, option);
    }
}
