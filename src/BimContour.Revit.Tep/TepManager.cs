using System;
using System.Threading;
using Autodesk.Revit.UI;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Floors;
using BimContour.Revit.Tep.Core.Geometry;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Tep.Core.Text;
using BimContour.Revit.Tep.Services;
using BimContour.Revit.Tep.ViewModels;
using BimContour.Revit.Tep.Views;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using Microsoft.Extensions.Logging;
using Nice3point.Revit.Toolkit;

namespace BimContour.Revit.Tep;

/// <summary>
///     Orchestrates the plugin command: binds the window to the active document, shows it modelessly
///     and runs the ТЭП calculation on the Revit thread on the view model's request.
/// </summary>
public sealed class TepManager
{
    /// <summary>
    ///     Ограничение числа выделяемых элементов модели: SetElementIds/ShowElements на десятках тысяч
    ///     элементов вешают Revit (то же ограничение используется в других модулях репозитория).
    /// </summary>
    private const int MaxSelectInRevitCount = 10000;

    private readonly MainViewModel _viewModel;
    private readonly TepView _view;
    private readonly TepCalculationRunner _runner;
    private readonly RevitTaskExecutor _revit;
    private readonly ProgressWindowService _progress;
    private readonly ILogger<TepManager> _logger;
    private readonly CancellationTokenSource _session = new();
    private readonly TepContourFloorDemoService _contourDemo = new();
    private readonly TepPlinthPerimeterService _plinthPerimeter = new();
    private readonly TepFloorVolumeService _floorVolumes = new();
    private readonly TepCheckElementsCounter _checkElements = new();

    private TepReport? _lastReport;
    private TepSettings? _lastSettings;
    private TepModelSnapshot? _lastSnapshot;
    private IReadOnlyList<string>? _lastWarnings;

    private static bool _windowShown;

    /// <summary>
    ///     <see langword="true" /> when the manager (and therefore the window, the view models and the
    ///     progress service) was created by a command in this session. The plugin's shutdown uses it to
    ///     avoid constructing the WPF window just to cancel a run that never started.
    /// </summary>
    public static bool IsCreated { get; private set; }

    private UIApplication? _uiApplication;
    private string? _documentKey;

    /// <summary>Creates the manager with its UI and calculation dependencies.</summary>
    /// <param name="viewModel">The window's main view model.</param>
    /// <param name="view">The plugin window.</param>
    /// <param name="runner">Builds the model snapshot and runs the calculation.</param>
    /// <param name="revit">Runs the calculation on the Revit main thread.</param>
    /// <param name="progress">The progress window shown during a run.</param>
    /// <param name="logger">The plugin log.</param>
    public TepManager(
        MainViewModel viewModel,
        TepView view,
        TepCalculationRunner runner,
        RevitTaskExecutor revit,
        ProgressWindowService progress,
        ILogger<TepManager> logger)
    {
        _viewModel = viewModel;
        _view = view;
        _runner = runner;
        _revit = revit;
        _progress = progress;
        _logger = logger;

        // Bind the view to this exact view model: the container resolves the singletons, so the
        // view must not resolve its own second instance.
        _view.DataContext = viewModel;
        IsCreated = true;

        // The «ТЭП» tab asks the manager for the run: the calculation must happen on the Revit thread,
        // which the view model cannot reach from the WPF window. «Корпус» в окне переключает отчёт по
        // уже прочитанному снимку (у каждого корпуса свои ТЭП).
        viewModel.PositionsTab.CalculateHandler = CalculateAsync;
        viewModel.PositionsTab.SelectCorpusHandler = SelectCorpusAsync;

        // Смена метода расчёта у позиции на вкладке «Позиции» пересчитывает отчёт по снимку последнего
        // прогона: модель повторно не читается, а значения позиций обновляются выбранным методом.
        viewModel.PositionsTab.RecalculateHandler = RecalculateAsync;

        // Проверка расчёта в модели: создание проверочных элементов (стены периметра/площади
        // поверхности, объёмы этажей, площади по контурам) и их удаление — на Revit-потоке.
        viewModel.PositionsTab.ShowContourHandler = ShowContourAsync;
        viewModel.PositionsTab.RemoveContoursHandler = RemoveContoursAsync;

        // Построение сразу всех проверочных элементов расчёта одной кнопкой: стены периметра НЧ/ПЧ,
        // объёмы этажей и перекрытия по контурам — по выбранным методам позиций.
        viewModel.PositionsTab.BuildAllElementsHandler = BuildAllCheckElementsAsync;

        // Вкладка «Результаты»: подсчёт проверочных элементов в модели — на Revit-потоке, по запросу
        // вкладки (открытие окна, после расчёта и после каждой операции).
        viewModel.ResultsTab.RefreshCountsHandler = CountCheckElementsAsync;
    }

    /// <summary>Runs the command and shows the window modelessly.</summary>
    /// <param name="uiApplication">The live Revit UI application.</param>
    public void Run(UIApplication uiApplication)
    {
        _uiApplication = uiApplication;

        // Captured in the command context: the key identifies the document the window is looking at,
        // and the calculation refuses to run for another document.
        _documentKey = DocumentIdentity.Key(uiApplication.ActiveUIDocument?.Document);

        _viewModel.Initialize(uiApplication);
        _view.ShowOwned(uiApplication.MainWindowHandle);
        _windowShown = true;
        _logger.LogInformation("Tep window shown.");
    }

    /// <summary>
    ///     Runs the ТЭП calculation on the Revit thread for the document the window was opened on and one
    ///     corpus of it: every corpus has its own ТЭП. Returns <see langword="null" /> when there is no
    ///     active document, when the active document changed since the window was shown, or when the run
    ///     was cancelled during shutdown.
    /// </summary>
    /// <param name="settings">The calculation settings collected from the «Настройки» tab.</param>
    /// <param name="corpus">The corpus selected in the window; <see langword="null" /> for the first one.</param>
    public async Task<TepCalculationResult?> CalculateAsync(TepSettings settings, string? corpus)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var uiApplication = _uiApplication;
        if (uiApplication is null) return null;

        // A local token links the run to the session: plugin shutdown cancels the waiting window.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_session.Token);

        var completion = new TaskCompletionSource<TepCalculationResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;

