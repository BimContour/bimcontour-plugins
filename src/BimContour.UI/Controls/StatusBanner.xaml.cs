using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BimContour.UI.State;

namespace BimContour.UI.Controls;

/// <summary>
///     Represents the notification banner with a tinted card, an accent rail and a read-only
///     selectable message. The <see cref="State" /> property is the renderer-neutral equivalent of
///     the error and busy flags for non-WPF renderers.
/// </summary>
public partial class StatusBanner : UserControl
{
    /// <summary>Identifies the <see cref="Message" /> dependency property.</summary>
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(StatusBanner), new PropertyMetadata(string.Empty, OnStateInputChanged));

    /// <summary>Identifies the <see cref="IsError" /> dependency property.</summary>
    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError), typeof(bool), typeof(StatusBanner), new PropertyMetadata(false, OnStateInputChanged));

    /// <summary>Identifies the <see cref="IsBusy" /> dependency property.</summary>
    public static readonly DependencyProperty IsBusyProperty = DependencyProperty.Register(
        nameof(IsBusy), typeof(bool), typeof(StatusBanner), new PropertyMetadata(false, OnStateInputChanged));

    /// <summary>Identifies the <see cref="IconSource" /> dependency property.</summary>
    public static readonly DependencyProperty IconSourceProperty = DependencyProperty.Register(
        nameof(IconSource), typeof(ImageSource), typeof(StatusBanner), new PropertyMetadata(null));

    /// <summary>Identifies the <see cref="IsAnimated" /> dependency property.</summary>
    public static readonly DependencyProperty IsAnimatedProperty = DependencyProperty.Register(
        nameof(IsAnimated), typeof(bool), typeof(StatusBanner), new PropertyMetadata(true));

    private static readonly DependencyPropertyKey StatePropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(State), typeof(StatusKind), typeof(StatusBanner), new PropertyMetadata(StatusKind.Empty));

    /// <summary>Identifies the read-only <see cref="State" /> dependency property.</summary>
    public static readonly DependencyProperty StateProperty = StatePropertyKey.DependencyProperty;

    /// <summary>
    ///     Initializes a new instance of the <see cref="StatusBanner" /> class.
    /// </summary>
    public StatusBanner()
    {
        InitializeComponent();
        UpdateState();
    }

    /// <summary>Gets or sets the message shown in the banner.</summary>
    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the message reports an error.</summary>
    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether an operation is running.</summary>
    public bool IsBusy
    {
        get => (bool)GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    /// <summary>Gets or sets the error icon; the plugin supplies it from its own resources.</summary>
    public ImageSource? IconSource
    {
        get => (ImageSource?)GetValue(IconSourceProperty);
        set => SetValue(IconSourceProperty, value);
    }

    /// <summary>Gets or sets a value indicating whether the busy indicator rotates.</summary>
    /// <remarks>Set to <see langword="false" /> to render a static busy state or to respect reduced motion.</remarks>
    public bool IsAnimated
    {
        get => (bool)GetValue(IsAnimatedProperty);
        set => SetValue(IsAnimatedProperty, value);
    }

    /// <summary>Gets the derived visual state of the banner.</summary>
    public StatusKind State
    {
        get => (StatusKind)GetValue(StateProperty);
        private set => SetValue(StatePropertyKey, value);
    }

    private static void OnStateInputChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
    {
        if (dependencyObject is StatusBanner banner)
        {
            banner.UpdateState();
        }
    }

    private void UpdateState()
    {
        State = StatusBannerState.From(Message, IsError, IsBusy).Kind;
    }
}
