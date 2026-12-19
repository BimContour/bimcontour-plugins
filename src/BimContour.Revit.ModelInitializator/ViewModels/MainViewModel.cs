using Autodesk.Revit.DB;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.ModelInitializator.ViewModels;

/// <summary>
///     Represents the data and commands for the initializer window.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>
    ///     Creates the window view model with its tab view models.
    /// </summary>
    public MainViewModel(
        ModelViewsViewModel modelViews,
        SchedulesViewModel schedules,
        TemplateFilesViewModel templateFiles,
        SaveViewModel save,
        SettingsViewModel settings,
        ParametersViewModel parameters,
        InstructionManager instruction)
        : base(instruction)
    {
        ModelViews = modelViews;
        Schedules = schedules;
        TemplateFiles = templateFiles;
        Save = save;
        Settings = settings;
        Parameters = parameters;
    }

    public ModelViewsViewModel ModelViews { get; }

    public SchedulesViewModel Schedules { get; }

    public TemplateFilesViewModel TemplateFiles { get; }

    public SaveViewModel Save { get; }

    public SettingsViewModel Settings { get; }

    public ParametersViewModel Parameters { get; }

    /// <summary>
    ///     Binds the tab view models to the active document.
    /// </summary>
    public void Initialize(Document document)
    {
        ModelViews.Initialize(document);
        Schedules.Initialize(document);
        TemplateFiles.Initialize(document);
        Save.Initialize(document);
        Parameters.Initialize(document);
    }
}
