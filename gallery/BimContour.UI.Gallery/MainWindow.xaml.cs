using System.Windows;
using Wpf.Ui.Appearance;

namespace BimContour.UI.Gallery;

/// <summary>
///     The gallery shell: theme and width switches above the component scene.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="MainWindow" /> class.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
    }

    private void OnLightThemeClick(object sender, RoutedEventArgs e)
    {
        ApplyTheme(ApplicationTheme.Light);
    }

    private void OnDarkThemeClick(object sender, RoutedEventArgs e)
    {
        ApplyTheme(ApplicationTheme.Dark);
    }

    private void OnNarrowClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Normal;
        Width = 760;
    }

    private void OnWideClick(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Normal;
        Width = 1200;
    }

    private static void ApplyTheme(ApplicationTheme theme)
    {
        ApplicationThemeManager.Apply(theme);
    }
}
