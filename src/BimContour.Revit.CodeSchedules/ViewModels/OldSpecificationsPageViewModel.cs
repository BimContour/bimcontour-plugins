using System.Windows.Media;
using Autodesk.Revit.UI;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     The «Старые спецификации» page: the plugin's original five tabs, unchanged. It owns the tab
///     view models and the tab-change refresh hooks that used to live in <see cref="MainViewModel" />.
/// </summary>
public sealed partial class OldSpecificationsPageViewModel : ObservableObject
{
    /// <summary>
    ///     The index of the «Спецификации категорий» tab; entering it rebuilds the category table.
    /// </summary>
    public const int CategorySchedulesTabIndex = 1;

    /// <summary>The index of the «Виды проверки» tab; entering it refreshes the table.</summary>
    public const int CheckViewsTabIndex = 3;

    /// <summary>The index of the «Виды проверки по значениям» tab; entering it refreshes the table.</summary>
    public const int ValueCheckViewsTabIndex = 4;

    [ObservableProperty] private int _selectedTabIndex;

    public OldSpecificationsPageViewModel(
        PositionsTabViewModel positions,
        CategorySchedulesTabViewModel categorySchedules,
        SettingsTabViewModel settings,
        CheckViewsTabViewModel checkViews,
        CheckValueViewsTabViewModel valueCheckViews)
    {
        Positions = positions;
        CategorySchedules = categorySchedules;
        Settings = settings;
        CheckViews = checkViews;
        CheckValueViews = valueCheckViews;
    }

    /// <summary>The page title in the left navigation.</summary>
    public string Title => "Старые спецификации";

    /// <summary>The page icon in the left navigation.</summary>
    public ImageSource? Icon { get; } = PageIcons.Load("TabMain16.png");

    public PositionsTabViewModel Positions { get; }

    public CategorySchedulesTabViewModel CategorySchedules { get; }

    public SettingsTabViewModel Settings { get; }

    public CheckViewsTabViewModel CheckViews { get; }

    public CheckValueViewsTabViewModel CheckValueViews { get; }

    /// <summary>Binds the tab view models to the active document.</summary>
    public void Initialize(UIApplication uiApplication)
    {
        Positions.Initialize(uiApplication);
        Settings.Initialize();
        CategorySchedules.Attach(uiApplication);
        CheckViews.Attach(uiApplication);
        CheckValueViews.Attach(uiApplication);

        // The tab-change event only fires on switching; a window reopened on this tab refreshes
        // the table explicitly.
        if (SelectedTabIndex == CategorySchedulesTabIndex) CategorySchedules.RefreshFromPositionsTab();
        if (SelectedTabIndex == CheckViewsTabIndex) CheckViews.RefreshFromPositionsTab();
        if (SelectedTabIndex == ValueCheckViewsTabIndex) CheckValueViews.RefreshFromPositionsTab();
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        if (value == CategorySchedulesTabIndex) CategorySchedules.RefreshFromPositionsTab();
        if (value == CheckViewsTabIndex) CheckViews.RefreshFromPositionsTab();
        if (value == ValueCheckViewsTabIndex) CheckValueViews.RefreshFromPositionsTab();
    }
}
