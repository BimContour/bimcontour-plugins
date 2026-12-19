using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Toolkit.Options;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Stores references as standalone native Revit (.rvt) files, one per reference. Schedules are
///     copied as themselves; views (regular and 2D drafting) are stored as their view template plus
///     filters, because <c>CopyElements</c> cannot transfer view elements.
/// </summary>
public sealed class NativeTemplateStore
{
    private const string Extension = ".rvt";

    private readonly ILogger<NativeTemplateStore> _logger;

    public NativeTemplateStore(ILogger<NativeTemplateStore> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Moves legacy library folders to their current names, logging every problem met on the way.
    ///     Idempotent: safe to call on every library access.
    /// </summary>
    public void EnsureLibraryLayout(string libraryRoot)
    {
        foreach (var error in LibraryLayoutMigrator.Migrate(libraryRoot))
            _logger.LogWarning("Миграция библиотеки: {Error}", error);
    }

    /// <summary>
    ///     Saves a copy of a schedule into the library under a unique file name.
    /// </summary>
    public void Save(Document source, ElementId viewId, string libraryRoot)
    {
        var element = viewId.ToElement(source);
        if (element is not ViewSchedule schedule) return;

        _logger.LogInformation("Сохранение спецификации «{Name}» в библиотеку", schedule.Name);
        var directory = Path.Combine(libraryRoot, LibraryLayout.SchedulesDirectory);
        Directory.CreateDirectory(directory);

        SaveSchedule(source, new[] { schedule.Id }, schedule, UniquePath(directory, Sanitize(schedule.Name)));
    }

    /// <summary>
    ///     Overwrites the schedule reference at the exact target path.
    /// </summary>
    public void OverwriteSchedule(Document source, ElementId viewId, string targetPath)
    {
        var element = viewId.ToElement(source);
        if (element is not ViewSchedule schedule) return;

        SaveSchedule(source, new[] { schedule.Id }, schedule, targetPath);
    }

    /// <summary>
    ///     Saves a view's view template and filters into the library. 2D drafting views land in
    ///     <c>Виды/</c>; other views land in <c>Шаблоны/</c>. Returns false when the view has
    ///     no view template to reference.
    /// </summary>
    public bool SaveViewTemplate(Document source, ElementId viewId, string libraryRoot)
    {
        var element = viewId.ToElement(source);
        if (element is not View view || view.IsTemplate) return false;
        if (view.ViewTemplateId == ElementId.InvalidElementId) return false;

        if (view.ViewTemplateId.ToElement(source) is not View template) return false;

        var isDrafting = view.ViewType == ViewType.DraftingView;
        var directory = Path.Combine(libraryRoot, isDrafting ? LibraryLayout.ViewsDirectory : LibraryLayout.ViewTemplatesDirectory);
        Directory.CreateDirectory(directory);

        SaveContainer(source, Dependencies(source, template), UniquePath(directory, Sanitize(template.Name)));
        return true;
    }

    /// <summary>
    ///     Overwrites a view's view template reference at the exact target path. Returns false when the
    ///     view has no view template to reference.
    /// </summary>
    public bool OverwriteViewTemplate(Document source, ElementId viewId, string targetPath)
    {
        var element = viewId.ToElement(source);
        if (element is not View view || view.IsTemplate) return false;
        if (view.ViewTemplateId == ElementId.InvalidElementId) return false;

        if (view.ViewTemplateId.ToElement(source) is not View template) return false;

        SaveContainer(source, Dependencies(source, template), targetPath);
        return true;
    }

    /// <summary>
    ///     Lists every native (.rvt) reference in the library.
    /// </summary>
    public IReadOnlyList<NativeTemplateItem> List(string libraryRoot)
    {
        var items = new List<NativeTemplateItem>();
        Append(items, Path.Combine(libraryRoot, LibraryLayout.SchedulesDirectory), CoreDefs.TemplateKind.Schedule);
        Append(items, Path.Combine(libraryRoot, LibraryLayout.ViewsDirectory), CoreDefs.TemplateKind.View);
        Append(items, Path.Combine(libraryRoot, LibraryLayout.ViewTemplatesDirectory), CoreDefs.TemplateKind.ViewTemplate);
        return items;
    }

    /// <summary>
    ///     Lists every sub-folder under the given kind's directory (including empty ones), as paths
    ///     relative to that directory.
    /// </summary>
    public IReadOnlyList<string> ListFolders(string libraryRoot, CoreDefs.TemplateKind kind)
    {
        var directory = Path.Combine(libraryRoot, TypeDirectory(kind));
        if (!Directory.Exists(directory)) return Array.Empty<string>();

        return Directory.EnumerateDirectories(directory, "*", SearchOption.AllDirectories)
            .Select(path => RelativePath(directory, path))
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     The library sub-directory that holds references of the given kind.
    /// </summary>
    public static string TypeDirectory(CoreDefs.TemplateKind kind) => kind switch
    {
        CoreDefs.TemplateKind.Schedule => LibraryLayout.SchedulesDirectory,
        CoreDefs.TemplateKind.View => LibraryLayout.ViewsDirectory,
        _ => LibraryLayout.ViewTemplatesDirectory
    };

    /// <summary>
    ///     Creates a sub-folder under <paramref name="parentPath" /> and returns its absolute path.
    ///     A name collision gets a numeric suffix («Новая папка (2)», «Новая папка (3)», …).
    /// </summary>
    public string CreateFolder(string parentPath, string name)
    {
        var baseName = Sanitize(name);
        var path = Path.Combine(parentPath, baseName);
        var index = 2;
        while (Directory.Exists(path))
        {
            path = Path.Combine(parentPath, baseName + " (" + index + ")");
            index++;
        }

        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    ///     Renames a folder, returning its new absolute path.
    /// </summary>
    public string RenameFolder(string folderPath, string newName)
    {
        var parent = Path.GetDirectoryName(folderPath);
        if (string.IsNullOrEmpty(parent))
            throw new System.ArgumentException("Folder has no parent directory", nameof(folderPath));

        var newPath = Path.Combine(parent, Sanitize(newName));
        if (string.Equals(folderPath, newPath, StringComparison.OrdinalIgnoreCase)) return folderPath;
        if (Directory.Exists(newPath))
            throw new IOException($"Папка «{newName}» уже существует.");

        Directory.Move(folderPath, newPath);
        return newPath;
    }

    /// <summary>
    ///     Deletes a folder and everything it contains.
    /// </summary>
    public void DeleteFolder(string folderPath)
    {
        if (Directory.Exists(folderPath)) Directory.Delete(folderPath, recursive: true);
    }

    /// <summary>
    ///     Moves a reference file into a target folder under a unique name and returns the new path.
    /// </summary>
    public string MoveToFolder(string filePath, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        var targetPath = UniquePath(targetDirectory, Path.GetFileNameWithoutExtension(filePath));
        File.Move(filePath, targetPath);
        return targetPath;
    }

    /// <summary>
    ///     Moves a library folder into a target folder under a unique name and returns its new path.
    /// </summary>
    public string MoveFolder(string dirPath, string targetDirectory)
    {
        Directory.CreateDirectory(targetDirectory);
        var targetPath = UniqueDirectory(targetDirectory, Path.GetFileName(dirPath));
        Directory.Move(dirPath, targetPath);
        return targetPath;
    }

    /// <summary>
    ///     Copies the reference (schedule or view template) from a .rvt file into the target model,
    ///     renaming it to the given name. Returns the id of the new element, or InvalidElementId.
    ///     When <paramref name="overwrite" /> is set, the replaceable views bearing the name are
    ///     deleted in the same transaction as the copy, so a failed copy leaves them untouched.
    /// </summary>
    public ElementId Load(
        Document target,
        string filePath,
        string resolvedName,
        CoreDefs.TemplateKind kind,
        bool overwrite = false) =>
        Load(target, filePath, resolvedName, kind, overwrite, out _);

    /// <summary>
    ///     Copies the reference (schedule or view template) from a .rvt file into the target model,
    ///     renaming it to the given name. Returns the id of the new element, or InvalidElementId.
    ///     The failures Revit raised during the load are reported in <paramref name="failureLines" />
    ///     as user-facing lines («Предупреждение Revit: …» / «Ошибка Revit: …»), so the caller can
    ///     show them next to the load result.
    /// </summary>
    public ElementId Load(
        Document target,
        string filePath,
        string resolvedName,
        CoreDefs.TemplateKind kind,
        bool overwrite,
        out IReadOnlyList<string> failureLines)
    {
        _logger.LogInformation("Загрузка эталона {Path} как «{Name}»", filePath, resolvedName);

        // Collected across the whole load: Revit rejects elements only when the transaction
        // commits, and the rejection must reach the caller's result text.
        using var failures = new FailureCollector(target.Application);
        failureLines = Array.Empty<string>();
        var source = target.Application.OpenDocumentFile(filePath);
        try
        {
            var isTemplate = kind is CoreDefs.TemplateKind.View or CoreDefs.TemplateKind.ViewTemplate;
            var sourceMain = isTemplate ? FindViewTemplate(source) : FindMainView(source);
            if (sourceMain is null) return ElementId.InvalidElementId;

            var ids = isTemplate ? Dependencies(source, sourceMain) : new[] { sourceMain.Id };
            var filterState = isTemplate ? FilterTransfer.Capture(sourceMain, _logger) : null;

            ElementId copiedId = ElementId.InvalidElementId;
            var rolledBack = false;
            using (var group = new TransactionGroup(target, "ModelInitializator: Load reference"))
            {
                group.Start();
                try
                {
                    using (var transaction = new Transaction(target, "ModelInitializator: Load reference"))
                    {
                        transaction.Start();
                        try
                        {
                            DeleteExisting(target, resolvedName, kind, overwrite);
                            var copied = Copy(source, ids, target);
                            copiedId = copied
                                .FirstOrDefault(id => id.ToElement(target) is View view && view.IsTemplate == sourceMain.IsTemplate)
                                ?? ElementId.InvalidElementId;
                            if (copiedId != ElementId.InvalidElementId && copiedId.ToElement(target) is View copiedMain)
                            {
                                // The copy lands under a temporary unique name and is renamed last,
                                // after the filter transfer, so Revit never suffixes it.
                                copiedMain.Name = "__bimcontour_" + System.Guid.NewGuid().ToString("N");
                                if (filterState is not null)
                                {
                                    // CopyElements returns the copied ids in an unspecified order,
                                    // so the source filters are matched to their copies by name.
                                    var filterIdMap = FilterTransfer.MapFilterIdsByName(target, copiedMain, filterState.Filters, copied, _logger);
                                    FilterTransfer.Apply(
                                        copiedMain,
                                        filterState,
                                        filterIdMap,
                                        FilterTransfer.FillPatternsByName(target),
                                        FilterTransfer.LinePatternsByName(target),
                                        _logger);
                                }

                                copiedMain.Name = resolvedName;
                            }

                            transaction.Commit();

                            // A rollback resolved by Revit does not throw: the element was removed
                            // with the transaction, so the caller must not receive its id.
                            if (transaction.GetStatus() != TransactionStatus.Committed)
                            {
                                _logger.LogWarning("ModelInitializator: транзакция загрузки эталона «{Name}» откачена Revit.", resolvedName);
                                copiedId = ElementId.InvalidElementId;
                                rolledBack = true;
                            }
                        }
                        catch
                        {
                            transaction.RollBack();
                            throw;
                        }
                    }

                    group.Assimilate();
                }
                catch
                {
                    group.RollBack();
                    throw;
                }
            }

            var lines = new List<string>(FailureCollector.Describe(failures.Failures));
            if (rolledBack) lines.Insert(0, "Транзакция откачена Revit");
            failureLines = lines;
            return copiedId;
        }
        finally
        {
            source.Close(false);
        }
    }

    /// <summary>
    ///     Deletes a native reference file if it exists.
    /// </summary>
    public void Delete(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath)) return;

        _logger.LogInformation("Удаление эталона {Path}", filePath);
        if (File.Exists(filePath)) File.Delete(filePath);
    }

    /// <summary>
    ///     Renames a native reference file, returning the new path. The file's internal element name is
    ///     not touched — it is re-applied on load.
    /// </summary>
    public string Rename(string filePath, string newName)
    {
        if (string.IsNullOrWhiteSpace(filePath)) throw new System.ArgumentException("File path is required", nameof(filePath));

        var directory = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(directory)) throw new System.ArgumentException("File has no directory", nameof(filePath));

        var newPath = Path.Combine(directory, Sanitize(newName) + Extension);
        if (string.Equals(filePath, newPath, System.StringComparison.OrdinalIgnoreCase)) return filePath;

        if (File.Exists(newPath))
            throw new IOException($"Файл «{newName}{Extension}» уже существует.");

        File.Move(filePath, newPath);
        _logger.LogInformation("Переименование эталона {From} → {To}", filePath, newPath);
        return newPath;
    }

