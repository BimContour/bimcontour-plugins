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
///     Represents the data and commands of the model views tab.
/// </summary>
public sealed partial class ModelViewsViewModel : LibraryViewModel
{
    private readonly ViewBuilder _builder;

    public ModelViewsViewModel(
        JsonSettingsStore<AppSettings> settings,
        TemplateSerializer serializer,
        ViewBuilder builder,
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
        new[] { CoreDefs.TemplateKind.View, CoreDefs.TemplateKind.ViewTemplate };

    protected override CoreDefs.TemplateKind LegacyKind => CoreDefs.TemplateKind.View;

    protected override string EmptySelectionMessage => "Не выбрано ни одного вида.";

    protected override string ItemName => "вид";

    protected override string ItemNamePlural => "видов";

    protected override void LoadOne(
        Document document,
        LibraryItemViewModel item,
        string name,
        bool overwrite,
        StringBuilder log)
    {
        if (item.IsNative)
        {
            var templateId = _native.Load(document, item.FilePath, name, item.Kind, overwrite, out var failureLines);

            if (item.Kind is CoreDefs.TemplateKind.View or CoreDefs.TemplateKind.ViewTemplate)
                log.AppendLine(CreateViewForTemplate(document, templateId, name));
            else
                log.AppendLine($"Вид «{name}» загружен в модель.");

            foreach (var line in failureLines) log.AppendLine(line);
        }
        else
        {
            // No TransactionGroup here: each load is exactly one transaction, so a group would
            // only add overhead. TransactionGroups wrap multi-transaction loads (TemplateFileStore,
            // NativeTemplateStore) where a failure after an inner commit must still roll back.
            using var transaction = new Transaction(document, "ModelInitializator: Load view");
            transaction.Start();
            try
            {
                if (overwrite) DeleteExisting(document, name, item.Kind);
                _builder.Build(document, (CoreDefs.ViewDefinition)item.Template!.Definition, name);
                transaction.Commit();
            }
            catch
            {
                transaction.RollBack();
                throw;
            }

            log.AppendLine($"Вид «{name}» загружен в модель.");
        }
    }

    protected override bool OverwriteActive(Document document, View active, LibraryItemViewModel item)
    {
        if (active is ViewSchedule || active.IsTemplate)
        {
            _notify.Error("Активный вид не является обычным видом.");
            return false;
        }

        if (!_native.OverwriteViewTemplate(document, active.Id, item.FilePath))
        {
            _notify.Info($"У вида «{active.Name}» нет шаблона — обновить нечего.");
            return false;
        }

        return true;
    }

    private string CreateViewForTemplate(Document document, ElementId templateId, string name)
    {
        // One transaction per view; a TransactionGroup would add nothing here.
        using var transaction = new Transaction(document, "ModelInitializator: Create view from template");
        transaction.Start();
        try
        {
            var created = _builder.CreateViewFromTemplate(document, templateId, name);
            transaction.Commit();

            return created is not null
                ? $"Вид «{name}» загружен в модель."
                : $"Шаблон «{name}» загружен, но вид не создан (неподдерживаемый тип или нет уровня).";
        }
        catch
        {
            transaction.RollBack();
            throw;
        }
    }
}
