using System;
using System.IO;
using BimContour.Revit.ModelInitializator.Core.Library;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     A row of a schedules/views table: either a JSON template or a native (.rvt) reference.
/// </summary>
public sealed partial class LibraryItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private bool _isInModel;

    /// <summary>
    ///     Creates a row for a JSON template.
    /// </summary>
    public LibraryItemViewModel(LibraryItem item)
    {
        Template = item.Template;
        FilePath = item.FilePath;
        Name = item.Template.Name;
        Kind = item.Template.Kind;
        Detail = DetailOf(item.Template);
        Folder = string.Empty;
        IsNative = false;
        LastModified = ModifiedOf(FilePath);
    }

    /// <summary>
    ///     Creates a row for a native (.rvt) reference.
    /// </summary>
    public LibraryItemViewModel(string filePath, string name, CoreDefs.TemplateKind kind, string folder)
    {
        Template = null;
        FilePath = filePath;
        Name = name;
        Kind = kind;
        Detail = kind switch
        {
            CoreDefs.TemplateKind.Schedule => "Спецификация (.rvt)",
            CoreDefs.TemplateKind.ViewTemplate => "Шаблон вида (.rvt)",
            _ => "Чертёжный вид 2D (.rvt)"
        };
        Folder = folder;
        IsNative = true;
        LastModified = ModifiedOf(filePath);
    }

    public CoreDefs.ModelTemplate? Template { get; }

    public string FilePath { get; }

    public string Name { get; }

    public CoreDefs.TemplateKind Kind { get; }

    public string Detail { get; }

    public bool IsNative { get; }

    /// <summary>
    ///     The sub-folder of the kind's directory this reference lives in (empty for the root).
    /// </summary>
    public string Folder { get; }

    /// <summary>
    ///     The file's last write time, or <see cref="DateTime.MinValue"/> when the file is missing.
    /// </summary>
    public DateTime LastModified { get; }

    /// <summary>
    ///     Human-readable last write time for the table column.
    /// </summary>
    public string ModifiedText => LastModified == DateTime.MinValue
        ? string.Empty
        : LastModified.ToString("dd.MM.yyyy HH:mm");

    /// <summary>
    ///     Whether an object with this name already exists in the model.
    /// </summary>
    public string StatusText => IsInModel ? "Есть в модели" : "Нет";

    private static string DetailOf(CoreDefs.ModelTemplate template)
    {
        return template.Kind == CoreDefs.TemplateKind.Schedule
            ? ((CoreDefs.ScheduleDefinition)template.Definition).Category
            : ((CoreDefs.ViewDefinition)template.Definition).Kind.ToString();
    }

    private static DateTime ModifiedOf(string filePath)
    {
        return File.Exists(filePath) ? File.GetLastWriteTime(filePath) : DateTime.MinValue;
    }
}