    /// <summary>
    ///     Saves a schedule to the target path, temporarily detaching its view template because
    ///     <c>CopyElements</c> throws when copying a schedule with an assigned template.
    /// </summary>
    private static void SaveSchedule(Document source, IReadOnlyList<ElementId> ids, ViewSchedule schedule, string targetPath)
    {
        if (schedule.ViewTemplateId == ElementId.InvalidElementId)
        {
            SaveContainer(source, ids, targetPath);
            return;
        }

        using (var transaction = new Transaction(source, "ModelInitializator: Save schedule reference"))
        {
            transaction.Start();
            schedule.ViewTemplateId = ElementId.InvalidElementId;
            try
            {
                SaveContainer(source, ids, targetPath);
            }
            finally
            {
                transaction.RollBack();
            }
        }
    }

    private static void Append(List<NativeTemplateItem> items, string directory, CoreDefs.TemplateKind kind)
    {
        if (!Directory.Exists(directory)) return;

        foreach (var file in Directory.EnumerateFiles(directory, "*" + Extension, SearchOption.AllDirectories))
        {
            var folder = RelativePath(directory, Path.GetDirectoryName(file) ?? directory);
            items.Add(new NativeTemplateItem(file, Path.GetFileNameWithoutExtension(file), kind, folder));
        }
    }

