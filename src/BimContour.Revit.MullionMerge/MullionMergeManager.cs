using Autodesk.Revit.UI;
using BimContour.Revit.MullionMerge.ViewModels;
using BimContour.Revit.MullionMerge.Views;

namespace BimContour.Revit.MullionMerge;

public sealed class MullionMergeManager
{
    private static bool _windowShown;
    private readonly MainViewModel _viewModel;
    private readonly MainView _view;

    public MullionMergeManager(MainViewModel viewModel, MainView view)
    {
        _viewModel = viewModel;
        _view = view;
        _view.DataContext = viewModel;
    }

    public void Run(UIApplication uiApplication)
    {
        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
    }

    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;
        Host.GetService<MullionMergeManager>()._view.PersistGeometry();
    }
}
