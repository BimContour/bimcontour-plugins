using System.Windows;
using System.Windows.Controls;

namespace BimContour.UI.Controls;

/// <summary>
///     Represents the titled card used for workflow steps. The title and hint form the header;
///     the card body is set through <see cref="Body" />.
/// </summary>
public partial class StepCard : UserControl
{
    /// <summary>Identifies the <see cref="Title" /> dependency property.</summary>
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>Identifies the <see cref="Hint" /> dependency property.</summary>
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(StepCard), new PropertyMetadata(string.Empty));

    /// <summary>Identifies the <see cref="Body" /> dependency property.</summary>
    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(object), typeof(StepCard), new PropertyMetadata(null));

    /// <summary>
    ///     Initializes a new instance of the <see cref="StepCard" /> class.
    /// </summary>
    public StepCard()
    {
        InitializeComponent();
    }

    /// <summary>Gets or sets the step title.</summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Gets or sets the step hint shown next to the title.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>Gets or sets the card body.</summary>
    public object? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }
}
