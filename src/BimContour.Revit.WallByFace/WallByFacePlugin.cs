using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Ui.Localization;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Ribbon;

namespace BimContour.Revit.WallByFace;

/// <summary>
///     «Элементы по граням» plugin module: loaded by the BimContour.Revit.Host add-in, not registered
///     directly with Revit. The internal module identity is still <c>WallByFace</c>: the folder, the
///     assembly, the settings folder and the licensing slug do not change.
/// </summary>
[UsedImplicitly]
public class WallByFacePlugin : IBimContourPlugin
{
    public string Name => "BimContour.Revit.WallByFace";

    /// <summary>Localized plugin name, single-line: reused as the plugin window title.</summary>
    public static string DisplayName { get; private set; } = "Elements by Faces";

    /// <summary>Localized ribbon button label. DisplayName stays single-line: the window title reuses it.</summary>
    public static string RibbonButtonText { get; private set; } = "Elements\nby faces";

    private static readonly LocalizedText DisplayText = new("Элементы по граням", "Elements by Faces");
    private static readonly LocalizedText ButtonText = new("Элементы\nпо граням", "Elements\nby faces");
    private static readonly LocalizedText ToolTipText = new(
        "Строит стены по граням и профили по кромкам элементов, отобранных фильтром",
        "Builds walls by faces and profile elements by the edges of filtered elements");
    private static readonly LocalizedText DescriptionText = new(
        "Отбирает элементы фильтром (категории и правила по параметрам) и создаёт по ним элементы выбранной категории. Стены — по граням: стена по грани на служебной массе-основе (наклонные грани) или обычная стена снаружи наружной/внутренней/передней/задней/левой/правой грани. Профили — по кромкам: «Желоб» по кромкам крыш, «Краевой выступ» по кромкам перекрытий; «Выступающий профиль» — wall sweep категории «Выступающие профили» по верху стен, по нижним кромкам крыш и трассе ограждений (на вспомогательных стенах-основах). Вкладка «Контур стен» строит по замкнутому контуру отобранных стен такой же контур стен выбранного типоразмера, смещённый внутрь или наружу — встык к грани или от оси исходных стен; исходные стены остаются. Обобщённые модели не создаются.",
        "Selects elements with a filter (categories and parameter rules) and creates elements of the chosen category from them. Walls are built by faces: a face wall on a temporary mass basis (sloped faces) or a regular wall outside the exterior/interior/front/back/left/right face. Gutter is built by roof edges, slab edge by floor edges; the «Выступающий профиль» target creates wall sweeps on wall tops, roof bottom edges and railing paths (on auxiliary host walls). The «Контур стен» tab builds the same wall contour of the chosen wall type along a closed contour of the selected walls, offset inward or outward — flush with the source wall face or from the source wall axis; the source walls stay in the model. No generic models are created.");

    public void OnStartup(UIControlledApplication application)
    {
        Host.Start(application.ControlledApplication);
        CreateRibbon(application);
    }

    public void OnShutdown(UIControlledApplication application)
    {
        WallByFaceManager.PersistGeometryIfShown();

        // The progress window runs on its own thread and must not outlive the session or a hot
        // replacement of this module.
        try
        {
            Host.TryGetService<ProgressWindowService>()?.Close();
        }
        catch
        {
            // Best-effort cleanup: during Revit shutdown the host may already be partially torn down.
        }
    }

    private static void CreateRibbon(UIControlledApplication application)
    {
        var isRussian = application.IsRussian();
        DisplayName = DisplayText.Resolve(isRussian);
        RibbonButtonText = ButtonText.Resolve(isRussian);

        var panel = BimContourPanel.GetOrCreatePanel(application, BimContourGroups.Model.Resolve(isRussian));
        if (BimContourPanel.HasPushButton<StartupCommand>(panel)) return;

        var icons = RibbonIcons.For<StartupCommand>();
        panel.AddPushButton<StartupCommand>(RibbonButtonText)
            .SetImage(icons.Small)
            .SetLargeImage(icons.Large)
            .SetToolTip(ToolTipText.Resolve(isRussian))
            .SetLongDescription(DescriptionText.Resolve(isRussian));
    }
}
