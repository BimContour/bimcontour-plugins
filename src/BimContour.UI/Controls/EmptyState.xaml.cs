using System.Windows;
using System.Windows.Controls;

namespace BimContour.UI.Controls;

/// <summary>
///     Represents the empty state of a table: a centred hint over the grid that lets clicks through
///     and appears only while <see cref="IsEmpty" /> is set.
/// </summary>
public partial class EmptyState : UserControl
{
    /// <summary>Identifies the <see cref="IsEmpty" /> dependency property.</summary>
    public static readonly DependencyProperty IsEmptyProperty = DependencyProperty.Register(
        nameof(IsEmpty), typeof(bool), typeof(EmptyState), new PropertyMetadata(false));

    /// <summary>Identifies the <see cref="Message" /> dependency property.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(EmptyState), new PropertyMetadata(string.Empty));

    /// <summary>
    ///     Initializes a new instance of the <see cref="EmptyState" /> class.
    /// </summary>
    public EmptyState()
    {
        InitializeComponent();
    }

    /// <summary>Gets or sets a value indicating whether the empty state is shown.</summary>
    public bool IsEmpty
    {
        get => (bool)GetValue(IsEmptyProperty);
        set => SetValue(IsEmptyProperty, value);
    }

    /// <summary>Gets or sets the hint shown in the empty state.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
