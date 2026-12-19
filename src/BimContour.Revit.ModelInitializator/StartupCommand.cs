using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.ModelInitializator;

/// <summary>
///     Provides the Revit external command entry point.
/// </summary>
/// <remarks>
///     The click runs the newest dev build of the module when one is deployed: the shared
///     <see cref="HotCommand" /> loader in <c>BimContour.Revit.Ui</c> hot-loads it from the latest
///     versioned deploy folder. In Release, and when this build is already the newest, the
///     command runs itself.
/// </remarks>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public class StartupCommand : HotCommand
{
    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {

        Host.GetService<ModelInitializatorManager>().Run(application);
    }
}
