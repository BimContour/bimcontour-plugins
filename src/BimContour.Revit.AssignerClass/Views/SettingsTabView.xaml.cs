using System.ComponentModel;
using System.IO;
using System.Windows;
using BimContour.Revit.AssignerClass.ViewModels;
using WinForms = System.Windows.Forms;

namespace BimContour.Revit.AssignerClass.Views;

/// <summary>
///     The «Настройки» tab. The view owns the folder picker (WinForms) and keeps the PasswordBox in
///     sync with the view model, since a PasswordBox cannot bind.
/// </summary>
public sealed partial class SettingsTabView
{
    private SettingsTabViewModel? _viewModel;
    private bool _syncingPassword;

    public SettingsTabView()
    {
        InitializeComponent();

        // MainView assigns the tab's DataContext after construction, so this event carries the
        // view model in.
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.BrowseLibraryPathRequested -= OnBrowseLibraryPathRequested;
        }

        _viewModel = e.NewValue as SettingsTabViewModel;

        if (_viewModel is null) return;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.BrowseLibraryPathRequested += OnBrowseLibraryPathRequested;
        SyncPasswordFromViewModel();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsTabViewModel.AiApiKey)) SyncPasswordFromViewModel();
    }

    private void SyncPasswordFromViewModel()
    {
        if (_viewModel is null || ApiKeyBox.Password == _viewModel.AiApiKey) return;

        // The guard keeps the assignment from bouncing back through PasswordChanged.
        _syncingPassword = true;
        ApiKeyBox.Password = _viewModel.AiApiKey;
        _syncingPassword = false;
    }

    private void OnApiKeyPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_syncingPassword || _viewModel is null) return;

        _viewModel.AiApiKey = ApiKeyBox.Password;
    }

    private void OnBrowseLibraryPathRequested(object? sender, EventArgs e)
    {
        if (_viewModel is null) return;

        using var dialog = new WinForms.FolderBrowserDialog
        {
            Description = "Выберите каталог библиотеки AssignerClass"
        };

        var current = _viewModel.LibraryPath?.Trim();
        if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
            dialog.SelectedPath = current;
        else if (Directory.Exists(AppSettings.DefaultLibraryPath))
            dialog.SelectedPath = AppSettings.DefaultLibraryPath;

        if (dialog.ShowDialog() == WinForms.DialogResult.OK)
            _viewModel.LibraryPath = dialog.SelectedPath ?? string.Empty;
    }
}
