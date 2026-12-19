using System.Windows;
using System.Windows.Input;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     Finds the window a modal dialog should be owned by: the plugin window of the focused control,
///     or the active WPF window as a fallback. Shared by the tab view models that open the category
///     picker.
/// </summary>
internal static class WindowLocator
{
    public static Window? FindOwner()
    {
        if (Keyboard.FocusedElement is DependencyObject focused)
        {
            var window = Window.GetWindow(focused);
            if (window is not null) return window;
        }

        return Application.Current?.Windows.OfType<Window>().FirstOrDefault(window => window.IsActive);
    }
}