    private static string RelativePath(string root, string path)
    {
        if (string.Equals(root, path, StringComparison.OrdinalIgnoreCase)) return string.Empty;
        return path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    /// <summary>
    ///     Copies the ids into a fresh container document and saves it to the target path.
    /// </summary>
    private static void SaveContainer(Document source, IReadOnlyList<ElementId> ids, string targetPath)
    {
        var container = source.Application.NewProjectDocument(UnitSystem.Metric);
        try
        {
            using (var transaction = new Transaction(container, "ModelInitializator: Save reference"))
            {
                transaction.Start();
                Copy(source, ids, container);
                transaction.Commit();
            }

            container.SaveAs(targetPath, new SaveAsOptions { OverwriteExistingFile = true });
        }
        finally
        {
            container.Close(false);
        }
    }

    /// <summary>
    ///     Collects a view template together with its filters: the template first, then the
    ///     filters in their order. The copied ids are matched back to the sources by name
    ///     (<see cref="FilterTransfer.MapFilterIdsByName" />) — <c>CopyElements</c> does not
    ///     preserve the input order.
    /// </summary>
    private static IReadOnlyList<ElementId> Dependencies(Document document, View main)
    {
        var ids = new List<ElementId> { main.Id };

        foreach (var filterId in main.GetOrderedFilters())
            AddIfValid(ids, filterId);

        return ids;
    }

    private static void AddIfValid(List<ElementId> ids, ElementId id)
    {
        if (id != ElementId.InvalidElementId && !ids.Contains(id))
            ids.Add(id);
    }

    /// <summary>
    ///     Deletes the views an overwrite would replace. Must be called inside the load transaction,
    ///     so a failed copy rolls the deletion back as well.
    /// </summary>
    private static void DeleteExisting(Document target, string name, CoreDefs.TemplateKind kind, bool overwrite)
    {
        if (!overwrite) return;

        var ids = ExistingViewFinder.Find(target, name, kind);
        if (ids.Count > 0) target.Delete(ids);
    }

    private static IReadOnlyList<ElementId> Copy(Document source, IReadOnlyList<ElementId> ids, Document destination)
    {
        var options = new CopyPasteOptions();
        options.SetDuplicateTypeNamesHandler(new DuplicateTypeNamesHandler(DuplicateTypeAction.UseDestinationTypes));
        return new List<ElementId>(new List<ElementId>(ids).CopyElements(source, destination, null!, options));
    }

    private static View? FindMainView(Document document)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .FirstOrDefault(view => !view.IsTemplate && view is ViewSchedule);
    }

