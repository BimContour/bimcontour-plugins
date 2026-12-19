using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Autodesk.Revit.DB;
using BimContour.Revit.ParameterManager.Core.Definitions;
using BimContour.Revit.ParameterManager.Services;
using Nice3point.Revit.Extensions;
using Nice3point.TUnit.Revit;

namespace BimContour.Revit.ParameterManager.Tests;

/// <summary>
///     Revit API tests for the unit handling of the parameter transfer: a measured value (area) written
///     into a bare number parameter is stored in the display unit, and a bare number written into a
///     measured parameter is read in that parameter's display unit. The remaining tests guard the
///     untouched paths — same-quantity copy, bare numbers, and a rejected transfer between two
///     different measured quantities.
/// </summary>
public sealed class ParameterUnitTransferTests : RevitApiTest
{
    private const string NumberParameterName = "ТЕСТ_Количество";
    private const string AreaParameterName = "ТЕСТ_Площадь";
    private const string SecondNumberParameterName = "ТЕСТ_Количество_2";

    private const string SharedParameterFileHeader =
        "# This is a Revit shared parameter file.\r\n"
        + "# Do not edit manually.\r\n"
        + "*META\tVERSION\tMINVERSION\r\n"
        + "META\t2\t1\r\n";

    private Document _document = null!;
    private Wall _wall = null!;
    private string _sharedParameterFile = null!;
    private string? _previousSharedParameterFile;
    private DefinitionGroup? _definitionGroup;

    [Before(Test)]
    public void SeedModel()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        _previousSharedParameterFile = Application.SharedParametersFilename;
        _sharedParameterFile = Path.Combine(
            Path.GetTempPath(),
            "BimContour-ParameterManager-Tests-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(_sharedParameterFile, SharedParameterFileHeader, Encoding.Unicode);
        Application.SharedParametersFilename = _sharedParameterFile;

        using var transaction = new Transaction(_document, "Seed wall");
        transaction.Start();
        var level = _document.CollectElements().OfClass<Level>().FirstOrDefault() as Level ?? Level.Create(_document, 0);
        var curve = Line.CreateBound(XYZ.Zero, new XYZ(5, 0, 0));
        _wall = Wall.Create(_document, curve, level.Id, false);
        transaction.Commit();
    }

    [After(Test)]
    public void CloseModel()
    {
        _document.Close(false);

        Application.SharedParametersFilename = _previousSharedParameterFile ?? string.Empty;

        try
        {
            File.Delete(_sharedParameterFile);
        }
        catch (UnauthorizedAccessException)
        {
            // The temporary definition file is disposable: a locked file must not fail the test.
        }
        catch (IOException)
        {
            // Same for a file the file system still keeps open.
        }
    }

    [Test]
    public async Task AreaToNumberParameter_WritesDisplayedSquareMetres()
    {
        CreateInstanceParameter(NumberParameterName, SpecTypeId.Number);
        var source = _wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)!;
        await Assert.That(source.HasValue).IsTrue();

        var expected = UnitUtils.ConvertFromInternalUnits(source.AsDouble(), source.GetUnitTypeId());
        var row = Transfer(source.Definition.Name, NumberParameterName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        var target = _wall.FindParameter(NumberParameterName)!;
        await Assert.That(Math.Abs(target.AsDouble() - expected) < 1e-9).IsTrue();
        await Assert.That(Math.Abs(target.AsDouble() - source.AsDouble()) > 1).IsTrue();
    }

    [Test]
    public async Task AreaToTypeNumberParameter_WritesDisplayedSquareMetres()
    {
        CreateTypeParameter(NumberParameterName, SpecTypeId.Number);
        var source = _wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)!;
        await Assert.That(source.HasValue).IsTrue();

        var expected = UnitUtils.ConvertFromInternalUnits(source.AsDouble(), source.GetUnitTypeId());
        var row = Transfer(source.Definition.Name, NumberParameterName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        var typeTarget = _wall.WallType.FindParameter(NumberParameterName)!;
        await Assert.That(Math.Abs(typeTarget.AsDouble() - expected) < 1e-9).IsTrue();
    }

