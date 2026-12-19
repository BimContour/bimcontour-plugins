using System.Windows;
using Wpf.Ui.Appearance;

namespace BimContour.UI.Gallery;

/// <summary>
///     The WPF application that hosts the BimContour.UI component gallery.
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        ApplicationThemeManager.Apply(ApplicationTheme.Light);
        base.OnStartup(e);
    }
}
