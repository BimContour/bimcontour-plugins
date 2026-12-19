using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;

namespace BimContour.Revit.Tep.Core.Tests;

/// <summary>
///     «Марка» проверочной стены периметра: уникальный номер участка делает марку уникальной в документе
///     (на повторяющиеся «Марки» Revit откатывал транзакцию построения проверочных стен), а разбор
///     понимает и марки прошлых версий без номера участка — такие стены переиспользуются.
/// </summary>
public sealed class PerimeterWallMarkTests
{
    private const string AbovePrefix = "ТЭП-периметр НЧ: ";
    private const string UndergroundPrefix = "ТЭП-периметр ПЧ: ";

    [Test]
    public async Task Format_MakesEverySegmentUnique()
    {
        string first = TepPerimeterWallMark.Format(AbovePrefix, "1:1327924", 1);
        string second = TepPerimeterWallMark.Format(AbovePrefix, "1:1327924", 2);

        await Assert.That(first).IsEqualTo(AbovePrefix + "1:1327924#1");
        await Assert.That(second).IsEqualTo(AbovePrefix + "1:1327924#2");
        await Assert.That(first).IsNotEqualTo(second);
    }

    [Test]
    public async Task Format_UsesPartPrefixSoPartsDoNotCollide()
    {
        string above = TepPerimeterWallMark.Format(AbovePrefix, "-1:100", 1);
        string underground = TepPerimeterWallMark.Format(UndergroundPrefix, "-1:100", 1);

        await Assert.That(above).IsNotEqualTo(underground);
        await Assert.That(TepPerimeterWallMark.TryParse(above, UndergroundPrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse(underground, AbovePrefix, out _)).IsFalse();
    }

    [Test]
    public async Task TryParse_ReturnsMergedPlateKeyAndDropsSegment()
    {
        string mark = TepPerimeterWallMark.Format(AbovePrefix, "1:100012+100013", 7);

        await Assert.That(TepPerimeterWallMark.TryParse(mark, AbovePrefix, out string? key)).IsTrue();
        await Assert.That(key).IsEqualTo("1:100012+100013");
    }

    [Test]
    public async Task TryParse_ReadsLegacyMarkWithoutSegment()
    {
        // Марки стен прошлой версии: без «#N» — такие стены должны переиспользоваться, а не удаляться.
        await Assert.That(TepPerimeterWallMark.TryParse(AbovePrefix + "1:1327924", AbovePrefix, out string? key)).IsTrue();
        await Assert.That(key).IsEqualTo("1:1327924");
    }

    [Test]
    public async Task TryParse_RejectsEmptyForeignAndMalformedMarks()
    {
        await Assert.That(TepPerimeterWallMark.TryParse(null, AbovePrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse("", AbovePrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse("  ", AbovePrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse("другая марка", AbovePrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse(AbovePrefix, AbovePrefix, out _)).IsFalse();
        await Assert.That(TepPerimeterWallMark.TryParse(AbovePrefix + "   #3", AbovePrefix, out _)).IsFalse();
    }

    [Test]
    public async Task Format_ValidatesArguments()
    {
        await Assert.That(() => TepPerimeterWallMark.Format("", "1:1", 1)).Throws<ArgumentException>();
        await Assert.That(() => TepPerimeterWallMark.Format(AbovePrefix, "", 1)).Throws<ArgumentException>();
        await Assert.That(() => TepPerimeterWallMark.Format(AbovePrefix, "1:1", 0)).Throws<ArgumentOutOfRangeException>();
    }

    [Test]
    public async Task Catalog_PositionSevenUsesSlabWallMethodByDefault()
    {
        TepPosition position = TepPositionCatalog.Find("perimeter-underground")!;

        await Assert.That(position.DefaultMethodId).IsEqualTo(TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall);
        await Assert.That(position.MethodIds).Contains(TepPositionCatalog.MethodIds.FootprintPerimeterUnderground);
    }
}