    [Test]
    public async Task NumberToAreaParameter_WritesInternalUnits()
    {
        CreateInstanceParameter(NumberParameterName, SpecTypeId.Number);
        CreateInstanceParameter(AreaParameterName, SpecTypeId.Area);
        SetNumber(NumberParameterName, 2.5);

        var row = Transfer(NumberParameterName, AreaParameterName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Converted);
        var expected = UnitUtils.ConvertToInternalUnits(2.5, UnitTypeId.SquareMeters);
        var target = _wall.FindParameter(AreaParameterName)!;
        await Assert.That(Math.Abs(target.AsDouble() - expected) < 1e-9).IsTrue();
    }

    [Test]
    public async Task AreaToAreaParameter_KeepsTheStoredValue()
    {
        CreateInstanceParameter(AreaParameterName, SpecTypeId.Area);
        var source = _wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)!;

        var row = Transfer(source.Definition.Name, AreaParameterName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Applied);
        var target = _wall.FindParameter(AreaParameterName)!;
        await Assert.That(Math.Abs(target.AsDouble() - source.AsDouble()) < 1e-9).IsTrue();
    }

    [Test]
    public async Task NumberToNumberParameter_KeepsTheRawValue()
    {
        CreateInstanceParameter(NumberParameterName, SpecTypeId.Number);
        CreateInstanceParameter(SecondNumberParameterName, SpecTypeId.Number);
        SetNumber(NumberParameterName, 12.5);

        var row = Transfer(NumberParameterName, SecondNumberParameterName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Applied);
        await Assert.That(Math.Abs(_wall.FindParameter(SecondNumberParameterName)!.AsDouble() - 12.5) < 1e-9).IsTrue();
    }

    [Test]
    public async Task AreaToLengthParameter_FailsWithReasonInsteadOfWritingInternalValue()
    {
        var source = _wall.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED)!;
        var targetName = _wall.FindParameter(BuiltInParameter.WALL_BASE_OFFSET)!.Definition.Name;

        var row = Transfer(source.Definition.Name, targetName);

        await Assert.That(row.Status).IsEqualTo(TransferStatus.Failed);
        await Assert.That(row.Reason?.Contains("величины") == true).IsTrue();
    }

    /// <summary>
    ///     Creates an instance project parameter of the given data type bound to walls. Revit creates a
    ///     project parameter only from a shared parameter definition, so the test seeds its own
    ///     definition file in <see cref="SeedModel" /> and restores the application file afterwards.
    /// </summary>
    private void CreateInstanceParameter(string name, ForgeTypeId specTypeId)
    {
        var definition = CreateDefinition(name, specTypeId);
        var binding = Application.Create.NewInstanceBinding(WallCategories());
        InsertBinding(definition, binding);
    }

    /// <summary>Creates a type project parameter of the given data type bound to walls.</summary>
    private void CreateTypeParameter(string name, ForgeTypeId specTypeId)
    {
        var definition = CreateDefinition(name, specTypeId);
        var binding = Application.Create.NewTypeBinding(WallCategories());
        InsertBinding(definition, binding);
    }

    private Definition CreateDefinition(string name, ForgeTypeId specTypeId)
    {
        var file = Application.OpenSharedParameterFile()!;
        _definitionGroup ??= file.Groups.Create("BimContour.Tests");
        var options = new ExternalDefinitionCreationOptions(name, specTypeId) { Visible = true };
        return _definitionGroup.Definitions.Create(options)!;
    }

    private CategorySet WallCategories()
    {
        var categories = Application.Create.NewCategorySet();
        categories.Insert(_document.Settings.Categories.get_Item(BuiltInCategory.OST_Walls));
        return categories;
    }

    private void InsertBinding(Definition definition, Binding binding)
    {
        using var transaction = new Transaction(_document, "Create test parameter");
        transaction.Start();
        _document.ParameterBindings.Insert(definition, binding, GroupTypeId.Geometry);
        transaction.Commit();
    }

    private void SetNumber(string name, double value)
    {
        using var transaction = new Transaction(_document, "Set number");
        transaction.Start();
        _wall.FindParameter(name)!.Set(value);
        transaction.Commit();
    }

    private TransferResultRow Transfer(string sourceName, string targetName)
    {
        var pair = new TransferPair(_wall.Id.ToLong(), _wall.Id.ToLong());
        var transferParameter = new TransferParameter(new ParameterRef(sourceName), new ParameterRef(targetName));

        using var transaction = new Transaction(_document, "Transfer value");
        transaction.Start();
        var row = new ParameterValueTransfer().ApplyPair(_document, pair, transferParameter);
        transaction.Commit();
        return row;
    }
}
