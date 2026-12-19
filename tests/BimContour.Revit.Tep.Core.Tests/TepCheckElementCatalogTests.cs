using System;
using System.Collections.Generic;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Core.Tests;

public sealed class TepCheckElementCatalogTests
{
    [Test]
    public async Task All_CoversEveryDemonstrablePosition()
    {
        var expected = new (string PositionId, int Order, string Code, TepUnit Unit)[]
        {
            ("area-building-footprint", 1, "777.01", TepUnit.SquareMeter),
            ("area-underground-level", 2, "777.02", TepUnit.SquareMeter),
            ("area-foundation-slab", 3, "777.03", TepUnit.SquareMeter),
            ("area-above-ground", 4, "777.04", TepUnit.SquareMeter),
            ("area-underground", 5, "777.05", TepUnit.SquareMeter),
            ("perimeter-above-ground", 6, "777.06", TepUnit.Meter),
            ("perimeter-underground", 7, "777.07", TepUnit.Meter),
            ("surface-area-above", 12, "777.12", TepUnit.SquareMeter),
            ("volume-above-ground", 13, "777.13", TepUnit.CubicMeter),
            ("volume-underground", 14, "777.14", TepUnit.CubicMeter)
        };

        await Assert.That(TepCheckElementCatalog.All.Count).IsEqualTo(expected.Length);
        foreach ((string positionId, int order, string code, TepUnit unit) in expected)
        {
            TepCheckElementCode? item = TepCheckElementCatalog.FindByPosition(positionId);
            await Assert.That(item).IsNotNull();
            await Assert.That(item!.Order).IsEqualTo(order);
            await Assert.That(item.Code).IsEqualTo(code);
            await Assert.That(item.Unit).IsEqualTo(unit);
        }
    }