        // Post returns immediately; the completion source carries the Revit thread's outcome back to
        // the waiting window without blocking the WPF thread.
        _revit.Post(() => RunCalculation(uiApplication, expectedDocumentKey, settings, corpus, cancellation.Token, completion));

        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Recalculates the report for another corpus from the snapshot of the last run, so switching the
    ///     corpus in the window does not read the model again. The active document is verified on the
    ///     Revit thread, the Core calculation itself runs in the background (it does not touch the API).
    ///     Returns <see langword="null" /> when the window is not bound to a calculated document any more.
    /// </summary>
    /// <param name="corpus">The corpus selected in the window.</param>
    public async Task<TepCalculationResult?> SelectCorpusAsync(string corpus)
    {
        if (string.IsNullOrWhiteSpace(corpus)) return null;

        var uiApplication = _uiApplication;
        var snapshot = _lastSnapshot;
        var settings = _lastSettings;
        var warnings = _lastWarnings;
        if (uiApplication is null || snapshot is null || settings is null || warnings is null) return null;

        var completion = new TaskCompletionSource<TepCalculationResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;

        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                if (uiDocument is null)
                {
                    completion.TrySetResult(null);
                    return;
                }

                var documentKey = DocumentIdentity.Key(uiDocument.Document);
                if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
                {
                    completion.TrySetResult(null);
                    return;
                }

                // The Core calculator works on the snapshot only: run it off the Revit thread, so the
                // model's UI is not blocked by the contour unions of all floors.
                Task.Run(() =>
                {
                    try
                    {
                        var result = _runner.Recalculate(snapshot, settings, warnings, corpus);
                        _lastReport = result.Report;
                        completion.TrySetResult(result);
                    }
                    catch (Exception exception)
                    {
                        completion.TrySetException(exception);
                    }
                });
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });

        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Пересчитывает отчёт по уже прочитанному снимку модели после смены метода расчёта у позиции:
    ///     модель повторно не читается. Активный документ проверяется на Revit-потоке, сам расчёт Core
    ///     выполняется в фоне (он не обращается к API). Возвращает <see langword="null" />, если снимка
    ///     ещё нет или окно больше не привязано к посчитанному документу.
    /// </summary>
    /// <param name="settings">Настройки расчёта с выбранным методом (собраны из «Настройки»/«Позиции»).</param>
    public async Task<TepCalculationResult?> RecalculateAsync(TepSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        var uiApplication = _uiApplication;
        var snapshot = _lastSnapshot;
        var warnings = _lastWarnings;
        if (uiApplication is null || snapshot is null || warnings is null) return null;

        var completion = new TaskCompletionSource<TepCalculationResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;

        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                if (uiDocument is null)
                {
                    completion.TrySetResult(null);
                    return;
                }

                var documentKey = DocumentIdentity.Key(uiDocument.Document);
                if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
                {
                    completion.TrySetResult(null);
                    return;
                }

                // Core-калькулятор работает только по снимку: считаем вне Revit-потока, чтобы объединения
                // контуров всех этажей не блокировали UI модели.
                Task.Run(() =>
                {
                    try
                    {
                        var result = _runner.Recalculate(snapshot, settings, warnings, string.Empty);
                        _lastReport = result.Report;
                        _lastSettings = settings;
                        completion.TrySetResult(result);
                    }
                    catch (Exception exception)
                    {
                        completion.TrySetException(exception);
                    }
                });
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });

        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Строит проверочные элементы позиции и выделяет в модели исходные элементы контура — плиты
    ///     и стены, по которым он построен. Возвращает <see langword="null" />, если окно не привязано
    ///     к Revit-сессии.
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    public async Task<TepContourDemoResult?> ShowContourAsync(string positionId)
    {
        var uiApplication = _uiApplication;
        TepReport? report = _lastReport;
        TepSettings? settings = _lastSettings;
        if (uiApplication is null || report is null || settings is null)
            return new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — контуров для показа ещё нет.");

        var completion = new TaskCompletionSource<TepContourDemoResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;
        _revit.Post(() => RunContourDemo(uiApplication, report, settings, positionId, _lastSnapshot, expectedDocumentKey, completion));
        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Удаляет проверочные элементы, созданные плагином в активном документе.
    /// </summary>
    public async Task<TepContourDemoResult?> RemoveContoursAsync()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null)
            return new TepContourDemoResult(error: "Окно плагина не привязано к Revit-сессии.");

        var completion = new TaskCompletionSource<TepContourDemoResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;
        _revit.Post(() => RunContourDemo(uiApplication, null, null, null, null, expectedDocumentKey, completion));
        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Строит в активном документе сразу ВСЕ проверочные элементы расчёта: стены периметра НЧ/ПЧ,
    ///     проверочные объёмы этажей и перекрытия по контурам — по выбранным методам позиций
    ///     (плитный метод 6/7/12/13/14 даёт стены/объёмы, контурный — перекрытия по контурам ГНС).
    ///     Повторный вызов заменяет/переиспользует элементы, а не копирует их. Возвращает
    ///     <see langword="null" />, если окно не привязано к Revit-сессии.
    /// </summary>
    public async Task<TepContourDemoResult?> BuildAllCheckElementsAsync()
    {
        var uiApplication = _uiApplication;
        TepReport? report = _lastReport;
        TepSettings? settings = _lastSettings;
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (uiApplication is null || report is null || settings is null || snapshot is null)
            return new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — проверочных элементов для построения ещё нет.");

        var completion = new TaskCompletionSource<TepContourDemoResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;
        _revit.Post(() => RunBuildAllCheckElements(uiApplication, report, settings, expectedDocumentKey, completion));
        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Считает проверочные элементы плагина в активном документе для вкладки «Результаты»: сколько
    ///     их всего и по каким кодам позиций. Выполняется на Revit-потоке, модель только читается.
    ///     Возвращает <see langword="null" />, если окно не привязано к активному документу.
    /// </summary>
    public async Task<TepCheckElementsReport?> CountCheckElementsAsync()
    {
        var uiApplication = _uiApplication;
        if (uiApplication is null) return null;

        var completion = new TaskCompletionSource<TepCheckElementsReport?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var expectedDocumentKey = _documentKey;

        _revit.Post(() =>
        {
            try
            {
                var uiDocument = uiApplication.ActiveUIDocument;
                if (uiDocument is null)
                {
                    completion.TrySetResult(null);
                    return;
                }

                // Ключ считается в этом контексте API: обёртка документа между контекстами нестабильна.
                var documentKey = DocumentIdentity.Key(uiDocument.Document);
                if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
                {
                    completion.TrySetResult(null);
                    return;
                }

                completion.TrySetResult(_checkElements.Count(uiDocument.Document));
            }
            catch (Exception exception)
            {
                completion.TrySetException(exception);
            }
        });

        return await completion.Task.ConfigureAwait(true);
    }

    /// <summary>
    ///     Cancels the run in flight (if any) and stops accepting new runs. Called by the plugin's
    ///     <c>OnShutdown</c>: the progress window closes with the session, there is no one left to
    ///     receive the result.
    /// </summary>
    public void CancelCalculations()
    {
        try
        {
            _session.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already cancelled and disposed during shutdown.
        }
    }

    /// <summary>
    ///     Closes the progress window if it is still open (for example, when the session is being shut
    ///     down while no run is in flight). Safe to call when the window was never shown.
    /// </summary>
    public void CloseProgress()
    {
        try
        {
            _progress.Close();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: не удалось закрыть окно прогресса.");
        }
    }

    /// <summary>
    ///     Closes the plugin window (the window is modeless: closing hides it). Called by the hot-reload
    ///     loader before a freshly built assembly replaces this one, so only one ТЭП window stays visible.
    ///     Runs on the Revit UI thread, the same thread that created the window.
    /// </summary>
    public void CloseWindow()
    {
        if (!IsCreated) return;

        try
        {
            if (_view.Dispatcher.CheckAccess()) _view.Close();
            else _view.Dispatcher.Invoke(_view.Close);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: не удалось закрыть окно при горячей перезагрузке.");
        }
    }

    /// <summary>
    ///     Saves the window geometry into the plugin settings when the window was shown at least once.
    ///     The views are transient, so the manager's own window is persisted instead of resolving a
    ///     fresh never-shown one that would overwrite stored geometry with its XAML defaults. Called
    ///     by the plugin's <c>OnShutdown</c>: WPF does not raise <c>Closing</c> for plugin windows on
    ///     Revit exit, so a session closed without hiding the window would silently drop the geometry.
    /// </summary>
    public static void PersistGeometryIfShown()
    {
        if (!_windowShown) return;

        Host.TryGetService<TepManager>()?._view.PersistGeometry();
    }

    /// <summary>
    ///     Executes one calculation run in the Revit API context and reports the result through the
    ///     completion source.
    /// </summary>
    private void RunCalculation(
        UIApplication uiApplication,
        string? expectedDocumentKey,
        TepSettings settings,
        string? corpus,
        CancellationToken cancellationToken,
        TaskCompletionSource<TepCalculationResult?> completion)
    {
        try
        {
            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                completion.TrySetResult(null);
                return;
            }

            // The key is computed in this API context: a document wrapper is not stable across
            // contexts, and element ids only mean something in the document that produced them.
            var documentKey = DocumentIdentity.Key(uiDocument.Document);
            if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
            {
                completion.TrySetResult(null);
                return;
            }

            _progress.Show("Расчёт ТЭП", uiApplication.MainWindowHandle);
            var result = _runner.Run(uiDocument, settings, corpus, new TepProgressAdapter(_progress), cancellationToken);
            _lastReport = result.Report;
            _lastSettings = settings;
            _lastSnapshot = result.Snapshot;
            _lastWarnings = result.Warnings;
            completion.TrySetResult(result);
        }
        catch (OperationCanceledException)
        {
            completion.TrySetResult(null);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось рассчитать ТЭП.");
            completion.TrySetException(exception);
        }
        finally
        {
            // Strictly after the run: a modal Revit dialog must not appear over a progress window at 100 %.
            _progress.Close();
        }
    }

    /// <summary>
    ///     Выполняет создание/удаление проверочных перекрытий в контексте Revit API. После создания
    ///     выделяет в модели исходные элементы контура — плиты и стены, по которым он построен, —
    ///     чтобы проверяющий видел данные расчёта, а не только созданную обобщённую модель.
    /// </summary>
    private void RunContourDemo(
        UIApplication uiApplication,
        TepReport? report,
        TepSettings? settings,
        string? positionId,
        TepModelSnapshot? snapshot,
        string? expectedDocumentKey,
        TaskCompletionSource<TepContourDemoResult?> completion)
    {
        try
        {
            // Диалоги и предупреждения Revit на время создания проверочных элементов подавляются:
            // иначе предупреждение Revit (например, о пересечении/недопустимом контуре) открывается
            // модально поверх окна и операция «зависает», а контур так и не показывается.
            using var dialogSuppression = RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok);

            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                completion.TrySetResult(new TepContourDemoResult(error: "Нет активного документа Revit."));
                return;
            }

            var documentKey = DocumentIdentity.Key(uiDocument.Document);
            if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
            {
                completion.TrySetResult(new TepContourDemoResult(
                    error: "Окно плагина открыто на другом документе — откройте окно плагина на нужной модели."));
                return;
            }

            TepContourDemoResult result;
            if (positionId is null)
            {
                TepContourDemoResult floors = _contourDemo.RemoveAll(uiDocument.Document);
                TepPlinthPerimeterResult walls = _plinthPerimeter.RemoveAll(uiDocument.Document);
                TepFloorVolumeResult volumes = _floorVolumes.RemoveAll(uiDocument.Document);
                var messages = new List<string>(floors.Messages);
                messages.AddRange(walls.Messages);
                messages.AddRange(volumes.Messages);
                if (!string.IsNullOrEmpty(floors.Error)) messages.Add(floors.Error!);
                if (!string.IsNullOrEmpty(walls.Error)) messages.Add(walls.Error!);
                if (!string.IsNullOrEmpty(volumes.Error)) messages.Add(volumes.Error!);
                result = new TepContourDemoResult(Array.Empty<long>(), messages);
            }
            else if (IsVolumePosition(positionId))
            {
                // Позиции 13/14: при методе по плитам КР кнопка выделяет построенные плагином
                // проверочные объёмы этажей; при контурном методе (по ГНС) — проверочные площади по
                // контурам этажей отчёта, как для остальных геометрических позиций.
                if (report is null || settings is null)
                {
                    completion.TrySetResult(new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — проверочных объёмов ещё нет."));
                    return;
                }

                result = UsesSlabFloorsVolumeMethod(report, positionId)
                    ? ShowFloorVolumes(uiDocument, settings, aboveGround: string.Equals(positionId, "volume-above-ground", StringComparison.Ordinal))
                    : ShowContours(uiDocument, report, settings, positionId);
            }
            else if (IsPerimeterPosition(positionId))
            {
                // Позиции 6, 7 и 12: основной метод считает по стене, построенной плагином по контуру
                // плиты КР, — кнопка выделяет именно эти элементы (6 — стены плиты над цоколем, 12 — стены
                // всех надземных этажей, 7 — стена уровня ПЧ). При контурном методе (по ГНС) периметры 6/7
                // остаются стенами: проверочные стены строятся по контуру ГНС (периметр — это длина
                // стены, а не площадь); у позиции 12 при контурном методе — проверочные площади.
                if (report is null || settings is null)
                {
                    completion.TrySetResult(new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — стен периметра ещё нет."));
                    return;
                }

                if (!UsesSlabWallPerimeterMethod(report, positionId))
                {
                    result = IsContourPerimeterPosition(positionId)
                        ? ShowContourPerimeterWalls(uiDocument, report, settings, positionId)
                        : ShowContours(uiDocument, report, settings, positionId);
                }
                else if (string.Equals(positionId, "perimeter-above-ground", StringComparison.Ordinal))
                {
                    // Позиция 6: стены того этажа, по плите которого считается периметр — по умолчанию
                    // плита над цоколем (2-й этаж, линия наружных колонн), у альтернативного метода —
                    // плита 1-го этажа.
                    result = ShowPerimeterWalls(uiDocument, settings, aboveGround: true, onlyFloor: PlinthPerimeterCheckFloor(report));
                }
                else if (string.Equals(positionId, "perimeter-underground", StringComparison.Ordinal))
                {
                    result = ShowPerimeterWalls(uiDocument, settings, aboveGround: false, onlyFloor: null);
                }
                else
                {
                    // Позиция 12 при плитном методе: отдельный комплект стен площади поверхности НЧ
                    // (свой маркер/марка, тип с кодом 777.12), а не стены периметра НЧ (позиция 6).
                    result = ShowSurfaceWalls(uiDocument, settings);
                }
            }
            else
            {
                if (report is null || settings is null)
                {
                    completion.TrySetResult(new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — контуров для показа ещё нет."));
                    return;
                }

                // Проверочные площади строятся по контуру позиции (площади 1–5, контурные методы 12–14,
                // остальные геометрические позиции) — у каждой свой код проверочного элемента.
                result = ShowContours(uiDocument, report, settings, positionId);
            }

            completion.TrySetResult(WithModelCounts(uiDocument.Document, result));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось показать/удалить проверочные перекрытия.");
            completion.TrySetResult(new TepContourDemoResult(error: exception.Message));
        }
    }

    /// <summary>
    ///     Выполняет построение всех проверочных элементов в контексте Revit API: стены периметра НЧ/ПЧ
    ///     (если позиции 6/7 считаются плитными методами), отдельный комплект стен площади поверхности
    ///     (позиция 12, плитный метод), объёмы этажей (если 13/14 считаются методами по плитам КР) и
    ///     проверочные площади по контурам остальных геометрических позиций. Ошибка одной части не
    ///     прерывает остальные: она попадает в сообщения результата.
    /// </summary>
    /// <param name="uiApplication">Живой UI-application Revit.</param>
    /// <param name="report">Отчёт последнего прогона: по методам позиций выбирается вид проверочной геометрии.</param>
    /// <param name="settings">Настройки расчёта для проверочных элементов.</param>
    /// <param name="expectedDocumentKey">Ключ документа, на котором открыто окно плагина.</param>
    /// <param name="completion">Куда передаётся результат построения.</param>
    private void RunBuildAllCheckElements(
        UIApplication uiApplication,
        TepReport report,
        TepSettings settings,
        string? expectedDocumentKey,
        TaskCompletionSource<TepContourDemoResult?> completion)
    {
        try
        {
            // Диалоги и предупреждения Revit на время построения проверочной геометрии подавляются — как
            // при показе контура: предупреждение, открытое модально поверх окна, «вешает» операцию.
            using var dialogSuppression = RevitContext.BeginDialogSuppressionScope(TaskDialogResult.Ok);

            var uiDocument = uiApplication.ActiveUIDocument;
            if (uiDocument is null)
            {
                completion.TrySetResult(new TepContourDemoResult(error: "Нет активного документа Revit."));
                return;
            }

            var documentKey = DocumentIdentity.Key(uiDocument.Document);
            if (!string.Equals(documentKey, expectedDocumentKey, StringComparison.Ordinal))
            {
                completion.TrySetResult(new TepContourDemoResult(
                    error: "Окно плагина открыто на другом документе — откройте окно плагина на нужной модели."));
                return;
            }

            var messages = new List<string>();
            var ids = new List<long>();
            var wallCount = 0;
            var surfaceWallCount = 0;
            var volumeCount = 0;

            // Контекст расчёта высот нужен проверочным площадям контурных методов (13/14 — площадь ×
            // высота этажа, 12 — периметр × высота): один контекст на весь прогон построения, а не на
            // каждый этаж (карта этажей строится один раз).
            TepCalculationContext? checkContext = CreateCheckContext();
            TepModelSnapshot? snapshot = _lastSnapshot;

            // (a) Стены периметра: периметр — это длина стены при любом методе. Плитный метод позиции 6
            // даёт стены по периметру плит КР (код 777.06), контурный — проверочные стены по внешнему
            // контуру ГНС. Позиция 12 при плитном методе получает свой, отдельный комплект стен площади
            // поверхности НЧ (код 777.12): геометрия та же, но у позиции свои элементы.
            if (UsesSlabWallPerimeterMethod(report, "perimeter-above-ground"))
            {
                TepContourDemoResult built = BuildPerimeterWalls(uiDocument, settings, aboveGround: true);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Стены периметра НЧ: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    wallCount += built.CreatedElementIds.Count;
                }
            }
            else
            {
                // Позиция 6 считается по контуру ГНС: проверочная геометрия — тоже стены по контуру.
                TepContourDemoResult built = BuildContourPerimeterWalls(uiDocument, report, settings, aboveGround: true);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Стены периметра НЧ по контуру ГНС: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    wallCount += built.CreatedElementIds.Count;
                }
            }

            if (UsesSlabWallPerimeterMethod(report, "perimeter-underground"))
            {
                TepContourDemoResult built = BuildPerimeterWalls(uiDocument, settings, aboveGround: false);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Стены периметра ПЧ: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    wallCount += built.CreatedElementIds.Count;
                }
            }
            else
            {
                // Позиция 7 считается по контуру ГНС: проверочная геометрия — тоже стены по контуру.
                TepContourDemoResult built = BuildContourPerimeterWalls(uiDocument, report, settings, aboveGround: false);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Стены периметра ПЧ по контуру ГНС: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    wallCount += built.CreatedElementIds.Count;
                }
            }

            // Позиция 12 при плитном методе: отдельный комплект стен площади поверхности НЧ.
            if (UsesSlabWallPerimeterMethod(report, "surface-area-above"))
            {
                TepContourDemoResult built = BuildSurfaceWalls(uiDocument, settings);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Стены площади поверхности НЧ: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    surfaceWallCount += built.CreatedElementIds.Count;
                }
            }

            // (b) Проверочные объёмы этажей: только для методов по плитам КР (13/14). BuildAll строит
            // (или переиспользует) объёмы всех этажей сразу — при контурном методе хотя бы одной из
            // позиций они тоже нужны для полного комплекта проверочной геометрии расчёта.
            if (UsesSlabFloorsVolumeMethod(report, "volume-above-ground")
                || UsesSlabFloorsVolumeMethod(report, "volume-underground"))
            {
                TepContourDemoResult built = BuildFloorVolumes(uiDocument, settings);
                messages.AddRange(built.Messages);
                if (built.HasError) messages.Add("Проверочные объёмы этажей: " + built.Error);
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    volumeCount += built.CreatedElementIds.Count;
                }
            }

            // (c) Проверочные площади по контурам: все геометрические позиции, чья проверочная
            // геометрия ещё не построена стенами/объёмами (включая контурные методы 6/7/12/13/14).
            // У каждой позиции свой код проверочного элемента (777.NN) и своя величина: площадь контура
            // для позиций 1–5, площадь × высота этажа для 13/14, периметр × высота этажа для 12.
            var areaCount = 0;
            List<TepCheckFloorArea> areas = snapshot is null || checkContext is null
                ? new List<TepCheckFloorArea>()
                : CollectCheckAreas(report, settings, snapshot, checkContext, messages);
            if (areas.Count == 0)
            {
                messages.Add("Проверочные площади не построены: в отчёте нет контуров этажей для показа.");
            }
            else
            {
                // Сервис сам заменяет предыдущие проверочные площади: повторное построение не копит их.
                TepContourDemoResult built = _contourDemo.Create(
                    uiDocument.Document, areas, settings, corpus: snapshot!.DefaultCorpus);
                messages.AddRange(built.Messages);
                if (built.HasError)
                {
                    messages.Add("Проверочные площади: " + built.Error);
                }
                else
                {
                    ids.AddRange(built.CreatedElementIds);
                    areaCount = built.CreatedElementIds.Count;
                }
            }

            if (ids.Count == 0)
            {
                completion.TrySetResult(WithModelCounts(uiDocument.Document, new TepContourDemoResult(
                    messages,
                    "Проверочные элементы не построены: в отчёте нет проверочной геометрии — выполните расчёт заново."
                    + Details(messages))));
                return;
            }

            SelectAndShow(uiDocument, ids);
            var resultMessages = new List<string>(messages.Count + 1)
            {
                "Построены и выделены проверочные элементы: стены периметра — " + wallCount
                + " участков, стены площади поверхности — " + surfaceWallCount
                + ", объёмы этажей — " + volumeCount + ", проверочные площади — " + areaCount + "."
            };
            resultMessages.AddRange(messages);
            completion.TrySetResult(WithModelCounts(
                uiDocument.Document, new TepContourDemoResult(ids, resultMessages)));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tep: не удалось построить все проверочные элементы.");
            completion.TrySetResult(new TepContourDemoResult(error: exception.Message));
        }
    }

    /// <summary>
    ///     Прикладывает к результату операции подсчёт проверочных элементов, оставшихся в модели:
    ///     вкладка «Результаты» показывает его в сводке и по позициям, а строка состояния остаётся
    ///     короткой. Ошибки операции не пересчитываются — там показывать нечего.
    /// </summary>
    private TepContourDemoResult WithModelCounts(Document document, TepContourDemoResult result) =>
        result.HasError ? result : result.WithModelCounts(_checkElements.Count(document));

    /// <summary>
    ///     Контекст расчёта высот для проверочных площадей: один на прогон построения, чтобы карта
    ///     этажей не строилась заново на каждый этаж. <see langword="null" /> — снимка/настроек ещё нет.
    /// </summary>
    private TepCalculationContext? CreateCheckContext()
    {
        TepModelSnapshot? snapshot = _lastSnapshot;
        TepSettings? settings = _lastSettings;
        if (snapshot is null || settings is null) return null;

        return new TepCalculationContext(snapshot, settings, _lastWarnings ?? Array.Empty<string>());
    }

    /// <summary>
    ///     Собирает проверочные площади всех позиций отчёта, у которых есть этажи для показа, кроме
    ///     позиций, чья геометрия уже построена стенами периметра или объёмами этажей. Дедупликация
    ///     контуров — только внутри позиции: разные позиции нередко ссылаются на один и тот же этаж и
    ///     строят по нему свои проверочные элементы со своими кодами (это нормально).
    /// </summary>
    /// <param name="report">Отчёт последнего прогона.</param>
    /// <param name="settings">Настройки расчёта для построения контуров плит/фундаментных плит.</param>
    /// <param name="snapshot">Снимок последнего прогона.</param>
    /// <param name="context">Контекст расчёта высот этажей (общий на прогон построения).</param>
    /// <param name="messages">Сообщения прогона: причины, по которым величина взята без высоты этажа.</param>
    private static List<TepCheckFloorArea> CollectCheckAreas(
        TepReport report,
        TepSettings settings,
        TepModelSnapshot snapshot,
        TepCalculationContext context,
        List<string> messages)
    {
        var areas = new List<TepCheckFloorArea>();
        foreach (TepPositionResult position in report.Positions)
        {
            string positionId = position.Position.Id;
            IReadOnlyList<int> floors = position.Result.DemonstrableFloors;
            if (floors.Count == 0) continue;

            // Геометрия этих позиций уже построена на шагах (a) и (b): стены периметра и объёмы этажей.
            // Периметры НЧ/ПЧ проверяются стенами при любом методе (плитном и контурном) — периметр это
            // длина стены, поэтому проверочных площадей по ним не строим. Позиция 12 — только при
            // плитном методе (при контурном её проверочная геометрия — площади по контурам).
            if (IsContourPerimeterPosition(positionId)) continue;
            if (IsPerimeterPosition(positionId) && UsesSlabWallPerimeterMethod(report, positionId)) continue;
            if (IsVolumePosition(positionId) && UsesSlabFloorsVolumeMethod(report, positionId)) continue;

            TepCheckElementCode? code = TepCheckElementCatalog.FindByPosition(positionId);
            if (code is null) continue;

            areas.AddRange(BuildPositionAreas(report, snapshot, settings, positionId, code, floors, context, messages));
        }

        return areas;
    }

    /// <summary>
    ///     Строит проверочные площади одной позиции: контуры её этажей (для позиции 3 — контуры
    ///     фундаментных плит, для 2/4/5 — контуры плит этажей, для остальных — контур ГНС этажа отчёта),
    ///     причём этаж берётся один раз — внутри позиции. Величина площади зависит от кода позиции:
    ///     у 1–5 это площадь контура, у 13/14 — площадь × высота этажа, у 12 — периметр × высота этажа;
    ///     если высоту этажа определить нельзя, пишется площадь контура и предупреждение.
    /// </summary>
    private static List<TepCheckFloorArea> BuildPositionAreas(
        TepReport report,
        TepModelSnapshot snapshot,
        TepSettings settings,
        string positionId,
        TepCheckElementCode code,
        IReadOnlyList<int> floors,
        TepCalculationContext context,
        List<string> messages)
    {
        var areas = new List<TepCheckFloorArea>(floors.Count);
        var knownFloors = new HashSet<int>();
        foreach (TepFloorContour contour in ContoursOfPosition(report, snapshot, settings, positionId, floors))
        {
            if (!knownFloors.Add(contour.FloorNumber)) continue;
            areas.Add(CreateCheckArea(contour, code, context, messages));
        }

        return areas;
    }

    /// <summary>
    ///     Контуры этажей позиции: фундаментные плиты (позиция 3), плиты перекрытия КР (2/4/5) — по ним
    ///     взяты площадь/объём; остальные позиции показывают контур ГНС этажа из отчёта с отметкой
    ///     уровня из снимка.
    /// </summary>
    private static IEnumerable<TepFloorContour> ContoursOfPosition(
        TepReport report,
        TepModelSnapshot snapshot,
        TepSettings settings,
        string positionId,
        IReadOnlyList<int> floors)
    {
        if (string.Equals(positionId, "area-foundation-slab", StringComparison.Ordinal))
        {
            foreach (TepFloorContour contour in BuildFoundationFloorContours(snapshot, settings, floors)) yield return contour;
            yield break;
        }

        if (IsPlateAreaPosition(positionId))
        {
            foreach (TepFloorContour contour in BuildPlateFloorContours(snapshot, settings, floors)) yield return contour;
            yield break;
        }

        foreach (int floorNumber in floors)
        {
            TepFloorContour? contour = report.FindFloorContour(floorNumber);
            if (contour is not null) yield return WithSnapshotElevation(contour, snapshot);
        }
    }

    /// <summary>
    ///     Проверочная площадь с расчётной величиной позиции: у 1–5 — площадь контура; у 13/14 —
    ///     площадь × высота этажа; у 12 — периметр контура × высота этажа. Высоту этажа даёт Core
    ///     (<see cref="TepFloorHeights.Resolve" />) по тому же контексту расчёта; если её нет —
    ///     величина равна площади контура, а причина попадает в сообщения прогона.
    /// </summary>
    private static TepCheckFloorArea CreateCheckArea(
        TepFloorContour contour,
        TepCheckElementCode code,
        TepCalculationContext context,
        List<string> messages)
    {
        if (code.Order is >= 1 and <= 5) return new TepCheckFloorArea(contour, code, contour.AreaSquareMeters);

        double? height = TepFloorHeights.Resolve(context, contour.FloorNumber).HeightMeters;
        if (height is null)
        {
            messages.Add("Этаж " + FloorNumberParser.Format(contour.FloorNumber)
                         + ": высота этажа не определена — проверочная площадь " + code.Code
                         + " построена по площади контура.");
            return new TepCheckFloorArea(contour, code, contour.AreaSquareMeters);
        }

        double value = code.Order == 12
            ? contour.PerimeterMeters * height.Value
            : contour.AreaSquareMeters * height.Value;
        return new TepCheckFloorArea(contour, code, value);
    }

    /// <summary>
    ///     Строит проверочные площади позиции и сразу выделяет их в модели: проверяющий видит именно
    ///     построенную плагином геометрию типа позиции («ТЭП 777.NN»), а не элементы исходной модели.
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором строятся проверочные площади.</param>
    /// <param name="report">Отчёт последнего прогона: из него берутся этажи и их контуры.</param>
    /// <param name="settings">Настройки расчёта для проверочных элементов.</param>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    private TepContourDemoResult ShowContours(
        UIDocument uiDocument,
        TepReport report,
        TepSettings settings,
        string positionId)
    {
        TepPositionResult? position = report.Find(positionId);
        IReadOnlyList<int> floors = position?.Result.DemonstrableFloors ?? Array.Empty<int>();
        if (floors.Count == 0)
        {
            return new TepContourDemoResult(
                error: "Для этой позиции нельзя показать контур: она не геометрическая или контур не построен.");
        }

        TepCheckElementCode? code = TepCheckElementCatalog.FindByPosition(positionId);
        TepModelSnapshot? snapshot = _lastSnapshot;
        TepCalculationContext? context = CreateCheckContext();
        if (code is null || snapshot is null || context is null)
        {
            return new TepContourDemoResult(error: "В отчёте нет кода проверочного элемента позиции — выполните расчёт заново.");
        }

        var messages = new List<string>();
        List<TepCheckFloorArea> areas = BuildPositionAreas(report, snapshot, settings, positionId, code, floors, context, messages);
        if (areas.Count == 0)
        {
            string reason = string.Equals(positionId, "area-foundation-slab", StringComparison.Ordinal)
                ? "Не удалось прочитать контуры фундаментных плит — площадь не из чего показать."
                : IsPlateAreaPosition(positionId)
                    ? "Не удалось прочитать контуры плит перекрытия КР — площади не из чего показать."
                    : "В отчёте нет контуров выбранных этажей — выполните расчёт заново.";
            return new TepContourDemoResult(messages, reason);
        }

        TepContourDemoResult result = _contourDemo.Create(uiDocument.Document, areas, settings, corpus: snapshot.DefaultCorpus);
        if (result.HasError || result.CreatedElementIds.Count == 0)
        {
            var failedMessages = new List<string>(messages);
            failedMessages.AddRange(result.Messages);
            return new TepContourDemoResult(failedMessages, result.Error);
        }

        SelectAndShow(uiDocument, result.CreatedElementIds);
        var resultMessages = new List<string>(messages);
        resultMessages.AddRange(result.Messages);
        resultMessages.Add("Выделены построенные плагином проверочные элементы позиции " + code.Code
                           + ": " + result.CreatedElementIds.Count + ".");
        return new TepContourDemoResult(result.CreatedElementIds, resultMessages);
    }

    /// <summary>
    ///     Дополняет контур отметкой уровня из снимка. У контуров ГНС (<see cref="TepFloorGeometry" />)
    ///     отметка не записывается, а проверочной площади она нужна, чтобы поставить перекрытие на
    ///     ближайший уровень, когда уровня этого этажа в активном документе нет (например, контур ПЧ
    ///     из связи в надземной модели АР).
    /// </summary>
    private static TepFloorContour WithSnapshotElevation(TepFloorContour contour, TepModelSnapshot? snapshot)
    {
        if (contour.ElevationMeters is not null || snapshot is null) return contour;

        double? elevation = null;
        foreach (TepLevelInfo level in snapshot.Levels)
        {
            int? number = level.FloorNumber ?? FloorNumberParser.ParseLevelName(level.Name);
            if (number != contour.FloorNumber) continue;

            elevation = level.ElevationMeters;
            break;
        }

        if (elevation is null) return contour;

        return new TepFloorContour(
            contour.FloorNumber, contour.HasValue, contour.AreaSquareMeters, contour.PerimeterMeters,
            contour.OuterContourCount, contour.HoleCount, contour.SlabCount, contour.WallCount,
            contour.Source, contour.DocumentKeys, contour.Note, contour.OuterContours,
            contour.SourceElements, contour.FoundationSlabCount, contour.WallTypeCodes,
            contour.PlatesAreaSquareMeters, elevation);
    }

    /// <summary>Позиция считается по проверочным объёмам этажей (13/14).</summary>
    private static bool IsVolumePosition(string positionId) =>
        string.Equals(positionId, "volume-above-ground", StringComparison.Ordinal)
        || string.Equals(positionId, "volume-underground", StringComparison.Ordinal);

    /// <summary>
    ///     Позиция-периметр с проверочной геометрией-стеной: 6 «Периметры НЧ» и 7 «Периметры ПЧ».
    ///     При любом методе (по плите КР или по контуру ГНС) периметр — это длина стены, поэтому
    ///     проверяется стенами, а не проверочной площадью.
    /// </summary>
    private static bool IsContourPerimeterPosition(string positionId) =>
        string.Equals(positionId, "perimeter-above-ground", StringComparison.Ordinal)
        || string.Equals(positionId, "perimeter-underground", StringComparison.Ordinal);

    /// <summary>
    ///     Проверочные контуры ГНС позиции из отчёта: этажи, для которых позиция может показать контур,
    ///     с отметкой уровня из снимка (у контуров ГНС отметка не записана). Пустой список — контуров нет.
    /// </summary>
    private List<TepFloorContour> ContoursOf(TepReport report, string positionId)
    {
        TepPositionResult? position = report.Find(positionId);
        IReadOnlyList<int> floors = position?.Result.DemonstrableFloors ?? Array.Empty<int>();
        var contours = new List<TepFloorContour>(floors.Count);
        foreach (int floorNumber in floors)
        {
            TepFloorContour? contour = report.FindFloorContour(floorNumber);
            if (contour is not null) contours.Add(WithSnapshotElevation(contour, _lastSnapshot));
        }

        return contours;
    }

    /// <summary>
    ///     Строит (или переиспользует) проверочные стены периметра НЧ/ПЧ по контуру ГНС, без выделения в
    ///     модели: для показа контура одной позиции обёртка — <see cref="ShowContourPerimeterWalls" />,
    ///     для «Построить все проверочные элементы» — вызывается напрямую.
    /// </summary>
    private TepContourDemoResult BuildContourPerimeterWalls(
        UIDocument uiDocument,
        TepReport report,
        TepSettings settings,
        bool aboveGround)
    {
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (snapshot is null)
        {
            return new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — снимка модели для стен периметра ещё нет.");
        }

        string positionId = aboveGround ? "perimeter-above-ground" : "perimeter-underground";
        List<TepFloorContour> contours = ContoursOf(report, positionId);
        if (contours.Count == 0)
        {
            return new TepContourDemoResult(
                error: "В отчёте нет контуров этажей для периметра " + (aboveGround ? "НЧ" : "ПЧ")
                       + " — выполните расчёт заново.");
        }

        return _plinthPerimeter.BuildFromContours(uiDocument.Document, snapshot, settings, contours, aboveGround);
    }

    /// <summary>
    ///     Строит проверочные стены по контуру ГНС для периметра НЧ (позиция 6) или ПЧ (позиция 7) при
    ///     контурном методе, выделяет их и сообщает суммарную длину. Периметр — это длина стены, поэтому
    ///     проверочная геометрия остаётся стеной и тогда, когда значение считается по контуру ГНС.
    /// </summary>
    private TepContourDemoResult ShowContourPerimeterWalls(
        UIDocument uiDocument,
        TepReport report,
        TepSettings settings,
        string positionId)
    {
        bool aboveGround = string.Equals(positionId, "perimeter-above-ground", StringComparison.Ordinal);
        TepContourDemoResult built = BuildContourPerimeterWalls(uiDocument, report, settings, aboveGround);
        if (built.HasError) return built;

        List<long> ids = ExistingElementIds(uiDocument.Document, built.CreatedElementIds);
        if (ids.Count == 0)
        {
            return new TepContourDemoResult(
                built.Messages, "Проверочные стены по контуру ГНС не найдены в активном документе.");
        }

        // Показ контура одной позиции всегда заменял предыдущий набор проверочных площадей (сервис
        // площадей заменяет его целиком); теперь проверочная геометрия периметра — стена, поэтому старые
        // проверочные площади (от контурного метода прошлых версий) тоже убираются, а не остаются рядом
        // со стеной.
        var messages = new List<string>(built.Messages);
        TepContourDemoResult removed = _contourDemo.RemoveAll(uiDocument.Document);
        messages.AddRange(removed.Messages);
        if (removed.HasError) messages.Add("Проверочные площади: " + removed.Error);

        SelectAndShow(uiDocument, ids);
        double totalLength = SumWallLengths(uiDocument.Document, ids);
        messages.Add((aboveGround
                ? "Выделены построенные плагином проверочные стены периметра НЧ по контуру ГНС"
                : "Выделена построенная плагином проверочная стена периметра ПЧ по контуру ГНС")
            + ": " + ids.Count + " участков; суммарная длина: " + TepValueText.Number(totalLength) + " м.");
        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>Суммарная длина стен по их id, м — для сообщения о проверочных стенах периметра.</summary>
    private static double SumWallLengths(Document document, IReadOnlyList<long> elementIds)
    {
        var total = 0.0;
        foreach (long elementId in elementIds)
        {
            if (elementId <= 0) continue;
            try
            {
                if (document.GetElement(elementId.ToElementId()) is Wall wall)
                    total += TepPlinthPerimeterService.WallLengthMeters(wall);
            }
            catch (Exception)
            {
                // id не разрешился — стену не учитываем.
            }
        }

        return total;
    }

    /// <summary>Позиция-периметр или площадь поверхности, проверяемая геометрией по стенам/контурам (6/7/12).</summary>
    private static bool IsPerimeterPosition(string positionId) =>
        string.Equals(positionId, "perimeter-above-ground", StringComparison.Ordinal)
        || string.Equals(positionId, "surface-area-above", StringComparison.Ordinal)
        || string.Equals(positionId, "perimeter-underground", StringComparison.Ordinal);

    /// <summary>
    ///     Позиция посчитана методом по стене, построенной по контуру плиты КР: для неё кнопка
    ///     «Показать контур в модели» выделяет проверочные стены, а не площади по контуру ГНС.
    /// </summary>
    private static bool UsesSlabWallPerimeterMethod(TepReport report, string positionId)
    {
        string? methodId = report.Find(positionId)?.MethodId;
        return string.Equals(methodId, TepPositionCatalog.MethodIds.PlinthPerimeterSlabWall, StringComparison.Ordinal)
               || string.Equals(methodId, TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab, StringComparison.Ordinal)
               || string.Equals(methodId, TepPositionCatalog.MethodIds.UndergroundPerimeterSlabWall, StringComparison.Ordinal)
               || string.Equals(methodId, TepPositionCatalog.MethodIds.SurfaceAreaSlabWalls, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Этаж, стены которого проверяют периметр НЧ (позиция 6): по умолчанию это плита над цоколем
    ///     (2-й этаж, линия наружных несущих колонн), у альтернативного метода «по плите 1-го этажа» —
    ///     сам цоколь. Этаж берётся из измерения снимка: у плиты, по которой посчитан периметр.
    /// </summary>
    private int PlinthPerimeterCheckFloor(TepReport report)
    {
        string? methodId = report.Find("perimeter-above-ground")?.MethodId;
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (string.Equals(methodId, TepPositionCatalog.MethodIds.PlinthPerimeterOwnSlab, StringComparison.Ordinal)
            || snapshot is null)
        {
            return TepPlinthPerimeterPicker.PlinthFloorNumber;
        }

        TepPlinthPerimeterMeasure? measure = TepPlinthPerimeterPicker.SelectFloorAbovePlinth(snapshot.SlabPerimeters);
        return measure?.FloorNumber ?? TepPlinthPerimeterPicker.PlinthFloorNumber;
    }

    /// <summary>
    ///     Позиция посчитана методом по объёмам, построенным по плитам КР: для неё кнопка «Показать
    ///     контур в модели» выделяет проверочные объёмы, а не площади по контуру ГНС.
    /// </summary>
    private static bool UsesSlabFloorsVolumeMethod(TepReport report, string positionId)
    {
        string? methodId = report.Find(positionId)?.MethodId;
        return string.Equals(methodId, TepPositionCatalog.MethodIds.VolumeAboveSlabFloors, StringComparison.Ordinal)
               || string.Equals(methodId, TepPositionCatalog.MethodIds.VolumeUndergroundSlabFloors, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Выделяет в модели стены, построенные плагином по периметру плит КР: позиции 6 (стены плиты,
    ///     по которой посчитан периметр НЧ, — по умолчанию над цоколем, 2-й этаж), 12 (стены всех
    ///     надземных этажей) и 7 (стена уровня ПЧ). Если стен ещё нет (например, окно открыто после
    ///     старого расчёта), они строятся заново по сохранённому снимку модели. Само построение выполняет
    ///     <see cref="BuildPerimeterWalls" />.
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором выделяются/строятся стены.</param>
    /// <param name="settings">Настройки расчёта: код плиты перекрытия КР и имя параметра этажа.</param>
    /// <param name="aboveGround">Часть здания: <see langword="true" /> — НЧ, <see langword="false" /> — ПЧ.</param>
    /// <param name="onlyFloor">Ограничение по этажу (позиция 6 — этаж плиты периметра); <see langword="null" /> — все этажи части.</param>
    private TepContourDemoResult ShowPerimeterWalls(
        UIDocument uiDocument,
        TepSettings settings,
        bool aboveGround,
        int? onlyFloor)
    {
        TepContourDemoResult built = BuildPerimeterWalls(uiDocument, settings, aboveGround, onlyFloor);
        if (built.HasError) return built;

        var messages = new List<string>(built.Messages);
        TepModelSnapshot? snapshot = _lastSnapshot;
        List<TepPlinthPerimeterMeasure> rings = snapshot is null
            ? new List<TepPlinthPerimeterMeasure>()
            : FilterRings(RingsOf(snapshot, aboveGround), onlyFloor);
        List<long> ids = built.CreatedElementIds.ToList();

        SelectAndShow(uiDocument, ids);
        double totalLength = rings.Sum(ring => ring.PerimeterMeters);
        string selected = aboveGround
            ? "Выделены построенные плагином стены периметра НЧ "
              + (onlyFloor is int floor
                  ? "этажа " + FloorNumberParser.Format(floor)
                  : "этажей: " + rings.Count)
            : "Выделена построенная плагином стена периметра уровня ПЧ";
        messages.Add(selected + ": " + ids.Count + " участков; суммарная длина: "
                     + TepValueText.Number(totalLength) + " м.");
        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>
    ///     Выделяет в модели стены площади поверхности НЧ (позиция 12, плитный метод) — отдельный
    ///     комплект проверочных стен с кодом 777.12: если их ещё нет (например, окно открыто после
    ///     старого расчёта), они строятся заново по сохранённому снимку модели. Само построение
    ///     выполняет <see cref="BuildSurfaceWalls" />; суммарная площадь участков — значение позиции.
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором выделяются/строятся стены.</param>
    /// <param name="settings">Настройки расчёта: код плиты перекрытия КР и имя параметра этажа.</param>
    private TepContourDemoResult ShowSurfaceWalls(UIDocument uiDocument, TepSettings settings)
    {
        TepSlabPerimeterResult rebuilt = BuildSurfacePerimeter(uiDocument, settings, out var messages);
        if (rebuilt.HasError) return new TepContourDemoResult(messages, rebuilt.Error);

        List<long> ids = ExistingElementIds(
            uiDocument.Document, rebuilt.Measures.SelectMany(measure => measure.CreatedElementIds).ToList());
        if (ids.Count == 0)
        {
            return new TepContourDemoResult(messages, "Стены площади поверхности НЧ не найдены в активном документе.");
        }

        SelectAndShow(uiDocument, ids);
        messages.Add("Выделены построенные плагином стены площади поверхности НЧ: " + ids.Count
                     + " участков; суммарная площадь: " + TepValueText.Number(SurfaceAreaSquareMeters(rebuilt.Measures))
                     + " м².");
        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>
    ///     Строит (или переиспользует) стены площади поверхности НЧ по сохранённому снимку модели — без
    ///     выделения в модели: это делает вызывающий код (показ контура позиции 12 или построение всех
    ///     проверочных элементов сразу).
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором строятся стены.</param>
    /// <param name="settings">Настройки расчёта: код плиты перекрытия КР и имя параметра этажа.</param>
    private TepContourDemoResult BuildSurfaceWalls(UIDocument uiDocument, TepSettings settings)
    {
        TepSlabPerimeterResult rebuilt = BuildSurfacePerimeter(uiDocument, settings, out var messages);
        if (rebuilt.HasError) return new TepContourDemoResult(messages, rebuilt.Error);

        List<long> ids = ExistingElementIds(
            uiDocument.Document, rebuilt.Measures.SelectMany(measure => measure.CreatedElementIds).ToList());
        if (ids.Count == 0)
        {
            return new TepContourDemoResult(messages, "Стены площади поверхности НЧ не найдены в активном документе.");
        }

        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>
    ///     Строит/переиспользует стены площади поверхности НЧ и собирает сообщения сервиса, чтобы
    ///     вызывающий код мог и выделить элементы, и посчитать их суммарную площадь.
    /// </summary>
    private TepSlabPerimeterResult BuildSurfacePerimeter(
        UIDocument uiDocument,
        TepSettings settings,
        out List<string> messages)
    {
        messages = new List<string>();
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (snapshot is null)
        {
            return new TepSlabPerimeterResult(
                messages, "Сначала выполните расчёт ТЭП — снимка модели для стен площади поверхности ещё нет.");
        }

        TepSlabPerimeterResult rebuilt = _plinthPerimeter.BuildSurfaceArea(uiDocument.Document, snapshot, settings);
        messages.AddRange(rebuilt.Messages);
        return rebuilt;
    }

    /// <summary>
    ///     Суммарная площадь стен площади поверхности, м²: длина участков каждого этажа × высота этажа
    ///     (та же величина, что записана в «Demo_Длина элемента» каждого участка).
    /// </summary>
    private double SurfaceAreaSquareMeters(IReadOnlyList<TepPlinthPerimeterMeasure> measures)
    {
        TepCalculationContext? context = CreateCheckContext();
        var total = 0.0;
        foreach (TepPlinthPerimeterMeasure measure in measures)
        {
            double? height = context is null
                ? null
                : TepFloorHeights.Resolve(context, measure.FloorNumber).HeightMeters;
            total += measure.PerimeterMeters * (height ?? TepPlinthPerimeterService.FallbackWallHeightMeters);
        }

        return total;
    }

    /// <summary>
    ///     Строит (или переиспользует) стены периметра части здания по сохранённому снимку модели —
    ///     без выделения в модели и без итогового сообщения «Выделены…»: это делает вызывающий код
    ///     (показ контура одной позиции или построение всех проверочных элементов сразу).
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором строятся стены.</param>
    /// <param name="settings">Настройки расчёта: код плиты перекрытия КР и имя параметра этажа.</param>
    /// <param name="aboveGround">Часть здания: <see langword="true" /> — НЧ, <see langword="false" /> — ПЧ.</param>
    /// <param name="onlyFloor">
    ///     Ограничение по этажу для проверки уже построенных стен: если стен нужного этажа нет, часть
    ///     перестраивается; <see langword="null" /> — проверяются все этажи части.
    /// </param>
    private TepContourDemoResult BuildPerimeterWalls(
        UIDocument uiDocument,
        TepSettings settings,
        bool aboveGround,
        int? onlyFloor = null)
    {
        var messages = new List<string>();
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (snapshot is null)
        {
            return new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — снимка модели для стен периметра ещё нет.");
        }

        List<TepPlinthPerimeterMeasure> rings = FilterRings(RingsOf(snapshot, aboveGround), onlyFloor);
        List<long> ids = ExistingElementIds(
            uiDocument.Document,
            rings.SelectMany(ring => ring.CreatedElementIds).ToList());
        if (ids.Count == 0)
        {
            TepSlabPerimeterResult rebuilt = aboveGround
                ? _plinthPerimeter.BuildAll(uiDocument.Document, snapshot, settings)
                : _plinthPerimeter.BuildUnderground(uiDocument.Document, snapshot, settings);
            messages.AddRange(rebuilt.Messages);
            if (!rebuilt.HasMeasurements)
            {
                string partName = aboveGround ? "НЧ" : "уровня ПЧ";
                return new TepContourDemoResult(
                    messages, "Не удалось построить стену периметра " + partName + ": "
                              + (rebuilt.Error ?? "стена не построена.") + Details(messages));
            }

            ApplyPerimeterSnapshot(snapshot, aboveGround, rebuilt.Measures);
            snapshot = _lastSnapshot;
            if (snapshot is not null)
            {
                rings = FilterRings(RingsOf(snapshot, aboveGround), onlyFloor);
                ids = ExistingElementIds(
                    uiDocument.Document,
                    rings.SelectMany(ring => ring.CreatedElementIds).ToList());
            }
        }

        if (ids.Count == 0)
        {
            // Причины уже собраны в messages (нет уровня, не прочитан контур, Revit откатил построение
            // и т. п.): без них сообщение «Стены периметра не найдены» ничего не объясняет пользователю.
            string missing = aboveGround
                ? "Стены периметра НЧ "
                  + (onlyFloor is int floorNumber ? "этажа " + FloorNumberParser.Format(floorNumber) : "этажей")
                  + " не найдены в активном документе."
                : "Стена периметра уровня ПЧ не найдена в активном документе.";
            return new TepContourDemoResult(messages, missing + Details(messages));
        }

        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>
    ///     Обновляет снимок модели измерениями периметров после построения стен: следующие проверочные
    ///     элементы и «Показать контур в модели» должны видеть актуальные id построенных стен.
    /// </summary>
    private void ApplyPerimeterSnapshot(
        TepModelSnapshot snapshot,
        bool aboveGround,
        IReadOnlyList<TepPlinthPerimeterMeasure> measures)
    {
        _lastSnapshot = aboveGround
            ? new TepModelSnapshot(
                snapshot.Documents,
                snapshot.Levels,
                snapshot.Elements,
                measures.FirstOrDefault(measure => measure.FloorNumber == 1),
                measures,
                snapshot.SlabVolumes,
                snapshot.UndergroundPerimeter)
            : new TepModelSnapshot(
                snapshot.Documents,
                snapshot.Levels,
                snapshot.Elements,
                snapshot.PlinthPerimeter,
                snapshot.SlabPerimeters,
                snapshot.SlabVolumes,
                measures.FirstOrDefault());
    }

    /// <summary>Измерения периметров части здания: все надземные этажи (НЧ) или уровень ПЧ.</summary>
    private static List<TepPlinthPerimeterMeasure> RingsOf(TepModelSnapshot snapshot, bool aboveGround) =>
        aboveGround ? snapshot.SlabPerimeters.ToList() : UndergroundRings(snapshot);

    /// <summary>Измерения ПЧ из снимка: одно измерение уровня ПЧ или пусто.</summary>
    private static List<TepPlinthPerimeterMeasure> UndergroundRings(TepModelSnapshot snapshot) =>
        snapshot.UndergroundPerimeter is null
            ? new List<TepPlinthPerimeterMeasure>()
            : new List<TepPlinthPerimeterMeasure> { snapshot.UndergroundPerimeter };

    /// <summary>Причины неудачи одной строкой (сообщения построения: нет уровня, контур не прочитан и т. п.).</summary>
    private static string Details(IReadOnlyList<string> messages) =>
        messages.Count == 0 ? string.Empty : " " + string.Join(" ", messages);

    /// <summary>Измерения периметров нужных этажей: одного (<paramref name="floor" />) или всех.</summary>
    private static List<TepPlinthPerimeterMeasure> FilterRings(IReadOnlyList<TepPlinthPerimeterMeasure> rings, int? floor) =>
        floor is int number ? rings.Where(ring => ring.FloorNumber == number).ToList() : rings.ToList();

    /// <summary>
    ///     Выделяет в модели проверочные объёмы этажей НЧ или ПЧ (позиции 13/14). Если объёмов ещё нет
    ///     (например, окно открыто после старого расчёта), они строятся заново по сохранённому снимку.
    ///     Само построение выполняет <see cref="BuildFloorVolumes" />.
    /// </summary>
    private TepContourDemoResult ShowFloorVolumes(UIDocument uiDocument, TepSettings settings, bool aboveGround)
    {
        TepContourDemoResult built = BuildFloorVolumes(uiDocument, settings, aboveGround);
        if (built.HasError) return built;

        var messages = new List<string>(built.Messages);
        TepModelSnapshot? snapshot = _lastSnapshot;
        List<TepFloorVolumeMeasure> volumes = snapshot is null
            ? new List<TepFloorVolumeMeasure>()
            : FilterVolumes(snapshot.SlabVolumes, aboveGround);
        List<long> ids = built.CreatedElementIds.ToList();

        SelectAndShow(uiDocument, ids);
        double totalVolume = volumes.Sum(measure => measure.VolumeCubicMeters);
        messages.Add("Выделены построенные плагином проверочные объёмы этажей " + (aboveGround ? "НЧ" : "ПЧ")
                     + ": " + ids.Count + " шт.; сумма объёмов: " + TepValueText.Number(totalVolume) + " м³.");
        return new TepContourDemoResult(ids, messages);
    }

    /// <summary>
    ///     Строит (или переиспользует) проверочные объёмы этажей по сохранённому снимку модели — без
    ///     выделения в модели и без итогового сообщения «Выделены…»: это делает вызывающий код.
    /// </summary>
    /// <param name="uiDocument">Активный UI-документ, в котором строятся объёмы.</param>
    /// <param name="settings">Настройки расчёта.</param>
    /// <param name="aboveGround">
    ///     Часть здания для проверки уже построенных объёмов: <see langword="true" /> — НЧ,
    ///     <see langword="false" /> — ПЧ, <see langword="null" /> — обе части (все объёмы снимка).
    /// </param>
    private TepContourDemoResult BuildFloorVolumes(
        UIDocument uiDocument,
        TepSettings settings,
        bool? aboveGround = null)
    {
        var messages = new List<string>();
        TepModelSnapshot? snapshot = _lastSnapshot;
        if (snapshot is null)
        {
            return new TepContourDemoResult(error: "Сначала выполните расчёт ТЭП — снимка модели для проверочных объёмов ещё нет.");
        }

        List<TepFloorVolumeMeasure> volumes = aboveGround is bool part
            ? FilterVolumes(snapshot.SlabVolumes, part)
            : snapshot.SlabVolumes.ToList();
        List<long> ids = ExistingElementIds(
            uiDocument.Document,
            volumes.SelectMany(measure => measure.CreatedElementIds).ToList());
        if (ids.Count == 0)
        {
            TepFloorVolumeResult rebuilt = _floorVolumes.BuildAll(uiDocument.Document, snapshot, settings);
            messages.AddRange(rebuilt.Messages);
            if (!rebuilt.HasMeasurements)
            {
                return new TepContourDemoResult(
                    messages, "Не удалось построить проверочные объёмы: " + (rebuilt.Error ?? "объёмы не измерены."));
            }

            _lastSnapshot = new TepModelSnapshot(
                snapshot.Documents,
                snapshot.Levels,
                snapshot.Elements,
                snapshot.PlinthPerimeter,
                snapshot.SlabPerimeters,
                rebuilt.Measures,
                snapshot.UndergroundPerimeter);
            volumes = aboveGround is bool rebuiltPart
                ? FilterVolumes(rebuilt.Measures, rebuiltPart)
                : rebuilt.Measures.ToList();
            ids = ExistingElementIds(
                uiDocument.Document,
                volumes.SelectMany(measure => measure.CreatedElementIds).ToList());
        }

        if (ids.Count == 0)
        {
            return new TepContourDemoResult(messages, "Проверочные объёмы не найдены в активном документе.");
        }

        return new TepContourDemoResult(ids, messages);
    }

    private static List<TepFloorVolumeMeasure> FilterVolumes(
        IReadOnlyList<TepFloorVolumeMeasure> volumes,
        bool aboveGround) =>
        volumes.Where(measure => aboveGround ? measure.FloorNumber > 0 : measure.FloorNumber < 0).ToList();

    /// <summary>Позиции, которые считаются по площади плит перекрытия КР: 2, 4 и 5.</summary>
    private static bool IsPlateAreaPosition(string? positionId) =>
        string.Equals(positionId, "area-underground-level", StringComparison.Ordinal)
        || string.Equals(positionId, "area-above-ground", StringComparison.Ordinal)
        || string.Equals(positionId, "area-underground", StringComparison.Ordinal);

    /// <summary>
    ///     Проверочные контуры плит этажей для позиций 2/4/5: плиты КР (или ФП нижнего этажа) берутся из
    ///     измерений объёма, их контуры объединяются — проверочные перекрытия строятся по геометрии,
    ///     с которой взяты площадь/периметр, а не по контуру ГНС со стенами.
    /// </summary>
    private static List<TepFloorContour> BuildPlateFloorContours(
        TepModelSnapshot snapshot,
        TepSettings settings,
        IReadOnlyList<int> floors)
    {
        var byKey = new Dictionary<string, TepElementRecord>(StringComparer.Ordinal);
        foreach (TepElementRecord element in snapshot.Elements)
        {
            string key = element.DocumentKey + "|" + element.ElementId;
            if (!byKey.ContainsKey(key)) byKey[key] = element;
        }

        var contours = new List<TepFloorContour>();
        foreach (int floorNumber in floors)
        {
            TepFloorVolumeMeasure? measure = snapshot.SlabVolumes.FirstOrDefault(item => item.FloorNumber == floorNumber);
            if (measure is null || measure.ElementIds.Count == 0) continue;

            var members = new List<TepElementRecord>();
            foreach (long elementId in measure.ElementIds)
            {
                if (byKey.TryGetValue(measure.DocumentKey + "|" + elementId, out TepElementRecord? record)) members.Add(record);
            }

            if (members.Count == 0) continue;

            var polygons = new List<IReadOnlyList<TepPoint2>>();
            var documents = new List<string>();
            foreach (TepElementRecord member in members)
            {
                if (member.Footprint is not null && member.Footprint.Count >= 3) polygons.Add(member.Footprint);
                if (!documents.Contains(member.DocumentKey)) documents.Add(member.DocumentKey);
            }

            var outer = new List<IReadOnlyList<TepPoint2>>();
            double perimeterMeters = 0;
            var holeCount = 0;
            if (polygons.Count > 0)
            {
                TepContourUnionResult union = TepContourUnion.Union(
                    polygons, settings.ContourGapClosingMeters, settings.MinimumContourAreaSquareMeters);
                outer.AddRange(union.OuterContours);
                perimeterMeters = union.PerimeterMeters;
                holeCount = union.HoleCount;
            }

            if (outer.Count == 0) continue;

            // Отметка контура — верх плиты: по ней проверочная площадь ставится на ближайший уровень,
            // если уровня этого этажа в активном документе нет (плита КР из связи).
            contours.Add(new TepFloorContour(
                floorNumber, true, measure.AreaSquareMeters, perimeterMeters, outer.Count, holeCount,
                members.Count, 0, TepContourSource.Slabs, documents, null, outer,
                elevationMeters: MaxElevationMeters(members)));
        }

        return contours;
    }
    /// <summary>
    ///     Проверочные контуры фундаментных плит (позиция 3): по контурам ФП строятся проверочные
    ///     перекрытия на этажах, где эти плиты есть; элементы модели не выделяются.
    /// </summary>
    private static List<TepFloorContour> BuildFoundationFloorContours(
        TepModelSnapshot snapshot,
        TepSettings settings,
        IReadOnlyList<int> floors)
    {
        string foundationCode = (settings.FoundationSlabTypeCode ?? string.Empty).Trim();
        var contours = new List<TepFloorContour>();
        foreach (int floorNumber in floors)
        {
            var members = new List<TepElementRecord>();
            foreach (TepElementRecord element in snapshot.Elements)
            {
                if (element.Footprint is not { Count: >= 3 }) continue;
                if (!string.Equals((element.TypeCode ?? string.Empty).Trim(), foundationCode, StringComparison.OrdinalIgnoreCase)) continue;
                int? elementFloor = element.FloorNumber ?? FloorNumberParser.ParseLevelName(element.LevelName);
                if (elementFloor != floorNumber) continue;
                members.Add(element);
            }

            if (members.Count == 0) continue;

            var polygons = members.Select(member => member.Footprint!).ToList();
            var documents = new List<string>();
            foreach (TepElementRecord member in members)
            {
                if (!documents.Contains(member.DocumentKey)) documents.Add(member.DocumentKey);
            }

            TepContourUnionResult union = TepContourUnion.Union(
                polygons, settings.ContourGapClosingMeters, settings.MinimumContourAreaSquareMeters);
            if (union.OuterContourCount == 0) continue;

            double area = members.Sum(member => member.AreaSquareMeters ?? 0);
            contours.Add(new TepFloorContour(
                floorNumber, true, area, union.PerimeterMeters, union.OuterContourCount, union.HoleCount,
                members.Count, 0, TepContourSource.Slabs, documents, null, union.OuterContours,
                elevationMeters: MaxElevationMeters(members)));
        }

        return contours;
    }

    /// <summary>
    ///     Отметка проверочного контура, м: максимум верхних отметок плит, из которых он построен.
    ///     <see langword="null" /> — ни у одной плиты верхняя отметка не прочитана (по этому контуру
    ///     приблизительное размещение проверочной площади невозможно).
    /// </summary>
    private static double? MaxElevationMeters(IReadOnlyList<TepElementRecord> elements)
    {
        double? max = null;
        foreach (TepElementRecord element in elements)
        {
            if (element.MaxZMeters is not double top) continue;
            if (max is null || top > max.Value) max = top;
        }

        return max;
    }

    /// <summary>Id элементов из списка, которые существуют в документе.</summary>
    private static List<long> ExistingElementIds(Document document, IReadOnlyList<long> elementIds)
    {
        var existing = new List<long>(elementIds.Count);
        foreach (long elementId in elementIds)
        {
            if (elementId <= 0) continue;
            try
            {
                if (document.GetElement(elementId.ToElementId()) is not null) existing.Add(elementId);
            }
            catch (Exception)
            {
                // Элемент удалён пользователем — просто не выделяем его.
            }
        }

        return existing;
    }

    /// <summary>Выделяет элементы в модели и показывает их в активном виде.</summary>
    private void SelectAndShow(UIDocument uiDocument, IReadOnlyList<long> elementIds)
    {
        var ids = new List<ElementId>(elementIds.Count);
        foreach (long elementId in elementIds)
        {
            if (elementId <= 0) continue;
            ids.Add(elementId.ToElementId());
        }

        if (ids.Count == 0) return;

        // Выделение — отдельно от показа: если ShowElements не может показать (например, элементы
        // скрыты в активном виде), выделение всё равно должно остаться, чтобы проверяющий их нашёл.
        try
        {
            uiDocument.Selection.SetElementIds(ids);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: выделить проверочные элементы в модели не удалось. "
                                         + DescribeSelection(uiDocument, ids));
        }

        try
        {
            uiDocument.ShowElements(ids);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: показать проверочные элементы в модели не удалось. "
                                         + DescribeSelection(uiDocument, ids));
        }
    }

    /// <summary>Краткая диагностика выделения: документ, активный вид и id, отсутствующие в документе.</summary>
    private static string DescribeSelection(UIDocument uiDocument, IReadOnlyList<ElementId> ids)
    {
        try
        {
            Document document = uiDocument.Document;
            var missing = new List<string>();
            foreach (ElementId id in ids)
            {
                if (document.GetElement(id) is null) missing.Add(id.ToString());
            }

            return "doc=" + document.Title
                   + "; view=" + (uiDocument.ActiveView?.Title ?? "—")
                   + "; ids=" + ids.Count
                   + "; missing=" + (missing.Count == 0 ? "нет" : string.Join(",", missing));
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }
    /// <summary>
    ///     Adapts the Core progress contract to the shared progress window: the window updates its
    ///     own controls from the latest counters, so the Revit thread only publishes values.
    /// </summary>
    private sealed class TepProgressAdapter : IProgress<TepProgress>
    {
        private readonly ProgressWindowService _progress;

        public TepProgressAdapter(ProgressWindowService progress)
        {
            _progress = progress;
        }

        public void Report(TepProgress value)
        {
            if (value is null) return;

            _progress.Report(value.Message, value.Current, value.Total);
        }
    }
}
