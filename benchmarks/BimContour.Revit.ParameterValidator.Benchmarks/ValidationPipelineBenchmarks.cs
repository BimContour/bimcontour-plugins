using Autodesk.Revit.DB;
using BenchmarkDotNet.Attributes;
using BimContour.Revit.ParameterValidator.Core.Classification;
using BimContour.Revit.ParameterValidator.Core.Models;
using BimContour.Revit.ParameterValidator.Core.Validation;
using BimContour.Revit.ParameterValidator.Services;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using JetBrains.Annotations;
using Microsoft.Extensions.Logging.Abstractions;
using Nice3point.BenchmarkDotNet.Revit;

namespace BimContour.Revit.ParameterValidator.Benchmarks;

/// <summary>
///     The hot paths of the validation: the full pipeline over a seeded 10k-wall model (table read,
///     category resolution, candidate collection, per-element reads, engine) and the engine alone
///     over 10k snapshots. Runs inside Revit; seed a model with <c>--filter '*ValidationPipeline*'</c>.
/// </summary>
[UsedImplicitly(ImplicitUseTargetFlags.WithMembers)]
public class ValidationPipelineBenchmarks : RevitApiBenchmark
{
    private const int ElementCount = 10_000;
    private const string Code = "05.01.02";

    private Document _document = null!;
    private ValidationService _service = null!;
    private ValidationSettings _settings = null!;
    private string _tablePath = null!;
    private ElementData[] _snapshots = null!;
    private ValidationRuleSet _rules = null!;

    protected sealed override void OnGlobalSetup()
    {
        _document = Application.NewProjectDocument(UnitSystem.Metric);

        using (var transaction = new Transaction(_document, "Seed walls"))
        {
            transaction.Start();
            var level = Level.Create(_document, 0);
            for (var i = 0; i < ElementCount; i++)
            {
                var start = new XYZ(i * 10, 0, 0);
                Wall.Create(_document, Line.CreateBound(start, new XYZ(start.X + 9, 0, 0)), level.Id, false);
            }

            transaction.Commit();
        }

        _tablePath = Path.Combine(Path.GetTempPath(), $"pv-benchmark-{Guid.NewGuid():N}.xlsx");
        WriteMinimalTable(_tablePath);

        _service = new ValidationService(NullLogger<ValidationService>.Instance);
        _settings = new ValidationSettings
        {
            TableFilePath = _tablePath,
            CodeParameterName = "Код по классификатору"
        };

        _rules = ValidationRuleSetBuilder.Build(BuildRules());
        _snapshots = BuildSnapshots();
    }

    protected sealed override void OnGlobalCleanup()
    {
        _document.Close(false);
        File.Delete(_tablePath);
    }

    /// <summary>The full run on the seeded model: the production path of «Анализировать».</summary>
    [Benchmark]
    public ValidationRunResult FullAnalyze10k() => _service.Analyze(_document, _settings, null);

    /// <summary>The engine over the snapshots the pipeline produced: statuses, lists and the summary.</summary>
    [Benchmark]
    public ValidationReport EngineAnalyze10k() => ValidationEngine.Analyze(_snapshots, _rules);

    private static ElementData[] BuildSnapshots()
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Demo_Назначение"] = "Собственник (офис)",
            ["Demo_Подземная часть"] = "1"
        };
        var ruleCategories = new[] { "Стены" };

        var snapshots = new ElementData[ElementCount];
        for (var i = 0; i < snapshots.Length; i++)
        {
            snapshots[i] = new ElementData(
                $"unique-{i}",
                i + 1,
                $"Стена {i}",
                "Базовая стена",
                "Тип 1",
                "Стены",
                ruleCategories,
                codeParameterExists: true,
                Code,
                values);
        }

        return snapshots;
    }

    private static ClassifierTable BuildRules()
    {
        return new ClassifierTable("Общая", new[]
        {
            new ClassifierRow(
                string.Empty,
                string.Empty,
                "Стены",
                Code,
                string.Empty,
                new ClassifierFieldState[]
                {
                    new("Demo_Назначение", true, "Собственник (офис)"),
                    new("Demo_Подземная часть", true, null)
                })
        }, Array.Empty<string>());
    }

    /// <summary>
    ///     A minimal classifier workbook: one header row and one position row. Inline strings keep the
    ///     shared-string table out of the way; the reader accepts both.
    /// </summary>
    private static void WriteMinimalTable(string path)
    {
        using var document = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();

        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new Worksheet(new SheetData(
            new Row(
                HeaderCell("A1", "Категория Revit"),
                HeaderCell("B1", "Код по классификатору"),
                HeaderCell("C1", "Demo_Назначение")),
            new Row(
                HeaderCell("A2", "Стены"),
                HeaderCell("B2", Code),
                HeaderCell("C2", "TRUE"))));

        workbookPart.Workbook.AppendChild(new Sheets(
            new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = 1, Name = "Общая" }));
        workbookPart.Workbook.Save();
    }

    private static Cell HeaderCell(string reference, string text)
    {
        return new Cell
        {
            CellReference = reference,
            DataType = CellValues.InlineString,
            InlineString = new InlineString(new Text(text))
        };
    }
}
