using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Definitions;
using BimContour.Revit.ModelInitializator.Core.Library;
using BimContour.Revit.Ui.Progress;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     The read/load half of <see cref="SharedParameterDocumentSync" />: the file read with its encoding
///     diagnostics, the per-parameter load loop and the texts explaining why a row is skipped or
///     carries a project note.
/// </summary>
public sealed partial class SharedParameterDocumentSync
{
    private const string EncodingInstruction =
        "Нажмите «Сохранить ФОП», чтобы перезаписать файл в корректной кодировке (ANSI).";

    private bool _lastReadSucceeded;

    /// <summary>
    ///     Whether the table reflects the last successfully refreshed ФОП file, even when the file
    ///     holds no parameters.
    /// </summary>
    public bool LastReadSucceeded => _lastReadSucceeded;

    private SharedParameterFileReadResult? ReadFile(string path)
    {
        _lastReadSucceeded = false;
        try
        {
            var readResult = _reader.ReadWithDiagnostics(path);
            if (readResult.EncodingIssue is not null && readResult.Definitions.Count > 0)
                _notify.Error(EncodingMessage(readResult.EncodingIssue));

            return readResult;
        }
        catch (Exception exception)
        {
            _notify.Error($"Не удалось прочитать файл ФОП: {exception.Message}");
            return null;
        }
    }

    private string LoadDefinitions(Document document, string path, IReadOnlyList<ParameterItemViewModel> items, out bool hasError)
    {
        var log = new StringBuilder();
        var loaded = 0;
        hasError = false;
        var projectIssues = _sharedParameters.GetProjectIssues(document, items.Select(item => item.Parameter).ToList());

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var parameter = item.Parameter;
            try
            {
                if (item.Presence != ParameterPresence.Absent)
                {
                    AppendSkipReason(log, item);
                }
                else if (projectIssues.TryGetValue(parameter.Guid, out var issue))
                {
                    AppendIssueSkipReason(log, item, issue);
                }
                else
                {
                    _sharedParameters.Load(document, path, parameter, item.TargetGroup);
                    loaded++;
                    log.AppendLine($"Параметр «{parameter.Name}» загружен в модель.");
                }
            }
            catch (Exception exception)
            {
                hasError = true;
                log.AppendLine($"Не удалось загрузить параметр «{parameter.Name}»: {exception.Message}");
            }

            _progress.Report(new ProgressReport($"«{parameter.Name}»…", i + 1, items.Count));
        }

        log.Append($"Загружено параметров: {loaded}.");
        return log.ToString();
    }

    private static void AppendSkipReason(StringBuilder log, ParameterItemViewModel item)
    {
        var name = item.Parameter.Name;
        log.AppendLine(item.Presence switch
        {
            ParameterPresence.FullyCorrect => $"Параметр «{name}» уже есть в проекте.",
            ParameterPresence.Duplicate => $"Параметр «{name}» дублируется в проекте — загрузка невозможна.",
            _ => $"Параметр «{name}» уже есть в проекте с другим типом данных — загрузка невозможна."
        });
    }

    private static void AppendIssueSkipReason(StringBuilder log, ParameterItemViewModel item, ProjectParameterIssue issue)
    {
        var name = item.Parameter.Name;
        if (issue.Kind == ProjectIssueKind.NameDamaged)
        {
            log.AppendLine($"Не удалось загрузить параметр «{name}»: в проекте есть параметр с тем же GUID, но повреждённым именем — сначала удалите его.");
            return;
        }

        if (issue.Kind == ProjectIssueKind.Renamed)
        {
            log.AppendLine($"Не удалось загрузить параметр «{name}»: в проекте есть параметр с тем же GUID под именем «{issue.ProjectName}» — сначала удалите его или согласуйте имена.");
            return;
        }

        if (issue.Kind == ProjectIssueKind.GuidMismatch)
        {
            log.AppendLine($"Не удалось загрузить параметр «{name}»: в проекте есть общий параметр с тем же именем, но другим GUID — удалите его вручную в «Параметры проекта» и повторите загрузку.");
            return;
        }

        log.AppendLine($"Не удалось загрузить параметр «{name}»: расхождение с ФОП не распознано — проверьте параметр в проекте вручную.");
    }

    private static string EncodingMessage(string issue) => $"{issue} {EncodingInstruction}";

    private static string? NoteFor(
        IReadOnlyDictionary<Guid, ProjectParameterIssue> issues,
        SharedParameterDefinition definition)
    {
        return issues.TryGetValue(definition.Guid, out var issue) ? Describe(issue, definition) : null;
    }

    private static string Describe(ProjectParameterIssue issue, SharedParameterDefinition definition)
    {
        if (issue.Kind == ProjectIssueKind.NameDamaged)
            return "Имя в проекте повреждено (битая кодировка). Удалите параметр и загрузите заново — значения будут потеряны; при необходимости перенесите их через ParameterManager.";

        if (issue.Kind == ProjectIssueKind.Renamed)
            return $"Имя в проекте «{issue.ProjectName}» отличается от имени в ФОП «{definition.Name}» (параметр переименован).";

        if (issue.Kind == ProjectIssueKind.GuidMismatch)
            return "В проекте есть общий параметр с этим именем, но другим GUID. Плагин его не удаляет — удалите вручную в «Параметры проекта» и загрузите заново.";

        return "Расхождение с ФОП не распознано — проверьте параметр в проекте вручную.";
    }
}
