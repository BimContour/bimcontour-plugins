using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.Ui.HotReload;

namespace BimContour.Revit.ElementVolume;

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

        // Тексты окна берутся из языка сессии. Обычный старт задаёт его в OnStartup;
        // команда, запущенная напрямую через Add-In Manager, этот старт ещё не выполняла.
        ElementVolumeText.UseLanguage(application.Application.Language == LanguageType.Russian);

        Host.GetService<ElementVolumeManager>().Run(application);
    }
}
