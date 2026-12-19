using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.UI;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Settings;
using Nice3point.Revit.Toolkit;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Прогон ТЭП для окна плагина: собирает снимок модели на Revit-потоке, строит проверочные стены
///     периметра — по плитам всех надземных этажей (меритель площади поверхности, позиция 12, код
///     проверочных элементов 777.06 — периметр НЧ считается по стене 1-го этажа) и по плите уровня ПЧ
///     (периметр ПЧ, позиция 7, код 777.07), — и считает отчёт Core-калькулятором по всей модели.
///     Кроме проверочных стен и объёмов модель не меняется. Вызывается на Revit-потоке (из команды
///     ленты или External Event); прогресс и отмена прокидываются в сборку снимка.
/// </summary>
public sealed class TepCalculationRunner
{
    private readonly TepCalculator _calculator;
    private readonly TepSnapshotBuilder _builder;
    private readonly TepPlinthPerimeterService _plinthPerimeter;
    private readonly TepFloorVolumeService _floorVolumes;

    /// <summary>
    ///     Создаёт прогон расчёта.
    /// </summary>
    /// <param name="calculator">Калькулятор Core: считает позиции каталога по снимку.</param>
    /// <param name="builder">Сборщик снимка модели из Revit-документов.</param>
    /// <param name="plinthPerimeter">
    ///     Периметры по плитам КР: стены по контурам плит надземных этажей (позиции 6 и 12) и уровня ПЧ
    ///     (позиция 7).
    /// </param>
    /// <param name="floorVolumes">
    ///     Проверочные объёмы этажей по плитам КР: строит в модели элементы-объёмы.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     Любой из аргументов — <see langword="null" />.
    /// </exception>
    public TepCalculationRunner(
        TepCalculator calculator,
        TepSnapshotBuilder builder,
        TepPlinthPerimeterService plinthPerimeter,
        TepFloorVolumeService floorVolumes)
    {
        _calculator = calculator ?? throw new ArgumentNullException(nameof(calculator));
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        _plinthPerimeter = plinthPerimeter ?? throw new ArgumentNullException(nameof(plinthPerimeter));
        _floorVolumes = floorVolumes ?? throw new ArgumentNullException(nameof(floorVolumes));
    }

    /// <summary>
    ///     Собирает снимок модели и считает отчёт ТЭП по всей модели.
    /// </summary>
    /// <param name="uiDocument">UI-документ, для которого считается ТЭП; читается на Revit-потоке.</param>
    /// <param name="settings">Настройки расчёта.</param>
    /// <param name="corpus">
    ///     Не используется: корпус больше не влияет на расчёт, показатели считаются по всей модели
    ///     (активный документ и загруженные связи). Параметр оставлен для совместимости вызовов.
    /// </param>
    /// <param name="progress">Необязательный прогресс сборки снимка.</param>
    /// <param name="cancellationToken">
    ///     Отмена прогона; <see cref="OperationCanceledException" /> пробрасывается вызывающему
    ///     без изменений, чтобы интерфейс отличил остановку пользователем от ошибки.
    /// </param>
    /// <returns>Отчёт, снимок, предупреждения сборки, найденные корпуса и время прогона.</returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="uiDocument" /> или <paramref name="settings" /> — <see langword="null" />.
    /// </exception>
    /// <exception cref="OperationCanceledException">Прогон отменён через <paramref name="cancellationToken" />.</exception>
    public TepCalculationResult Run(
        UIDocument uiDocument,
        TepSettings settings,
        string? corpus = null,
        IProgress<TepProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (uiDocument is null) throw new ArgumentNullException(nameof(uiDocument));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        _ = corpus;

        // Проверочные элементы (стены периметра, объёмы этажей) строятся в модели, и Revit может
        // поднять диалог предупреждения (короткий участок стены, вырожденный контур и т. п.). Под окном
        // прогресса такой диалог не виден, и операция «зависает» — поэтому на время прогона диалоги и
        // предупреждения Revit подавляются; ошибки построения попадают в предупреждения прогона.
        using var dialogSuppression = RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok);
        using var failureSuppression = RevitApiContext.BeginFailureSuppressionScope(resolveErrors: false);

