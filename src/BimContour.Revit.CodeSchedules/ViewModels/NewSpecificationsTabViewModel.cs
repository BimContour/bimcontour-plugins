using System.Windows.Media;
using BimContour.Revit.Ui.ViewModels;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Base of a tab of the «Новые спецификации» page: a title and icon for the tab strip, and an
///     optional close button (only the article specification tabs close).
/// </summary>
public abstract class NewSpecificationsTabViewModel : StatusViewModelBase
{
    /// <summary>The tab title.</summary>
    public abstract string Title { get; }

    /// <summary>The optional tab icon.</summary>
    public virtual ImageSource? Icon => null;

    /// <summary>Whether the tab can be closed by the user.</summary>
    public virtual bool IsClosable => false;

    /// <summary>
    ///     Whether the tab is enabled. The matrix and the check views are disabled until the model
    ///     is loaded; the tab strip binds this property (not <c>IsEnabled</c>, which those view
    ///     models own as a changeable property).
    /// </summary>
    public virtual bool IsTabEnabled => true;
}
