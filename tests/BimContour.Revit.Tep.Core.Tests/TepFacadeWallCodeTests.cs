using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Фасад надземной части: стены и панели витража с кодом 11.0 участвуют в контуре ГНС; правило
///     отбора кодов одно для Core и Revit-слоя (по нему решается и чтение геометрии панели витража).
/// </summary>
public sealed class TepFacadeWallCodeTests
{
    [Test]
    public async Task Filter_DefaultSettings_IncludesFacadeCodes()
    {
        var settings = new TepSettings();

        await Assert.That(TepWallCodeFilter.IsIncluded("11.01.03.01.04", 1, settings)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("11.02.01.03", 5, settings)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("11.0", 1, settings)).IsTrue();
    }

    [Test]
    public async Task Filter_DefaultSettings_RejectsNonFacadeCodes()
    {
        var settings = new TepSettings();

        // «11.2» не начинается на «11.0» — в фасад надземной части не входит; «09.02» — перегородки.
        await Assert.That(TepWallCodeFilter.IsIncluded("11.2", 1, settings)).IsFalse();
        await Assert.That(TepWallCodeFilter.IsIncluded("09.02", 1, settings)).IsFalse();
        await Assert.That(TepWallCodeFilter.IsIncluded("08.01.03", 1, settings)).IsFalse();
    }

    [Test]
    public async Task Filter_ExcludedPrefixHasPriorityOverInclude()
    {
        var settings = new TepSettings { ExcludedWallCodePrefixes = new List<string> { "11.01" } };

        await Assert.That(TepWallCodeFilter.IsIncluded("11.01.03.01.04", 1, settings)).IsFalse();
        await Assert.That(TepWallCodeFilter.IsIncluded("11.02.01.03", 1, settings)).IsTrue();
    }

    [Test]
    public async Task Filter_EmptyCode_ExcludedWithIncludeListAndAllowedWithoutFilter()
    {
        var settings = new TepSettings();
        await Assert.That(TepWallCodeFilter.IsIncluded(null, 1, settings)).IsFalse();
        await Assert.That(TepWallCodeFilter.IsIncluded("   ", 1, settings)).IsFalse();

        // Пустой список префиксов — без фильтра по кодам, но исключения («09.») продолжают действовать.
        var noFilter = new TepSettings { AboveGroundWallTypeCodes = new List<string>() };
        await Assert.That(TepWallCodeFilter.IsIncluded(null, 1, noFilter)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("11.01.03", 1, noFilter)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("09.02", 1, noFilter)).IsFalse();
    }

    [Test]
    public async Task Filter_UndergroundFloor_UsesUndergroundCodes()
    {
        var settings = new TepSettings();

        await Assert.That(TepWallCodeFilter.IsIncluded("08.01.03", -1, settings)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("11.01.03", -1, settings)).IsFalse();

        // Этаж 0 и положительные — надземная часть: там действуют коды фасада.
        await Assert.That(TepWallCodeFilter.IsIncluded("11.01.03", 0, settings)).IsTrue();
        await Assert.That(TepWallCodeFilter.IsIncluded("08.01.03", 0, settings)).IsFalse();
    }

    [Test]
    public async Task Settings_DefaultFacadeCodes_AreElevenDotZero()
    {
        var settings = new TepSettings();

        await Assert.That(settings.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.0" });
        await Assert.That(settings.Clone().AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.0" });
    }

    [Test]
    public async Task Settings_Normalize_MigratesOldDefaultElevenDot()
    {
        var settings = new TepSettings { AboveGroundWallTypeCodes = new List<string> { "11." } };

        settings.Normalize();

        await Assert.That(settings.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.0" });
    }

    [Test]
    public async Task Settings_Normalize_KeepsUserFacadeCodes()
    {
        var settings = new TepSettings { AboveGroundWallTypeCodes = new List<string> { " 11.01 ", "11.02" } };

        settings.Normalize();

        await Assert.That(settings.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.01", "11.02" });

        var single = new TepSettings { AboveGroundWallTypeCodes = new List<string> { "11.01" } };
        single.Normalize();
        await Assert.That(single.AboveGroundWallTypeCodes).IsEquivalentTo(new[] { "11.01" });
    }

    [Test]
    public async Task Contour_IncludesCurtainPanelWithFacadeCode()
    {
        TepModelSnapshot snapshot = FacadeModel("11.01.03.01.04");
        var context = new TepCalculationContext(snapshot, new TepSettings(), Array.Empty<string>());

        TepFloorContour contour = context.Geometry.GetContour(1);

        await Assert.That(contour.HasValue).IsTrue();
        // 4 стены-кольца + панель витража; перегородка 09.02 в контур не входит (исключаемые коды).
        await Assert.That(contour.WallCount).IsEqualTo(5);
        await Assert.That(contour.SourceElements.Count).IsEqualTo(6);
        await Assert.That(contour.SourceElements.Any(element =>
            element.ElementId == 100 && element.Kind == TepElementKind.CurtainPanel)).IsTrue();
        await Assert.That(contour.WallTypeCodes.Single(code => code.Code == "11.01.03.01.04").Count).IsEqualTo(5);
        // Панель лежит на полосе стены — объединение контура не расширяется.
        await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(100d);
        await Assert.That(Math.Round(contour.PerimeterMeters, 2)).IsEqualTo(40d);
    }

    [Test]
    public async Task Contour_ExcludesCurtainPanelWithNonFacadeCode()
    {
        foreach (string panelCode in new[] { "09.02", "11.2" })
        {
            TepModelSnapshot snapshot = FacadeModel(panelCode);
            var context = new TepCalculationContext(snapshot, new TepSettings(), Array.Empty<string>());

            TepFloorContour contour = context.Geometry.GetContour(1);

            await Assert.That(contour.WallCount).IsEqualTo(4);
            await Assert.That(contour.SourceElements.Any(element => element.ElementId == 100)).IsFalse();
            await Assert.That(contour.WallTypeCodes.Any(code => code.Code == panelCode)).IsFalse();
            await Assert.That(Math.Round(contour.AreaSquareMeters, 2)).IsEqualTo(100d);
        }
    }

    /// <summary>
    ///     Снимок модели: плита 10×10, стены-кольцо фасада и панель витража с заданным кодом (полоса на
    ///     полосе нижней стены — контур от неё не расширяется).
    /// </summary>
    private static TepModelSnapshot FacadeModel(string panelCode)
    {
        TepModelSnapshot model = TepFloorGeometryTests.Model();
        var elements = new List<TepElementRecord>(model.Elements)
        {
            SnapshotFactory.Element(
                "Панели витража",
                1,
                TepElementKind.CurtainPanel,
                footprint: PolygonFactory.Rect(0, 0, 10, 0.05),
                elementId: 100,
                typeCode: panelCode)
        };
        return PolygonFactory.Snapshot(model.Levels, elements, model.Documents);
    }
}