    private static View? FindViewTemplate(Document document)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .FirstOrDefault(view => view.IsTemplate);
    }

    private static string UniquePath(string directory, string baseName)
    {
        var path = Path.Combine(directory, baseName + Extension);
        var index = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(directory, baseName + " (" + index + ")" + Extension);
            index++;
        }

        return path;
    }

    private static string UniqueDirectory(string directory, string baseName)
    {
        var path = Path.Combine(directory, baseName);
        var index = 2;
        while (Directory.Exists(path))
        {
            path = Path.Combine(directory, baseName + " (" + index + ")");
            index++;
        }

        return path;
    }

    private static string Sanitize(string name)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars());
        var chars = name.Select(character => invalid.Contains(character) ? '_' : character).ToArray();
        var sanitized = new string(chars).Trim();
        return sanitized.Length == 0 ? "template" : sanitized;
    }
}

/// <summary>
///     A native (.rvt) reference in the library.
/// </summary>
public sealed class NativeTemplateItem
{
    public NativeTemplateItem(string filePath, string name, CoreDefs.TemplateKind kind, string folder)
    {
        FilePath = filePath;
        Name = name;
        Kind = kind;
        Folder = folder;
    }

    public string FilePath { get; }

    public string Name { get; }

    public CoreDefs.TemplateKind Kind { get; }

    /// <summary>
    ///     The sub-folder of the kind's directory this reference lives in (empty for the root).
    /// </summary>
    public string Folder { get; }
}
