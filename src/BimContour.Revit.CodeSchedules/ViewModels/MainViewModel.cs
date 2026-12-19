using System.Collections.Generic;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.ViewModels;
using BimContour.Revit.Ui.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Represents the plugin window: the page workspace (the vertical «Страницы» navigation) and
///     the shared instruction opener. Each page owns its own tab view models; this view model only
///     selects a page and initializes them for the active document.
/// </summary>
public sealed partial class MainViewModel : PluginMainViewModelBase
{
    [ObservableProperty] private object? _selectedPage;

    public MainViewModel(
        OldSpecificationsPageViewModel oldSpecifications,
        NewSpecificationsPageViewModel newSpecifications,
        InstructionManager instruction)
        : base(instruction)
    {
        OldSpecifications = oldSpecifications;
        NewSpecifications = newSpecifications;
        Pages = new object[] { oldSpecifications, newSpecifications };
        SelectedPage = oldSpecifications;
    }

    /// <summary>The page view models shown in the left navigation.</summary>
    public IReadOnlyList<object> Pages { get; }

    public OldSpecificationsPageViewModel OldSpecifications { get; }

    public NewSpecificationsPageViewModel NewSpecifications { get; }

    /// <summary>Binds the page view models to the active document.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        OldSpecifications.Initialize(uiApplication);
        NewSpecifications.Initialize(uiApplication);
        SelectedPage ??= Pages[0];
    }

    /// <summary>Stops the plugin's Revit event subscriptions when Revit shuts down.</summary>
    public void Detach() => NewSpecifications.Detach();
}
