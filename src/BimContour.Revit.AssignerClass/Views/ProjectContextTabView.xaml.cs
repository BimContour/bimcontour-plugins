using System.Windows.Input;
using BimContour.Revit.AssignerClass.ViewModels;

namespace BimContour.Revit.AssignerClass.Views;

/// <summary>
///     The «Контекст проекта» tab: the documentation files of the active document, the content of the
///     selected file and the shared «Контексты моделей» folder.
/// </summary>
public sealed partial class ProjectContextTabView
{
    public ProjectContextTabView()
    {
        InitializeComponent();
    }

    private void OnFilesListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ProjectContextTabViewModel { SelectedFile: not null } viewModel)
            viewModel.OpenFileCommand.Execute(null);
    }

    private void OnModelContextsListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ProjectContextTabViewModel { SelectedModelContext: not null } viewModel)
            viewModel.AttachModelContextCommand.Execute(null);
    }
}
