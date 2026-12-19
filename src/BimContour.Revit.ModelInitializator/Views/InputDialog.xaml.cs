using System.Windows;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     A small modal dialog that asks the user for a single line of text.
/// </summary>
public sealed partial class InputDialog : Window
{
    /// <summary>
    ///     The entered text, valid after the dialog is accepted.
    /// </summary>
    public string Value { get; private set; } = string.Empty;

    /// <summary>
    ///     Creates the dialog with the given title, prompt and initial value.
    /// </summary>
    public InputDialog(string title, string prompt, string initialValue)
    {
        InitializeComponent();
        Theme.Apply(this);

        Title = title;
        PromptText.Text = prompt;
        ValueText.Text = initialValue;

        Loaded += (_, _) =>
        {
            ValueText.Focus();
            ValueText.SelectAll();
        };
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Value = ValueText.Text.Trim();
        DialogResult = true;
    }
}