        var stopwatch = Stopwatch.StartNew();
        TepCalculationInput input = _builder.Build(uiDocument, settings, progress, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // Периметры этажей измеряются стенами, построенными по контуру плит КР: Revit-слой строит
        // стены в активном документе и возвращает их длины — они попадают в снимок модели.
        progress?.Report(new TepProgress("Периметры по плитам КР этажей…", input.Snapshot.Documents.Count, input.Snapshot.Documents.Count));
        TepSlabPerimeterResult slabPerimeters = _plinthPerimeter.BuildAll(uiDocument.Document, input.Snapshot, settings);
        cancellationToken.ThrowIfCancellationRequested();

        var warnings = new List<string>(input.Warnings);
        warnings.AddRange(slabPerimeters.Messages);
        if (slabPerimeters.HasError) warnings.Add("Периметры по плитам КР: " + slabPerimeters.Error);

        // Периметр ПЧ (позиция 7) измеряется так же: стена по внешнему контуру плиты КР уровня ПЧ.
        progress?.Report(new TepProgress("Периметр ПЧ по плите КР…", input.Snapshot.Documents.Count, input.Snapshot.Documents.Count));
        TepSlabPerimeterResult undergroundPerimeter = _plinthPerimeter.BuildUnderground(uiDocument.Document, input.Snapshot, settings);
        cancellationToken.ThrowIfCancellationRequested();
        warnings.AddRange(undergroundPerimeter.Messages);

        // В модели без подземной части отсутствие плиты ПЧ — ожидаемая ситуация: позиция 7 получит
        // «Нет данных» с пояснением в проверочном следе, отдельное предупреждение прогона тут лишнее.
        if (undergroundPerimeter.HasError && HasUndergroundPart(input.Snapshot))
        {
            warnings.Add("Периметр ПЧ по плите КР: " + undergroundPerimeter.Error);
        }

        // Проверочные объёмы этажей по плитам КР (площадь плиты × высота этажа): элементы-объёмы
        // строятся в активном документе, значения попадают в снимок модели для позиций 13/14.
        progress?.Report(new TepProgress("Проверочные объёмы этажей по плитам КР…", input.Snapshot.Documents.Count, input.Snapshot.Documents.Count));
        TepFloorVolumeResult floorVolumes = _floorVolumes.BuildAll(uiDocument.Document, input.Snapshot, settings);
        cancellationToken.ThrowIfCancellationRequested();
        warnings.AddRange(floorVolumes.Messages);
        if (floorVolumes.HasError) warnings.Add("Проверочные объёмы этажей: " + floorVolumes.Error);

        TepPlinthPerimeterMeasure? plinthPerimeter = slabPerimeters.Measures
            .FirstOrDefault(measure => measure.FloorNumber == 1);
        TepPlinthPerimeterMeasure? undergroundMeasurement = undergroundPerimeter.Measures.FirstOrDefault();
        TepModelSnapshot snapshot = slabPerimeters.Measures.Count == 0
                                    && floorVolumes.Measures.Count == 0
                                    && undergroundMeasurement is null
            ? input.Snapshot
            : new TepModelSnapshot(
                input.Snapshot.Documents,
                input.Snapshot.Levels,
                input.Snapshot.Elements,
                plinthPerimeter,
                slabPerimeters.Measures,
                floorVolumes.Measures,
                undergroundMeasurement);
        TepReport report = _calculator.Calculate(snapshot, settings, warnings);

        // Сверка данных с моделью после основных методов: проверяем, что плиты и стены, по которым
        // считались значения, действительно есть в снимке и их площади/длины совпадают. Расхождения
        // попадают в предупреждения, итог — в строку состояния.
        TepValidationResult validation = TepModelValidator.Validate(snapshot, settings);
        warnings.AddRange(validation.Issues);
        stopwatch.Stop();

        return new TepCalculationResult(
            report,
            snapshot,
            warnings,
            stopwatch.Elapsed,
            snapshot.Corpora,
            snapshot.CorpusElementCounts,
            validation.Summary);
    }

    /// <summary>
    ///     Пересчитывает отчёт по уже прочитанному снимку: модель повторно не читается. Корпус больше
    ///     не влияет на расчёт, поэтому пересчёт нужен только после изменения настроек без нового чтения.
    /// </summary>
    /// <param name="snapshot">Снимок последнего прогона.</param>
    /// <param name="settings">Настройки последнего прогона.</param>
    /// <param name="warnings">Предупреждения сборки снимка.</param>
    /// <param name="corpus">Не используется: расчёт всегда по всей модели.</param>
    public TepCalculationResult Recalculate(
        TepModelSnapshot snapshot,
        TepSettings settings,
        IReadOnlyList<string> warnings,
        string corpus)
    {
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (warnings is null) throw new ArgumentNullException(nameof(warnings));
        _ = corpus;

        var stopwatch = Stopwatch.StartNew();
        var allWarnings = new List<string>(warnings);
        TepReport report = _calculator.Calculate(snapshot, settings, allWarnings);
        TepValidationResult validation = TepModelValidator.Validate(snapshot, settings);
        allWarnings.AddRange(validation.Issues);
        stopwatch.Stop();

        return new TepCalculationResult(
            report,
            snapshot,
            allWarnings,
            stopwatch.Elapsed,
            snapshot.Corpora,
            snapshot.CorpusElementCounts,
            validation.Summary);
    }

    /// <summary>В снимке есть подземная часть: уровень или элементы с номером этажа меньше нуля.</summary>
    private static bool HasUndergroundPart(TepModelSnapshot snapshot)
    {
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number is < 0) return true;
        }

        foreach (TepElementRecord element in snapshot.Elements)
        {
            if (element.FloorNumber is < 0) return true;
        }

        return false;
    }
}
