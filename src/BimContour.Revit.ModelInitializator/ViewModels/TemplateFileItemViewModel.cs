using System;
using BimContour.Revit.ModelInitializator.Services;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A row of the template-files tab: one .rvt/.rte file from the library's «Файлы-шаблоны» folder.
/// </summary>
public sealed partial class TemplateFileItemViewModel : ObservableObject
{
    public TemplateFileItemViewModel(TemplateFileItem item)
    {
        FilePath = item.FilePath;
        Name = item.Name;
        Folder = item.Folder;
        ModifiedText = item.LastModified == DateTime.MinValue
            ? string.Empty
            : item.LastModified.ToString("dd.MM.yyyy HH:mm");
    }

    [ObservableProperty]
    private bool _isSelected;

    public string FilePath { get; }

    public string Name { get; }

    /// <summary>
    ///     The sub-folder of the template-files directory this file lives in (empty for the root).
    /// </summary>
    public string Folder { get; }

    /// <summary>
    ///     Human-readable last write time for the table column.
    /// </summary>
    public string ModifiedText { get; }
}
