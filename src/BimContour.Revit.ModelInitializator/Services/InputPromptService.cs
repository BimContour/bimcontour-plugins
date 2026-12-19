using System.Windows;
using BimContour.Revit.ModelInitializator.Views;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Shows a small modal input dialog and returns the entered text, or <see langword="null" /> when
///     the dialog is dismissed.
/// </summary>
public sealed class InputPromptService
{
    /// <summary>
    ///     Prompts the user for a single line of text.
    /// </summary>
    public string? Prompt(string title, string prompt, string initialValue)
    {
        var dialog = new InputDialog(title, prompt, initialValue);
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    /// <summary>
    ///     Shows a yes/no confirmation and returns whether the user confirmed.
    /// </summary>
    public bool Confirm(string message, string title)
        => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
}
