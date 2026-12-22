using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.CurtainWallRounding;

/// <summary>Provides the Revit external command entry point of the module.</summary>
/// <remarks>
///     The click runs the newest dev build of the module when one is deployed: the shared
///     <see cref="HotCommand" /> loader in <c>BimContour.Revit.Platform</c> hot-loads it from the
///     latest versioned deploy folder. In Release, and when this build is already the newest, the
///     command runs itself.
/// </remarks>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public class StartupCommand : HotCommand
{
    /// <inheritdoc />
    protected override void RunOwn(UIApplication application)
    {
        CurtainWallRoundingPlugin.ApplyLanguage(application.Application.Language == LanguageType.Russian);
        Host.GetService<Lazy<CurtainWallRoundingManager>>().Value.Run(application);
    }
}
