using BimContour.Revit.ModelInitializator.Core.Conflicts;
using BimContour.Revit.ModelInitializator.Views;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Asks the user how to resolve a name conflict and returns their choice, or <see langword="null" />
///     when the dialog is dismissed.
/// </summary>
public sealed class ConflictDialogService
{
    /// <summary>
    ///     Shows the conflict dialog for the given object name.
    /// </summary>
    public ConflictResolution? Prompt(string name)
    {
        var dialog = new ConflictDialog(name);
        return dialog.ShowDialog() == true ? dialog.Result : (ConflictResolution?)null;
    }
}
