using System.Collections.Generic;
using System.Linq;
using System.Windows;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ModelInitializator.Views;

/// <summary>
///     A small modal dialog for entering a shared parameter's name, data type and description.
/// </summary>
public sealed partial class SharedParameterDialog : Window
{
    /// <summary>
    ///     The entered name.
    /// </summary>
    public string ParameterName => NameText.Text.Trim();

    /// <summary>
    ///     The selected data type (a canonical ФОП type string, e.g. <c>LENGTH</c>).
    /// </summary>
    public string DataType => (string)TypeCombo.SelectedItem;

    /// <summary>
    ///     The entered description.
    /// </summary>
    public string Description => DescriptionText.Text.Trim();

    /// <summary>
    ///     Creates the dialog for adding a parameter, or for editing one when <paramref name="initialName"/>
    ///     is non-empty.
    /// </summary>
    public SharedParameterDialog(IReadOnlyList<string> dataTypes, string initialName, string initialDataType, string initialDescription)
    {
        InitializeComponent();
        Theme.Apply(this);

        NameText.Text = initialName;
        DescriptionText.Text = initialDescription;
        TypeCombo.ItemsSource = dataTypes;
        TypeCombo.SelectedItem = dataTypes.Contains(initialDataType) ? initialDataType : dataTypes.FirstOrDefault();

        OkButton.IsEnabled = ParameterName.Length > 0;
        NameText.TextChanged += (_, _) => OkButton.IsEnabled = ParameterName.Length > 0;

        Loaded += (_, _) =>
        {
            NameText.Focus();
            NameText.SelectAll();
        };
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
