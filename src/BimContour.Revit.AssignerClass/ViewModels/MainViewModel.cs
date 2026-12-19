using System.Windows.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Represents the data and commands for the class assigner window: the six tab view models
///     (the «Справочники» and «Коды» tabs share one) and the shared instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The index of the «Предпросмотр» tab; a completed AI run switches to it.</summary>
    public const int PreviewTabIndex = 5;

    /// <summary>The index of the «Коды» tab; switching to it pulls the edited rows into the tree.</summary>
    public const int CodesTabIndex = 1;

    private readonly DocumentIdentityTracker _previewDocument = new();
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    [ObservableProperty] private int _selectedTabIndex;

    /// <summary>
    ///     Creates the window view model with its tab view models.
    /// </summary>
    public MainViewModel(
        CodesLibraryTabViewModel codesLibrary,
        PositionsTabViewModel positions,
        ProjectContextTabViewModel projectContext,
        SelectionTabViewModel selection,
        PreviewTabViewModel preview,
        SettingsTabViewModel settings,
        AssignmentPipelineService pipeline,
        InstructionManager instruction)
        : base(instruction)
    {
        CodesLibrary = codesLibrary;
        Positions = positions;
        ProjectContext = projectContext;
        Selection = selection;
        Preview = preview;
        Settings = settings;

        // The pipeline is a process-wide singleton, so the subscription lives as long as the host.
        // A finished run (success or error) always brings its outcome to the preview tab.
        pipeline.Completed += OnAssignmentCompleted;

        // A write changes the model, so the selection snapshot is stale: the tab is rebuilt with
        // the new type codes while the checked elements stay checked.
        preview.WriteCompleted += OnWriteCompleted;
    }

    public CodesLibraryTabViewModel CodesLibrary { get; }

    public PositionsTabViewModel Positions { get; }

    public ProjectContextTabViewModel ProjectContext { get; }

    public SelectionTabViewModel Selection { get; }

    public PreviewTabViewModel Preview { get; }

    public SettingsTabViewModel Settings { get; }

    /// <summary>
    ///     Binds the window to the active document.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        CodesLibrary.Initialize(uiApplication);
        Positions.Initialize(uiApplication);

        // The project context is per document: the tab resets its list when the document changed
        // since the previous open.
        ProjectContext.Initialize(uiApplication);

        // The selection tab binds to the active document and collects its snapshot on demand.
        Selection.Initialize(uiApplication);

        // The preview holds the last run's result: another document starts with an empty tab,
        // while reopening the window on the same document keeps the result visible.
        Preview.Initialize(uiApplication);
        if (_previewDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            Preview.Reset();

        // Settings are application-scoped (not per document), so the form is refilled from the
        // store on every open; a document switch does not touch them.
        Settings.Initialize();
    }

    /// <summary>
    ///     Opening the «Коды» tab pulls the rows edited on «Справочники» into the tree, so the two
    ///     tabs never diverge; invalid rows are reported by the shared status bar.
    /// </summary>
    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == CodesTabIndex) CodesLibrary.TrySyncFromEditor();
    }

    private void OnAssignmentCompleted(AssignmentRunResult result) => _dispatcher.InvokeIfNeeded(() =>
    {
        // The run belongs to the document of the collected snapshot; remember it so reopening the
        // window does not discard a result the user has just received.
        _previewDocument.Remember(Selection.SourceDocumentKey);
        SelectedTabIndex = PreviewTabIndex;
    });

    private void OnWriteCompleted()
    {
        // The codes in the model changed, so the «Выбор» table shows stale values; the refresh
        // recollects it and keeps the checked elements checked.
        Selection.RefreshPreservingSelection();
    }
}
