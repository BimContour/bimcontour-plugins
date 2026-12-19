using System.Text;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.ModelInitializator.Core.Serialization;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands of the schedules tab.
/// </summary>
public sealed partial class SchedulesViewModel : LibraryViewModel
{
    private readonly ScheduleBuilder _builder;

    public SchedulesViewModel(
        JsonSettingsStore<AppSettings> settings,
        TemplateSerializer serializer,
        ScheduleBuilder builder,
        ProjectBrowserSource browser,
        ConflictDialogService conflicts,
        NativeTemplateStore native,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        NotificationService notify,
        LibraryEvents libraryEvents,
        InputPromptService input)
        : base(settings, serializer, browser, conflicts, native, revit, progress, notify, libraryEvents, input)
    {
        _builder = builder;
    }

    protected override IReadOnlyList<CoreDefs.TemplateKind> Kinds { get; } =
        new[] { CoreDefs.TemplateKind.Schedule };

    protected override CoreDefs.TemplateKind LegacyKind => CoreDefs.TemplateKind.Schedule;

    protected override string EmptySelectionMessage => "Не выбрано ни одной спецификации.";

    protected override string ItemName => "спецификация";

    protected override string ItemNamePlural => "спецификаций";

    protected override void LoadOne(
        Document document,
        LibraryItemViewModel item,
        string name,
        bool overwrite,
        StringBuilder log)
    {
        IReadOnlyList<string> failureLines = Array.Empty<string>();
        if (item.IsNative)
        {
            _native.Load(document, item.FilePath, name, item.Kind, overwrite, out failureLines);
        }
        else
        {
            using var transaction = new Transaction(document, "ModelInitializator: Load schedule");
            transaction.Start();
            try
            {
                if (overwrite) DeleteExisting(document, name, item.Kind);
                _builder.Build(document, (CoreDefs.ScheduleDefinition)item.Template!.Definition, name);
                transaction.Commit();
            }
            catch
            {
                transaction.RollBack();
                throw;
            }
        }

        log.AppendLine($"Спецификация «{name}» загружена в модель.");
        foreach (var line in failureLines) log.AppendLine(line);
    }

    protected override bool OverwriteActive(Document document, View active, LibraryItemViewModel item)
    {
        if (active is not ViewSchedule)
        {
            _notify.Error("Активный вид не является спецификацией.");
            return false;
        }

        _native.OverwriteSchedule(document, active.Id, item.FilePath);
        return true;
    }
}
