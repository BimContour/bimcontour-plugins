using System.Windows.Threading;
using BimContour.Revit.ModelInitializator.Views;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Shows user-facing notifications via a custom window whose message is selectable, so the
///     user can copy error text. Shows the window on the WPF dispatcher regardless of the calling
///     thread (Revit external events run outside the window's dispatcher).
/// </summary>
public sealed class NotificationService
{
    private readonly Dispatcher _dispatcher;

    public NotificationService()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    /// <summary>
    ///     Shows an informational notification.
    /// </summary>
    public void Info(string message) => Show(message, isError: false);

    /// <summary>
    ///     Shows an error notification.
    /// </summary>
    public void Error(string message) => Show(message, isError: true);

    private void Show(string message, bool isError) =>
        _dispatcher.InvokeIfNeeded(() => ShowCore(message, isError));

    private static void ShowCore(string message, bool isError)
    {
        var window = new NotificationView(message, isError);
        window.ShowDialog();
    }
}