    [Test]
    public async Task All_CodesAreUnique()
    {
        List<string> codes = TepCheckElementCatalog.All.Select(item => item.Code).ToList();

        await Assert.That(codes.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(codes.Count);
        await Assert.That(TepCheckElementCatalog.All.Select(item => item.TypeName).Distinct(StringComparer.Ordinal).Count())
            .IsEqualTo(TepCheckElementCatalog.All.Count);
    }

    [Test]
    public async Task All_CodeMatchesPositionOrderAndKnownPrefix()
    {
        foreach (TepCheckElementCode item in TepCheckElementCatalog.All)
        {
            await Assert.That(item.Code).IsEqualTo(TepCheckElementCatalog.CodePrefix + item.Order.ToString("D2"));
            await Assert.That(item.Code.StartsWith(TepCheckElementCatalog.CodePrefix, StringComparison.Ordinal)).IsTrue();
            await Assert.That(item.Code).IsEqualTo("777." + item.Order.ToString("D2"));
        }
    }

    [Test]
    public async Task All_TypeNamesAndDescriptionsFollowFormat()
    {
        await Assert.That(TepCheckElementCatalog.All.Count).IsGreaterThan(0);
        foreach (TepCheckElementCode item in TepCheckElementCatalog.All)
        {
            await Assert.That(item.TypeName).IsEqualTo("ТЭП " + item.Code);
            await Assert.That(item.TypeName).IsEqualTo(TepCheckElementCatalog.TypeNamePrefix + item.Code);
            await Assert.That(item.Description)
                .IsEqualTo(TepCheckElementCatalog.DescriptionPrefix + item.Title + " (" + item.Code + ")");
            await Assert.That(item.Description.StartsWith("ТЭП: ", StringComparison.Ordinal)).IsTrue();
            await Assert.That(item.Description.EndsWith("(" + item.Code + ")", StringComparison.Ordinal)).IsTrue();
        }

        // Пример из постановки: описание проверочного объёма НЧ — «ТЭП: строительный объём НЧ (777.13)».
        await Assert.That(TepCheckElementCatalog.Required("volume-above-ground").Description)
            .IsEqualTo("ТЭП: строительный объём НЧ (777.13)");
    }

    [Test]
    public async Task Units_MatchPositionCatalog()
    {
        foreach (TepCheckElementCode item in TepCheckElementCatalog.All)
        {
            TepPosition? position = TepPositionCatalog.Find(item.PositionId);
            await Assert.That(position).IsNotNull();
            await Assert.That(item.Order).IsEqualTo(position!.Order);
            await Assert.That(item.Unit).IsEqualTo(position.Unit);
        }
    }

    [Test]
    public async Task FindByCode_ReturnsElementOrNull()
    {
        await Assert.That(TepCheckElementCatalog.FindByCode("777.13")?.PositionId).IsEqualTo("volume-above-ground");
        await Assert.That(TepCheckElementCatalog.FindByCode(" 777.12 ")?.PositionId).IsEqualTo("surface-area-above");
        await Assert.That(TepCheckElementCatalog.FindByCode("999")).IsNull();
        await Assert.That(TepCheckElementCatalog.FindByCode("")).IsNull();
        await Assert.That(TepCheckElementCatalog.FindByCode(null)).IsNull();
    }

    [Test]
    public async Task FindByPosition_ReturnsElementOrNull()
    {
        await Assert.That(TepCheckElementCatalog.FindByPosition("perimeter-underground")?.Code).IsEqualTo("777.07");
        await Assert.That(TepCheckElementCatalog.FindByPosition("floor-count-above")).IsNull();
        await Assert.That(TepCheckElementCatalog.FindByPosition("")).IsNull();
        await Assert.That(TepCheckElementCatalog.FindByPosition(null)).IsNull();
    }

    [Test]
    public async Task Required_ThrowsForPositionWithoutCheckElementCode()
    {
        await Assert.That(() => TepCheckElementCatalog.Required("floor-count-above"))
            .Throws<InvalidOperationException>();
    }

    [Test]
    public async Task IsPluginTypeName_RecognizesNewAndLegacyTypesOnly()
    {
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("ТЭП")).IsTrue();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("ТЭП 777.13")).IsTrue();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName(" ТЭП 777.01 ")).IsTrue();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("ТЭП_Периметр_НЧ")).IsFalse();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("ТЭП-объём")).IsFalse();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("Стена 200")).IsFalse();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName("")).IsFalse();
        await Assert.That(TepCheckElementCatalog.IsPluginTypeName(null)).IsFalse();
    }

    [Test]
    public async Task FloorArea_TakesCodeUnitAndFloorFromContour()
    {
        var contour = new TepFloorContour(
            2, true, 1000.5, 125.4, 1, 0, 3, 5, TepContourSource.SlabsAndWalls, new[] { "active" }, null);
        TepCheckElementCode code = TepCheckElementCatalog.Required("volume-above-ground");

        var area = new TepCheckFloorArea(contour, code, 3900.25);

        await Assert.That(area.FloorNumber).IsEqualTo(2);
        await Assert.That(area.IsUnderground).IsFalse();
        await Assert.That(area.Unit).IsEqualTo(TepUnit.CubicMeter);
        await Assert.That(area.Value).IsEqualTo(3900.25);
        await Assert.That(area.Description).IsEqualTo("ТЭП: строительный объём НЧ (777.13)");
    }

    [Test]
    public async Task FloorArea_UndergroundFloorIsMarkedAsUnderground()
    {
        var contour = new TepFloorContour(
            -1, true, 500, 90, 1, 0, 1, 2, TepContourSource.Slabs, Array.Empty<string>(), null);
        TepCheckElementCode code = TepCheckElementCatalog.Required("perimeter-underground");

        var area = new TepCheckFloorArea(contour, code, 90);

        await Assert.That(area.IsUnderground).IsTrue();
        await Assert.That(area.Unit).IsEqualTo(TepUnit.Meter);
    }
}
