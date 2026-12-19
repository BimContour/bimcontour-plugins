using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace BimContour.UI.Controls;

/// <summary>
///     Represents the small circled «i» marker that keeps explanations out of the window text. The
///     <see cref="Hint" /> opens in a tooltip on hover.
/// </summary>
public partial class InfoHint : UserControl
{
    /// <summary>Identifies the <see cref="Hint" /> dependency property.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(InfoHint), new PropertyMetadata(string.Empty, OnHintChanged));

    /// <summary>
    ///     Initializes a new instance of the <see cref="InfoHint" /> class.
    /// </summary>
    public InfoHint()
    {
        InitializeComponent();
        ApplyHint(string.Empty);
    }

    /// <summary>Gets or sets the explanation shown in the tooltip.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    private static void OnHintChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        if (dependencyObject is InfoHint hint)
        {
            hint.ApplyHint(e.NewValue as string);
        }
    }

    private void ApplyHint(string? text)
    {
        var hint = string.IsNullOrWhiteSpace(text) ? null : text;
        ToolTip = hint is null
            ? null
            : new ToolTip
            {
                Content = new TextBlock
                {
                    Text = hint,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 620
                }
            };
        AutomationProperties.SetHelpText(this, hint ?? string.Empty);
    }
}
