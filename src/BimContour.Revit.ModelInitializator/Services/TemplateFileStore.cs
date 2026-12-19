using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Toolkit.Options;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Lists and loads full template files (.rvt/.rte) from the library's «Файлы-шаблоны» folder.
///     A load copies every view template, its filters and every schedule with <c>CopyElements</c>
///     and recreates regular views from their view templates, because view elements themselves
///     cannot be transferred between documents.
/// </summary>
public sealed class TemplateFileStore
{
    private static readonly string[] Extensions = { ".rvt", ".rte" };
    private static readonly Regex BackupName = new(@"\.\d{4}\.(rvt|rte)$", RegexOptions.IgnoreCase);

    private readonly ILogger<TemplateFileStore> _logger;
    private readonly ViewBuilder _views;

    public TemplateFileStore(ILogger<TemplateFileStore> logger, ViewBuilder views)
    {
        _logger = logger;
        _views = views;
    }

    /// <summary>
    ///     The folder template files are read from.
    /// </summary>
    public static string DirectoryOf(string libraryRoot)
        => Path.Combine(libraryRoot, LibraryLayout.TemplateFilesDirectory);

    /// <summary>
    ///     Lists every template file (.rvt/.rte) in the library's template-files folder, including
    ///     sub-folders. Backup and lock files are ignored. Pure file I/O, safe on the UI thread.
    /// </summary>
    public IReadOnlyList<TemplateFileItem> List(string libraryRoot)
    {
        var directory = DirectoryOf(libraryRoot);
        if (!Directory.Exists(directory)) return Array.Empty<TemplateFileItem>();

        return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(file => Extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .Where(file => !IsIgnored(Path.GetFileName(file)))
            .Select(file => new TemplateFileItem(
                file,
                Path.GetFileNameWithoutExtension(file),
                RelativePath(directory, Path.GetDirectoryName(file) ?? directory),
                File.GetLastWriteTime(file)))
            .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     Reads the elements of a template file that can actually be loaded: view templates,
    ///     schedules and regular views whose template supports recreation. Other views are reported
    ///     as skipped during the load and never prompt for a name conflict. Must run in a Revit API
    ///     context; the file is closed before returning.
    /// </summary>
    public IReadOnlyList<TemplateFileElement> Read(Document target, string filePath)
    {
        _logger.LogInformation("Чтение файла-шаблона {Path}", filePath);
        var source = target.Application.OpenDocumentFile(filePath);
        try
        {
            var views = ReadableViews(source);
            var elements = new List<TemplateFileElement>();

            foreach (var view in views.Where(view => view.IsTemplate))
                elements.Add(new TemplateFileElement(view.Name, TemplateFileElementKind.Template));

            foreach (var view in views.Where(view => !view.IsTemplate && view is ViewSchedule))
                elements.Add(new TemplateFileElement(view.Name, TemplateFileElementKind.Schedule));

            foreach (var view in views.Where(view => !view.IsTemplate && view is not ViewSchedule && view is not ViewSheet))
            {
                // A view without a template cannot be recreated, and the invalid id must not be
                // dereferenced: GetElement throws on it. Such views are reported as skipped
                // during the load instead.
                if (view.ViewTemplateId == ElementId.InvalidElementId) continue;

                if (view.ViewTemplateId.ToElement(source) is View { IsTemplate: true } template
                    && template.ViewType is ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.ThreeD or ViewType.DraftingView)
                    elements.Add(new TemplateFileElement(view.Name, TemplateFileElementKind.View));
            }

            return elements;
        }
        finally
        {
            source.Close(false);
        }
    }

    /// <summary>
    ///     Loads the resolved elements of a template file into the target document: templates, their
    ///     filters and schedules are copied with <c>CopyElements</c>, regular views are recreated from
    ///     their view templates. Returns one log line per outcome, ending with the file's summary.
    ///     Must run in a Revit API context; the file is closed before returning.
    /// </summary>
    public IReadOnlyList<string> Load(
        Document target,
        string filePath,
        IReadOnlyList<TemplateFileElementDecision> decisions)
    {
        _logger.LogInformation("Загрузка файла-шаблона {Path}", filePath);
        var lines = new List<string>();

        // The failures Revit raises while the file is loaded (copies, view recreation) are
        // collected on the application event and reported after the summary as «Предупреждение
        // Revit: …» / «Ошибка Revit: …» lines — they do not abort the load, they explain it.
        using var failures = new FailureCollector(target.Application);
        var source = target.Application.OpenDocumentFile(filePath);
        try
        {
            var views = ReadableViews(source);
            var templates = views.Where(view => view.IsTemplate).ToList();
            var schedules = views.Where(view => !view.IsTemplate && view is ViewSchedule).ToList();
            var regular = views.Where(view => !view.IsTemplate && view is not ViewSchedule && view is not ViewSheet).ToList();
            var sheets = views.Count(view => view is ViewSheet);

            var plan = new TemplateFileLoadPlan(decisions);
            var counters = new LoadCounters();

            // Schedule and view template references must be captured before the copy: CopyElements
            // throws when copying a schedule with an assigned template, so the copies happen while
            // the source schedules are detached and the assignment is restored in the target
            // afterwards. The references are source template ids — the sources are no longer
            // renamed, but duplicate template names inside a file make name-based lookups ambiguous.
            var scheduleTemplateIds = ScheduleTemplateIds(schedules);
            var viewTemplateIds = ViewTemplateIds(regular);

            // The group makes the whole file load one undoable step: a failure anywhere after the
            // inner transaction commit still rolls the file's elements back.
            using (var group = new TransactionGroup(target, "ModelInitializator: Load template file"))
            {
                group.Start();
                try
                {
                    using (var sourcePreparation = new Transaction(source, "ModelInitializator: Prepare template file sources"))
                    {
                        sourcePreparation.Start();
                        foreach (var schedule in schedules)
                            schedule.ViewTemplateId = ElementId.InvalidElementId;

                        try
                        {
                            using (var transaction = new Transaction(target, "ModelInitializator: Load template file"))
                            {
                                transaction.Start();
                                try
                                {
                                    DeleteOverwritten(target, plan);

                                    var copiedTemplates = LoadTemplates(target, source, templates, plan, _logger, lines, counters);
                                    LoadSchedules(target, source, schedules, plan, scheduleTemplateIds, copiedTemplates, lines, counters);
                                    LoadViews(target, source, regular, viewTemplateIds, plan, copiedTemplates, lines, counters);

                                    transaction.Commit();

                                    // Revit resolves some failures with a rollback instead of
                                    // throwing: nothing was loaded, so the report says so and the
                                    // success counters are zeroed.
                                    if (transaction.GetStatus() != TransactionStatus.Committed)
                                    {
                                        _logger.LogWarning("ModelInitializator: транзакция загрузки файла-шаблона откачена Revit.");
                                        lines.Add("Транзакция откачена Revit");
                                        counters.Templates = 0;
                                        counters.Schedules = 0;
                                        counters.Views = 0;
                                        counters.Filters = 0;
                                    }
                                }
                                catch
                                {
                                    transaction.RollBack();
                                    throw;
                                }
                            }
                        }
                        finally
                        {
                            sourcePreparation.RollBack();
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

            lines.Add(Summary(counters, sheets));
            lines.AddRange(FailureCollector.Describe(failures.Failures));
            return lines;
        }
        finally
        {
            source.Close(false);
        }
    }

    /// <summary>
    ///     Copies the resolved templates in one batch together with the union of their filters, so
    ///     filter references are remapped within a single CopyElements call. The copies land under
    ///     temporary unique names and get their resolved names afterwards, so Revit never suffixes
    ///     them on a collision. Their filter order, overrides and visibility are captured on the
    ///     sources before the copy and replayed on the copies afterwards. Returns the copied
    ///     templates keyed by their source template ids, for the schedule-template reattachment and
    ///     the view recreation.
    /// </summary>
    private static Dictionary<ElementId, ElementId> LoadTemplates(
        Document target,
        Document source,
        IReadOnlyList<View> templates,
        TemplateFileLoadPlan plan,
        ILogger logger,
        List<string> lines,
        LoadCounters counters)
    {
        var selected = new List<View>();
        var decisions = new List<TemplateFileElementDecision>();
        foreach (var template in templates)
        {
            var decision = plan.Take(template.Name, TemplateFileElementKind.Template);
            if (decision is null)
            {
                lines.Add($"Шаблон «{template.Name}» пропущен.");
                counters.Skipped++;
                continue;
            }

            selected.Add(template);
            decisions.Add(decision);
        }

        var copiedTemplates = new Dictionary<ElementId, ElementId>();
        if (selected.Count == 0) return copiedTemplates;

        // CopyElements restores the filter elements on the copies in an unspecified order and drops
        // their overrides and visibility, so the state is captured on the sources up front.
        var states = new List<TemplateFilterState?>();
        var filterIds = new List<ElementId>();
        foreach (var template in selected)
        {
            states.Add(FilterTransfer.Capture(template, logger));
            foreach (var filterId in template.GetOrderedFilters())
                if (filterId != ElementId.InvalidElementId && !filterIds.Contains(filterId))
                    filterIds.Add(filterId);
        }

        var ids = new List<ElementId>();
        ids.AddRange(selected.Select(template => template.Id));
        ids.AddRange(filterIds);

        var copiedIds = CopyOne(target, source, ids);
        if (copiedIds.Count != ids.Count)
            logger.LogWarning("Копирование вернуло {Copied} из {Expected} элементов", copiedIds.Count, ids.Count);

        // The target's patterns by name are shared by every template's filter replay.
        var fillPatterns = FilterTransfer.FillPatternsByName(target);
        var linePatterns = FilterTransfer.LinePatternsByName(target);

        var claimed = new HashSet<ElementId>();
        var transferredFilters = new HashSet<ElementId>();
        for (var index = 0; index < selected.Count; index++)
        {
            var template = selected[index];
            var decision = decisions[index];

            var copied = FindUnclaimedCopiedTemplate(target, copiedIds, template.Name, claimed);
            if (copied is null)
            {
                logger.LogWarning("Копия шаблона «{Name}» не найдена после копирования", template.Name);
                lines.Add($"Шаблон «{template.Name}» не найден после копирования.");
                counters.Skipped++;
                continue;
            }

            copied.Name = StubName();
            claimed.Add(copied.Id);

            if (states[index] is TemplateFilterState state)
            {
                // CopyElements returns the copied ids in an unspecified order, so the source
                // filters are matched to their copies by name, per template.
                var filterIdMap = FilterTransfer.MapFilterIdsByName(target, copied, state.Filters, copiedIds, logger);
                FilterTransfer.Apply(copied, state, filterIdMap, fillPatterns, linePatterns, logger);
            }

            foreach (var filterId in copied.GetFilters())
                transferredFilters.Add(filterId);

            ApplyName(target, copied.Id, decision.Name);
            copiedTemplates[template.Id] = copied.Id;
            lines.Add($"Шаблон «{decision.Name}» загружен в модель.");
            counters.Templates++;
        }

        counters.Filters = transferredFilters.Count;
        return copiedTemplates;
    }

    /// <summary>
    ///     Copies the resolved schedules one by one and reattaches their view templates. A schedule
    ///     that fails to copy is reported and skipped without aborting the file load.
    /// </summary>
    private static void LoadSchedules(
        Document target,
        Document source,
        IReadOnlyList<View> schedules,
        TemplateFileLoadPlan plan,
        IReadOnlyDictionary<ElementId, ElementId> scheduleTemplateIds,
        IReadOnlyDictionary<ElementId, ElementId> copiedTemplates,
        List<string> lines,
        LoadCounters counters)
    {
        foreach (var schedule in schedules)
        {
            var decision = plan.Take(schedule.Name, TemplateFileElementKind.Schedule);
            if (decision is null)
            {
                lines.Add($"Спецификация «{schedule.Name}» пропущена.");
                counters.Skipped++;
                continue;
            }

            // The copy, its rename and the template reattachment form one sub-transaction: a
            // failure in any of them must not leave a half-loaded copy (possibly under a GUID stub
            // name) in the model.
            using var copy = new SubTransaction(target);
            copy.Start();
            try
            {
                var copied = CopyOne(target, source, new[] { schedule.Id })
                    .Select(id => id.ToElement(target))
                    .OfType<ViewSchedule>()
                    .FirstOrDefault();

                if (copied is null)
                    throw new InvalidOperationException("не найдена после копирования");

                // The copy lands under a temporary unique name and is renamed before the template is
                // reattached: assigning a view template applies its properties and must not race
                // with a name Revit could suffix.
                copied.Name = StubName();
                ApplyName(target, copied.Id, decision.Name);

                var templateNote = string.Empty;
                if (scheduleTemplateIds.TryGetValue(schedule.Id, out var sourceTemplateId))
                {
                    if (copiedTemplates.TryGetValue(sourceTemplateId, out var templateId))
                    {
                        copied.ViewTemplateId = templateId;
                    }
                    else
                    {
                        var templateName = sourceTemplateId.ToElement(source) is View template ? template.Name : "?";
                        templateNote = $"Спецификация «{decision.Name}» загружена без шаблона «{templateName}».";
                    }
                }

                copy.Commit();
                lines.Add($"Спецификация «{decision.Name}» загружена в модель.");
                if (templateNote.Length > 0) lines.Add(templateNote);
                counters.Schedules++;
            }
            catch (Exception exception)
            {
                copy.RollBack();
                lines.Add($"Спецификация «{schedule.Name}» пропущена: {exception.Message}");
                counters.Skipped++;
            }
        }
    }

    /// <summary>
    ///     Recreates the resolved regular views from their copied view templates, on the source view's
    ///     level when the model has a level with the same name. An overwrite deletes the replaced view
    ///     and creates the new one in a single sub-transaction, so a failed recreation restores the
    ///     replaced view.
    /// </summary>
    private void LoadViews(
        Document target,
        Document source,
        IReadOnlyList<View> regular,
        IReadOnlyDictionary<ElementId, ElementId> viewTemplateIds,
        TemplateFileLoadPlan plan,
        IReadOnlyDictionary<ElementId, ElementId> copiedTemplates,
        List<string> lines,
        LoadCounters counters)
    {
        foreach (var view in regular)
        {
            if (!viewTemplateIds.TryGetValue(view.Id, out var sourceTemplateId))
            {
                lines.Add($"Вид «{view.Name}» пропущен: нет шаблона вида.");
                counters.Skipped++;
                continue;
            }

            if (!copiedTemplates.TryGetValue(sourceTemplateId, out var copiedTemplateId))
            {
                lines.Add($"Вид «{view.Name}» пропущен: шаблон «{TemplateName(source, sourceTemplateId)}» не загружен.");
                counters.Skipped++;
                continue;
            }

            if (copiedTemplateId.ToElement(target) is not View copiedTemplate)
            {
                lines.Add($"Вид «{view.Name}» пропущен: шаблон «{TemplateName(source, sourceTemplateId)}» не найден после копирования.");
                counters.Skipped++;
                continue;
            }

            if (copiedTemplate.ViewType is not (ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.ThreeD or ViewType.DraftingView))
            {
                lines.Add($"Вид «{view.Name}» пропущен: тип «{copiedTemplate.ViewType}» не поддерживается.");
                counters.Skipped++;
                continue;
            }

            var decision = plan.Take(view.Name, TemplateFileElementKind.View);
            if (decision is null)
            {
                lines.Add($"Вид «{view.Name}» пропущен.");
                counters.Skipped++;
                continue;
            }

            try
            {
                var (levelId, missingLevel) = LevelFor(target, view);
                var created = decision.Overwrite
                    ? CreateOverwriting(target, copiedTemplateId, decision, levelId)
                    : _views.CreateViewFromTemplate(target, copiedTemplateId, decision.Name, levelId);

                if (created is null)
                {
                    lines.Add($"Вид «{view.Name}» пропущен: не удалось создать (нет уровня или типа вида).");
                    counters.Skipped++;
                    continue;
                }

                lines.Add($"Вид «{decision.Name}» загружен в модель.");
                if (missingLevel is not null)
                    lines.Add($"Вид «{decision.Name}» создан на другом уровне: исходный «{missingLevel}» в модели не найден.");
                counters.Views++;
            }
            catch (Exception exception)
            {
                lines.Add($"Вид «{view.Name}» пропущен: {exception.Message}");
                counters.Skipped++;
            }
        }
    }

    /// <summary>
    ///     Deletes the replaced views and creates the new one in a single sub-transaction. The view
    ///     gets its resolved name directly: the name is free after the deletion, and a failed
    ///     creation rolls the deletion back.
    /// </summary>
    private View? CreateOverwriting(
        Document target,
        ElementId copiedTemplateId,
        TemplateFileElementDecision decision,
        ElementId? levelId)
    {
        // Only regular views are replaced on overwrite; a name held by another element kind cannot
        // be taken, so the creation is skipped up front with a clear reason.
        if (ViewsNamed(target, decision.Name).Any(view => view.IsTemplate || view is ViewSchedule || view is ViewSheet))
            throw new InvalidOperationException($"имя «{decision.Name}» занято шаблоном, спецификацией или листом");

        using (var replacement = new SubTransaction(target))
        {
            replacement.Start();
            try
            {
                var replaced = FindRegularViews(target, decision.Name);
                if (replaced.Count > 0) target.Delete(replaced);

                var created = _views.CreateViewFromTemplate(target, copiedTemplateId, decision.Name, levelId);
                if (created is null)
                    throw new InvalidOperationException("не удалось создать вид (нет уровня или типа вида)");
                replacement.Commit();
                return created;
            }
            catch
            {
                replacement.RollBack();
                throw;
            }
        }
    }

    /// <summary>
    ///     The target level matching the source plan's level by name and the missing source level
    ///     name when there is no match. Both are null when the view is not a plan.
    /// </summary>
    private static (ElementId? Id, string? MissingLevel) LevelFor(Document target, View view)
    {
        if (view is not ViewPlan { GenLevel: { } sourceLevel }) return (null, null);

        var match = target.CollectElements()
            .OfClass<Level>()
            .ToElements()
            .Cast<Level>()
            .FirstOrDefault(level => string.Equals(level.Name, sourceLevel.Name, StringComparison.OrdinalIgnoreCase));

        return match is null ? (null, sourceLevel.Name) : (match.Id, null);
    }

    /// <summary>
    ///     The views of the document that may appear in a template file. Title-block revision
    ///     schedules are view-specific and cannot be transferred with CopyElements, so they are
    ///     excluded everywhere.
    /// </summary>
    private static List<View> ReadableViews(Document document)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .Where(view => view is not ViewSchedule { IsTitleblockRevisionSchedule: true })
            .ToList();
    }

    /// <summary>
    ///     Deletes the elements an overwrite would replace for templates and schedules, before their
    ///     copies land. Regular views are replaced inside a sub-transaction during their recreation
    ///     instead. Runs inside the load transaction, so a failed copy rolls the deletions back as
    ///     well. Sheets are never deleted.
    /// </summary>
    private static void DeleteOverwritten(Document target, TemplateFileLoadPlan plan)
    {
        foreach (var decision in plan.Overwrites)
        {
            if (decision.Element.Kind == TemplateFileElementKind.View) continue;

            var ids = decision.Element.Kind == TemplateFileElementKind.Schedule
                ? ExistingViewFinder.Find(target, decision.Name, CoreDefs.TemplateKind.Schedule)
                : ExistingViewFinder.Find(target, decision.Name, CoreDefs.TemplateKind.ViewTemplate);
            if (ids.Count > 0) target.Delete(ids);
        }
    }

    private static ICollection<ElementId> FindRegularViews(Document document, string name)
    {
        return ViewsNamed(document, name)
            .Where(view => !view.IsTemplate && view is not ViewSchedule && view is not ViewSheet)
            .Select(view => view.Id)
            .ToList();
    }

    private static List<View> ViewsNamed(Document document, string name)
    {
        return document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .Where(view => string.Equals(view.Name, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static Dictionary<ElementId, ElementId> ScheduleTemplateIds(IReadOnlyList<View> schedules)
    {
        var ids = new Dictionary<ElementId, ElementId>();
        foreach (var schedule in schedules)
            if (schedule.ViewTemplateId != ElementId.InvalidElementId)
                ids[schedule.Id] = schedule.ViewTemplateId;

        return ids;
    }

    private static Dictionary<ElementId, ElementId> ViewTemplateIds(IReadOnlyList<View> views)
    {
        var ids = new Dictionary<ElementId, ElementId>();
        foreach (var view in views)
            if (view.ViewTemplateId != ElementId.InvalidElementId)
                ids[view.Id] = view.ViewTemplateId;

        return ids;
    }

    private static string TemplateName(Document source, ElementId templateId)
        => templateId.ToElement(source) is View template ? template.Name : "?";

    /// <summary>
    ///     A copy from the batch whose template name matches, not yet claimed by an earlier
    ///     source. <c>CopyElements</c> returns ids in an unspecified order, so the name is the
    ///     only reliable key. The copy may carry Revit's «name1» suffix when the target already
    ///     holds the name, so an exact match wins and a copy suffixed with digits is the
    ///     fallback.
    /// </summary>
    private static View? FindUnclaimedCopiedTemplate(
        Document target,
        IReadOnlyList<ElementId> copiedIds,
        string name,
        ISet<ElementId> claimed)
    {
        View? bySuffix = null;
        var suffixAmbiguous = false;
        foreach (var id in copiedIds)
        {
            if (id.ToElementOrDefault(target) is not View { IsTemplate: true } view || claimed.Contains(id)) continue;

            if (string.Equals(view.Name, name, StringComparison.Ordinal)) return view;
            if (!HasDigitSuffix(view.Name, name)) continue;

            if (bySuffix is null) bySuffix = view;
            else suffixAmbiguous = true;
        }

        return suffixAmbiguous ? null : bySuffix;
    }

    private static bool HasDigitSuffix(string candidate, string name)
    {
        if (candidate.Length <= name.Length
            || !candidate.StartsWith(name, StringComparison.Ordinal))
            return false;

        for (var index = name.Length; index < candidate.Length; index++)
            if (candidate[index] < '0' || candidate[index] > '9')
                return false;

        return true;
    }

    private static string StubName() => "__bimcontour_" + Guid.NewGuid().ToString("N");

    private static List<ElementId> CopyOne(Document target, Document source, IReadOnlyList<ElementId> ids)
    {
        var options = new CopyPasteOptions();
        options.SetDuplicateTypeNamesHandler(new DuplicateTypeNamesHandler());
        return new List<ElementId>(new List<ElementId>(ids).CopyElements(source, target, null!, options));
    }

    private static void ApplyName(Document target, ElementId id, string name)
    {
        if (id.ToElement(target) is View view && !string.Equals(view.Name, name, StringComparison.Ordinal))
            view.Name = name;
    }

    private static string Summary(LoadCounters counters, int sheets)
    {
        var summary = new StringBuilder();
        summary.Append($"Итого: шаблонов — {counters.Templates}, спецификаций — {counters.Schedules}, видов — {counters.Views}, фильтров — {counters.Filters}.");
        if (sheets > 0) summary.Append($" Листов не переносится: {sheets}.");
        if (counters.Skipped > 0) summary.Append($" Пропущено: {counters.Skipped}.");
        return summary.ToString();
    }

    private static bool IsIgnored(string fileName)
    {
        return fileName.StartsWith("~$", StringComparison.Ordinal) || BackupName.IsMatch(fileName);
    }

    private static string RelativePath(string root, string path)
    {
        if (string.Equals(root, path, StringComparison.OrdinalIgnoreCase)) return string.Empty;
        return path.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private sealed class LoadCounters
    {
        public int Templates;
        public int Schedules;
        public int Views;
        public int Filters;
        public int Skipped;
    }
}

/// <summary>
///     A template file in the library's template-files folder.
/// </summary>
public sealed class TemplateFileItem
{
    public TemplateFileItem(string filePath, string name, string folder, DateTime lastModified)
    {
        FilePath = filePath;
        Name = name;
        Folder = folder;
        LastModified = lastModified;
    }

    public string FilePath { get; }

    public string Name { get; }

    /// <summary>
    ///     The sub-folder of the template-files directory this file lives in (empty for the root).
    /// </summary>
    public string Folder { get; }

    public DateTime LastModified { get; }
}
