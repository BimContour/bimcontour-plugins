using System.Windows;
using BimContour.Revit.Ui.Appearance;

namespace BimContour.Revit.ParameterValidator.Views;

/// <summary>
///     A modal notification window. The message is a read-only text box, so the user can select and
///     copy error text.
/// </summary>
public sealed partial class NotificationView : Window
{
    /// <summary>
    ///     Creates the window for the given message.
    /// </summary>
    public NotificationView(string message, bool isError)
    {
        InitializeComponent();
        Theme.Apply(this);

        Title = ParameterValidatorPlugin.DisplayName;
        MessageText.Text = message;
        CaptionText.Text = isError ? "Ошибка" : "Уведомление";
        CaptionText.SetResourceReference(
            System.Windows.Controls.TextBlock.ForegroundProperty,
            isError ? "SystemFillColorCriticalBrush" : "TextFillColorPrimaryBrush");
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
