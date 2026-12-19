using System.Windows.Controls;
using System.Windows.Input;

namespace BimContour.Revit.Cutoff.Views;

/// <summary>The «Главное» tab: all five pipeline steps — room heights, 3D volumes, levels, both cutoffs.</summary>
public sealed partial class MainTabView : UserControl
{
    /// <summary>Creates the view.</summary>
    public MainTabView()
    {
        InitializeComponent();
    }

    /// <summary>Переключает чекбокс этажа с первого клика, не дожидаясь выбора строки.</summary>
    private void OnLevelsGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => CheckBoxClick.ToggleFromEvent(e);
}
