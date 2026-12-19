using BimContour.Revit.ParameterValidator.Views;

namespace BimContour.Revit.ParameterValidator.ViewModels;

/// <summary>
///     Shows user-facing notifications. The callers already run on the window's dispatcher: the
///     view models wrap the call into <c>InvokeIfNeeded</c>, and the notification always follows
///     <c>ProgressWindowService.Close()</c>, so a modal dialog cannot block the busy Revit thread
///     behind the progress window.
/// </summary>
internal static class Notifications
{
    public static void ShowError(string message) => new NotificationView(message, isError: true).ShowDialog();
}
