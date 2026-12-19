using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     Выбор метода расчёта у позиции: сохранение выбора в настройках и применение выбранного метода
///     калькулятором (у позиций 6 и 7 — стена по плите КР против контура ГНС).
/// </summary>
public sealed class TepMethodSelectionTests
{
    private const string PerimeterAbove = "perimeter-above-ground";
    private const string PerimeterUnderground = "perimeter-underground";

    [Test]
    public async Task SetSelectedMethod_AddsReplacesAndRemovesChoice()
    {
        var settings = new TepSettings();

        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.FootprintPerimeterAbove);
        await Assert.That(settings.GetSelectedMethod(PerimeterAbove))
            .IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterAbove);

        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);
        await Assert.That(settings.GetSelectedMethod(PerimeterAbove))
            .IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);

        // Выбор метода по умолчанию в настройках не хранится.
        settings.SetSelectedMethod(PerimeterAbove, null);
        await Assert.That(settings.GetSelectedMethod(PerimeterAbove)).IsNull();

        settings.SetSelectedMethod(PerimeterUnderground, "   ");
        await Assert.That(settings.GetSelectedMethod(PerimeterUnderground)).IsNull();
        await Assert.That(settings.MethodByPosition.Count).IsEqualTo(0);
    }

    [Test]
    public async Task Clone_PreservesSelectedMethods()
    {
        // Выбор переживает расчёт: вкладка «Настройки» клонирует сохранённые настройки при сборке
        // TepSettings для прогона.
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.FootprintPerimeterAbove);

        TepSettings clone = settings.Clone();
        clone.SetSelectedMethod(PerimeterUnderground, TepPositionCatalog.MethodIds.FootprintPerimeterUnderground);

        await Assert.That(clone.GetSelectedMethod(PerimeterAbove))
            .IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterAbove);
        await Assert.That(clone.GetSelectedMethod(PerimeterUnderground))
            .IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterUnderground);
        // Копия независима: выбор в ней не меняет исходные настройки.
        await Assert.That(settings.GetSelectedMethod(PerimeterUnderground)).IsNull();
    }

    [Test]
    public async Task Normalize_KeepsSelectedMethods()
    {
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.FootprintPerimeterAbove);

        settings.Normalize();

        await Assert.That(settings.GetSelectedMethod(PerimeterAbove))
            .IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterAbove);
    }

    [Test]
    public async Task Calculate_DefaultMethods_UseSlabMeasurements()
    {
        TepReport report = new TepCalculator().Calculate(SnapshotWithMeasurements(), new TepSettings());

        TepPositionResult above = report.Find(PerimeterAbove)!;
        TepPositionResult underground = report.Find(PerimeterUnderground)!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);
        // Периметр НЧ по умолчанию — по плите над цоколем (2-й этаж, линия наружных колонн),
        // а не по плите 1-го этажа с вырезами под проезды (331,41 м).
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(257.9d);
        await Assert.That(underground.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall);
        await Assert.That(Math.Round(underground.Result.Value!.Value, 2)).IsEqualTo(310.4d);
    }

    [Test]
    public async Task Calculate_SelectedAlternativeMethod_CalculatesPosition6OwnSlab()
    {
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab);

        TepReport report = new TepCalculator().Calculate(SnapshotWithMeasurements(), settings);

        TepPositionResult above = report.Find(PerimeterAbove)!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(331.41d);
    }

    [Test]
    public async Task Calculate_SelectedAlternativeMethod_CalculatesPosition6ByContour()
    {
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterAbove, TepPositionCatalog.MethodIds.FootprintPerimeterAbove);

        TepReport report = new TepCalculator().Calculate(SnapshotWithMeasurements(), settings);

        TepPositionResult above = report.Find(PerimeterAbove)!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterAbove);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(40d);

        // Выбор одной позиции не влияет на соседнюю: позиция 7 остаётся на методе по умолчанию.
        TepPositionResult underground = report.Find(PerimeterUnderground)!;
        await Assert.That(underground.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall);
        await Assert.That(Math.Round(underground.Result.Value!.Value, 2)).IsEqualTo(310.4d);
    }

    [Test]
    public async Task Calculate_SelectedAlternativeMethod_CalculatesPosition7ByContour()
    {
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterUnderground, TepPositionCatalog.MethodIds.FootprintPerimeterUnderground);

        TepReport report = new TepCalculator().Calculate(SnapshotWithMeasurements(), settings);

        TepPositionResult underground = report.Find(PerimeterUnderground)!;
        await Assert.That(underground.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.FootprintPerimeterUnderground);
        await Assert.That(Math.Round(underground.Result.Value!.Value, 2)).IsEqualTo(32d);

        TepPositionResult above = report.Find(PerimeterAbove)!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(257.9d);
    }

    [Test]
    public async Task Calculate_UnknownSelectedMethod_FallsBackToDefault()
    {
        // Устаревший/чужой id метода (например, из старого settings.json) не ломает расчёт:
        // позиция считается методом по умолчанию из каталога.
        var settings = new TepSettings();
        settings.SetSelectedMethod(PerimeterAbove, "perimeter-removed-method");

        TepReport report = new TepCalculator().Calculate(SnapshotWithMeasurements(), settings);

        TepPositionResult above = report.Find(PerimeterAbove)!;
        await Assert.That(above.MethodId).IsEqualTo(TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall);
        await Assert.That(Math.Round(above.Result.Value!.Value, 2)).IsEqualTo(257.9d);
    }

    /// <summary>
    ///     Снимок с измерениями стен по плитам КР и геометрией контуров ГНС — у позиций 6/7
    ///     есть методы с разными значениями.
    /// </summary>
    private static TepModelSnapshot SnapshotWithMeasurements()
    {
        TepModelSnapshot geometry = TepFloorGeometryTests.Model();
        var plinthAbove = new TepPlinthPerimeterMeasure(
            "active", new long[] { 3 }, 2, "Этаж_02", 100, 257.9, new long[] { 301 }, "плита КР");
        var plinth = new TepPlinthPerimeterMeasure(
            "active", new long[] { 2 }, 1, "Этаж_01", 100, 331.41, new long[] { 101 }, "плита КР");
        var underground = new TepPlinthPerimeterMeasure(
            "active", new long[] { 1 }, -1, "Этаж_-01", 64, 310.4, new long[] { 201 }, "плита КР");
        return new TepModelSnapshot(
            geometry.Documents, geometry.Levels, geometry.Elements, plinth, new[] { plinthAbove, plinth }, null, underground);
    }
}
