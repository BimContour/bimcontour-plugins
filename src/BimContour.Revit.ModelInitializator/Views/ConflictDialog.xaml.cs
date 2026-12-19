using System.Windows;
using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     A small modal dialog that asks how to resolve a name conflict.
/// </summary>
public sealed partial class ConflictDialog : Window
{
    /// <summary>
    ///     The user's choice, valid after the dialog is accepted.
    /// </summary>
    public ConflictResolution Result { get; private set; } = ConflictResolution.Skip;

    /// <summary>
    ///     Creates the dialog for the given object name.
    /// </summary>
    public ConflictDialog(string name)
    {
        InitializeComponent();
        Theme.Apply(this);

        MessageText.Text = $"В модели уже есть объект «{name}». Что сделать?";
    }

    private void OnOverwrite(object sender, RoutedEventArgs e)
    {
        Result = ConflictResolution.Overwrite;
        DialogResult = true;
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        Result = ConflictResolution.Skip;
        DialogResult = true;
    }

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        Result = ConflictResolution.Duplicate;
        DialogResult = true;
    }
}
