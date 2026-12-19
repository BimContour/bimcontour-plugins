using System.IO;
using BimContour.Revit.ModelComparer.Core.Ks;

namespace BimContour.Revit.ModelComparer.Core.Tests;

/// <summary>
///     Reads the fixture workbook written by OpenXml: the header row, the boolean checkboxes, the
///     parameter value pairs and the rooms block whose code cell stores a checkbox instead of a code.
/// </summary>
/// <remarks>
///     Opened workbooks are not parallel-safe: System.IO.Packaging (OpenXml 2.x) throws
///     «An item with the same key has already been added. Key: rels» during <c>Package.Open</c> when
///     two threads open packages at once, so the classes that read a KS workbook share one
///     <c>NotInParallel</c> key. See <see cref="TempKsWorkbook" />.
/// </remarks>
[NotInParallel("ks-workbook")]
public sealed class KsTableReaderTests
{
    private readonly KsTableReader _reader = new();

    [Test]
    public async Task Read_TypicalWorkbook_ReturnsEveryPositionRow()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        await Assert.That(table.SheetName).IsEqualTo("Общая");
        await Assert.That(table.Rows.Count).IsEqualTo(5);
        await Assert.That(table.Rows[0].Code).IsEqualTo("12.03");
        await Assert.That(table.Rows[1].Code).IsEqualTo("12.03");
        await Assert.That(table.Rows[2].Code).IsNull();
        await Assert.That(table.Rows[3].Code).IsEqualTo("05.01.02");
        await Assert.That(table.Rows[4].Code).IsNull();
    }

    [Test]
    public async Task Read_CheckboxCells_ParseBooleanValues()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        var row = table.Rows[0];
        await Assert.That(row.CategoryName).IsEqualTo("Стены");
        await Assert.That(row.Description).IsEqualTo("Стены наружные");
        await Assert.That(Field(row, "KS_Подземная часть (0 или 1)").Checked).IsTrue();
        await Assert.That(Field(row, "KS_Номер корпуса").Checked).IsTrue();
        await Assert.That(Field(row, "KS_Номер этажа").Checked).IsTrue();
        await Assert.That(Field(row, "KS_Тип помещения").Checked).IsTrue();
        await Assert.That(Field(row, "KS_Назначение").Checked).IsFalse();
        await Assert.That(Field(row, "Объем").Checked).IsTrue();
    }

    [Test]
    public async Task Read_ValuePair_MergesTheCheckboxAndTheValue()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        var type = Field(table.Rows[1], "KS_Тип помещения");
        await Assert.That(type.Checked).IsTrue();
        await Assert.That(type.Value).IsEqualTo("Собственник (офис)");
    }

    [Test]
    public async Task Read_ValuePair_ValueWithoutCheckbox_IsAnAllowedValueOnly()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        // The text in the value column is an allowed value; the requirement is the tick in the
        // checkbox column, so the field is not checked.
        var type = Field(table.Rows[3], "KS_Тип помещения");
        await Assert.That(type.Checked).IsFalse();
        await Assert.That(type.Value).IsEqualTo("Собственник (офис)");
    }

    [Test]
    public async Task Read_ValuePair_CheckboxInTheValueColumn_ChecksTheField()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        // The rooms block stores the tick one column to the right of the name.
        await Assert.That(Field(table.Rows[2], "KS_Тип помещения").Checked).IsTrue();

        // A checkbox in the value column checks the field regardless of the column the tick is in.
        await Assert.That(Field(table.Rows[3], "KS_Назначение").Checked).IsTrue();
    }

    [Test]
    public async Task Read_BooleanCodeCell_ProducesNullCode()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        var rooms = table.Rows[2];
        await Assert.That(rooms.Code).IsNull();
        await Assert.That(rooms.CategoryName).IsEqualTo("Помещения");
    }

    [Test]
    public async Task Read_TextCheckboxTokenInCodeCell_ProducesNullCode()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        var row = table.Rows[4];
        await Assert.That(row.CostItem).IsEqualTo("Текстовый TRUE");
        await Assert.That(row.Code).IsNull();
    }

    [Test]
    public async Task Read_RowWithoutCategory_IsSkippedWithWarning()
    {
        using var workbook = TempKsWorkbook.Create();

        var table = _reader.Read(workbook.Path);

        await Assert.That(table.Warnings.Count).IsEqualTo(1);
        await Assert.That(table.Warnings[0]).Contains("не заполнена «Категория Revit»");
    }

    [Test]
    public async Task Read_NotAWorkbook_ThrowsInvalidData()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ks-{Guid.NewGuid():N}.xlsx");
        await File.WriteAllTextAsync(path, "not a workbook");

        try
        {
            await Assert.That(() => _reader.Read(path)).Throws<InvalidDataException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task Read_EmptyPath_ThrowsArgumentException()
    {
        await Assert.That(() => _reader.Read("   ")).Throws<ArgumentException>();
    }

    private static KsFieldState Field(KsRow row, string name) =>
        row.Fields.Single(field => field.Name == name);
}
