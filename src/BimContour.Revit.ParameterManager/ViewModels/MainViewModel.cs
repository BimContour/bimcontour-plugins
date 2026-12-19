using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.ParameterManager.ViewModels;

/// <summary>
///     Represents the data and commands for the plugin window: the tab view models and the shared
///     instruction opener.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    /// <summary>The index of the «Результаты» tab; a completed transfer switches to it.</summary>
    public const int ResultsTabIndex = 2;

    private readonly DocumentIdentityTracker _resultsDocument = new();

    [ObservableProperty] private int _selectedTabIndex;

    public MainViewModel(
        TransferViewModel transfer,
        PresetsViewModel presets,
        ResultsViewModel results,
        InstructionManager instruction)
        : base(instruction)
    {
        Transfer = transfer;
        Presets = presets;
        Results = results;

        presets.PresetActivated += operation =>
        {
            Transfer.ApplyOperation(operation);
            SelectedTabIndex = 0;
        };

        transfer.TransferCompleted += result =>
        {
            Results.Show(result);
            // The results remember their document; sync it so the next Initialize does not reset
            // a run made after the document was switched while the window stayed open.
            _resultsDocument.Remember(Results.SourceDocumentKey);
            SelectedTabIndex = ResultsTabIndex;
        };
    }

    public TransferViewModel Transfer { get; }

    public PresetsViewModel Presets { get; }

    public ResultsViewModel Results { get; }

    /// <summary>
    ///     Binds the tab view models to the active document.
    /// </summary>
    public void Initialize(UIApplication uiApplication)
    {
        // The selection command needs the current UI application; the rows themselves survive an
        // ordinary reopen and are cleared only when the document actually changes below.
        Results.Attach(uiApplication);

        // Results belong to the document that produced them: another document starts with an empty
        // table and cleared filters, while reopening the window keeps the last run visible.
        if (_resultsDocument.HasChanged(uiApplication.ActiveUIDocument?.Document))
            Results.Reset();

        Transfer.Initialize(uiApplication);
        Presets.Initialize();
    }
}
