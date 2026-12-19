using System;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Definitions;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One row of the «Контекст проекта» list: a stored document file or the built-in rules row
///     pinned above them. The built-in row is read-only, is never written to the library and keeps
///     its own caption instead of an add time.
/// </summary>
public sealed partial class ProjectContextFileViewModel : ObservableObject
{
    [ObservableProperty] private DateTime _addedUtc;

    private ProjectContextFileViewModel(string fileName, bool isBuiltIn, DateTime addedUtc)
    {
        FileName = fileName;
        IsBuiltIn = isBuiltIn;
        AddedUtc = addedUtc;
    }

    /// <summary>
    ///     Wraps a stored listing entry. The name is already sanitized by the store, so it can be
    ///     passed back to <c>ReadFile</c>, <c>SaveFile</c> and <c>DeleteFile</c> unchanged.
    /// </summary>
    public ProjectContextFileViewModel(ProjectContextFile file)
        : this(file.FileName, isBuiltIn: false, file.AddedUtc)
    {
    }

    /// <summary>Creates the pinned first row with the built-in rules.</summary>
    public static ProjectContextFileViewModel CreateBuiltIn() =>
        new(ProjectContextDefaults.DisplayName, isBuiltIn: true, DateTime.MinValue);

    public string FileName { get; }

    /// <summary>Whether the row shows the built-in rules: it cannot be edited or deleted.</summary>
    public bool IsBuiltIn { get; }

    /// <summary>The add-or-last-save time in local time, for the list; the built-in row says so.</summary>
    public string AddedText => IsBuiltIn
        ? "встроено в плагин"
        : AddedUtc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");

    partial void OnAddedUtcChanged(DateTime value) => OnPropertyChanged(nameof(AddedText));
}
