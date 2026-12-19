using System.Globalization;
using System.Linq;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Settings;
using BimContour.Revit.Ui.Settings;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Represents the «Настройки» tab: the ТЭП calculation settings of the Core, editable in place and
///     saved into <c>settings.json</c> on every change, plus the implementation state of the catalog
///     positions (which methods the MVP covers and which positions are still declared only).
/// </summary>
public sealed partial class TepSettingsTabViewModel : ObservableObject
{
    private const string NoRunNote =
        "Все 27 позиций каталога имеют методы расчёта. Площади, периметры, площади поверхности и объёмы " +
        "считаются по контуру ГНС: объединение контуров плит перекрытия/кровли, фундаментной плиты и полос стен " +
        "этажа (внешняя граница). Элементы фасада отбираются по кодам классификатора: у ПЧ — ж/б стены КР (08.01.03), " +
        "у НЧ — фасад (11.0: стены и панели витража). Высоты этажей — по перекрытиям КР (низ вышележащего − верх этого − 0,150 м), " +
        "высоты НЧ/ПЧ — по ж/б конструкциям и фундаментной плите, площади ФП — по коду 08.01.01.";

    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<TepSettingsTabViewModel> _logger;

    /// <summary>The settings of the last load; keeps the per-position method choices the tab does not edit.</summary>
    private TepSettings _loaded = new();

    private bool _initializing;

    [ObservableProperty] private string _floorParameterName = string.Empty;
    [ObservableProperty] private string _corpusParameterName = string.Empty;
    [ObservableProperty] private string _undergroundParameterName = string.Empty;
    [ObservableProperty] private string _parkingCategoryName = string.Empty;
    [ObservableProperty] private string _foundationSlabTypeCode = string.Empty;
    [ObservableProperty] private string _floorSlabTypeCode = string.Empty;
    [ObservableProperty] private string _typeCodeParameterName = string.Empty;
    [ObservableProperty] private string _concreteTypeCodePrefix = "08.";
    [ObservableProperty] private string _undergroundWallTypeCodes = "08.01.03";
    [ObservableProperty] private string _aboveGroundWallTypeCodes = "11.0";
    [ObservableProperty] private string _excludedWallCodePrefixes = "09.";
    [ObservableProperty] private string _contourGapClosingMetersText = "0";
    [ObservableProperty] private string _typicalFloorFirstFloorText = "2";
    [ObservableProperty] private bool _includeLinkedDocuments = true;
    [ObservableProperty] private string _saveStateText = string.Empty;
    [ObservableProperty] private string _implementationText = NoRunNote;

    /// <summary>Creates the tab view model.</summary>
    /// <param name="store">The plugin settings store.</param>
    /// <param name="logger">The plugin log.</param>
    public TepSettingsTabViewModel(JsonSettingsStore<AppSettings> store, ILogger<TepSettingsTabViewModel> logger)
    {
        _store = store;
        _logger = logger;
    }

    /// <summary>
    ///     Fills the fields from the stored settings. The window calls this on every open: a change
    ///     made in another window instance is picked up on the next open.
    /// </summary>
    /// <param name="settings">The plugin settings loaded from the store.</param>
    public void Initialize(AppSettings settings)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        _initializing = true;
        try
        {
            var tep = settings.Tep ?? new TepSettings();
            tep.Normalize();
            _loaded = tep.Clone();

            FloorParameterName = tep.FloorParameterName;
            CorpusParameterName = tep.CorpusParameterName;
            UndergroundParameterName = tep.UndergroundParameterName;
            ParkingCategoryName = tep.ParkingCategoryName;
            FoundationSlabTypeCode = tep.FoundationSlabTypeCode;
            FloorSlabTypeCode = tep.FloorSlabTypeCode;
            TypeCodeParameterName = tep.TypeCodeParameterName;
            ConcreteTypeCodePrefix = tep.ConcreteTypeCodePrefix;
            UndergroundWallTypeCodes = string.Join(", ", tep.UndergroundWallTypeCodes);
            AboveGroundWallTypeCodes = string.Join(", ", tep.AboveGroundWallTypeCodes);
            ExcludedWallCodePrefixes = string.Join(", ", tep.ExcludedWallCodePrefixes);
            ContourGapClosingMetersText = tep.ContourGapClosingMeters.ToString("0.###", CultureInfo.InvariantCulture);
            TypicalFloorFirstFloorText = tep.TypicalFloorFirstFloor.ToString(CultureInfo.InvariantCulture);
            IncludeLinkedDocuments = tep.IncludeLinkedDocuments;

            SaveStateText = "Настройки загружены из settings.json и сохраняются при каждом изменении.";
            ImplementationText = NoRunNote;
        }
        finally
        {
            _initializing = false;
        }
    }

    /// <summary>
    ///     Builds the calculation settings from the live field values. The per-position method choices
    ///     that this tab does not edit are carried over from the last load.
    /// </summary>
    public TepSettings CollectSettings()
    {
        var settings = _loaded.Clone();
        ApplyTo(settings);
        settings.Normalize();
        return settings;
    }

    /// <summary>
    ///     Возвращает выбранный на вкладке «Позиции» метод расчёта позиции из последних загруженных
    ///     настроек; <see langword="null" /> — позиция считается методом по умолчанию.
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    public string? GetSelectedMethod(string positionId)
    {
        if (string.IsNullOrWhiteSpace(positionId)) return null;
        return _loaded.GetSelectedMethod(positionId);
    }

    /// <summary>
    ///     Запоминает выбранный у позиции метод расчёта и сохраняет его в settings.json. Выбор попадает
    ///     в настройки следующего расчёта (<see cref="CollectSettings" /> клонирует <see cref="_loaded" />)
    ///     и переживает перезапуск плагина; метод по умолчанию (<see langword="null" />) из настроек
    ///     удаляется.
    /// </summary>
    /// <param name="positionId">Идентификатор позиции каталога ТЭП.</param>
    /// <param name="methodId">Идентификатор выбранного метода; <see langword="null" /> — метод по умолчанию.</param>
    public void SetSelectedMethod(string positionId, string? methodId)
    {
        if (string.IsNullOrWhiteSpace(positionId)) return;

        // Обновляем загруженные настройки до сохранения: если запись в файл не удастся, выбор всё равно
        // применится к текущему отчёту и следующему расчёту в этой сессии.
        _loaded.SetSelectedMethod(positionId, methodId);

        try
        {
            var settings = _store.Load();
            settings.Tep ??= new TepSettings();
            settings.Tep.SetSelectedMethod(positionId, methodId);
            settings.Tep.Normalize();
            _store.Save(settings);

            SaveStateText = "Сохранено: " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture) + ".";
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: не удалось сохранить выбранный метод расчёта позиции «" + positionId + "».");
            SaveStateText = "Не удалось сохранить настройки: " + exception.Message;
        }
    }

    /// <summary>
    ///     Updates the implementation note from a finished report: which positions have a implemented
    ///     method and which groups are still declared only. Called after every calculation.
    /// </summary>
    /// <param name="report">The report of the last run.</param>
    public void ShowResult(TepReport report)
    {
        if (report is null) throw new ArgumentNullException(nameof(report));

        var notImplemented = report.Positions
            .Where(position => position.Result.Status == TepResultStatus.NotImplemented)
            .ToList();

        if (notImplemented.Count == 0)
        {
            ImplementationText = "Все позиции каталога имеют реализованный метод расчёта.";
            return;
        }

        var implemented = report.Positions.Count - notImplemented.Count;
        var groups = notImplemented
            .Select(position => position.Position.Group)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        ImplementationText = "Реализовано методов: " + implemented + " из " + report.Positions.Count
            + ". Не реализовано: " + notImplemented.Count + " позиций — группы «" + string.Join(", ", groups)
            + "». Они заявлены в каталоге и после расчёта помечены «Не реализовано».";
    }

    partial void OnFloorParameterNameChanged(string value) => SaveAfterEdit();

    partial void OnCorpusParameterNameChanged(string value) => SaveAfterEdit();

    partial void OnUndergroundParameterNameChanged(string value) => SaveAfterEdit();

    partial void OnParkingCategoryNameChanged(string value) => SaveAfterEdit();

    partial void OnFoundationSlabTypeCodeChanged(string value) => SaveAfterEdit();

    partial void OnFloorSlabTypeCodeChanged(string value) => SaveAfterEdit();

    partial void OnTypeCodeParameterNameChanged(string value) => SaveAfterEdit();

    partial void OnConcreteTypeCodePrefixChanged(string value) => SaveAfterEdit();

    partial void OnUndergroundWallTypeCodesChanged(string value) => SaveAfterEdit();

    partial void OnAboveGroundWallTypeCodesChanged(string value) => SaveAfterEdit();

    partial void OnExcludedWallCodePrefixesChanged(string value) => SaveAfterEdit();

    partial void OnContourGapClosingMetersTextChanged(string value) => SaveAfterEdit();

    partial void OnTypicalFloorFirstFloorTextChanged(string value) => SaveAfterEdit();

    partial void OnIncludeLinkedDocumentsChanged(bool value) => SaveAfterEdit();

    private void ApplyTo(TepSettings settings)
    {
        settings.FloorParameterName = FloorParameterName.Trim();
        settings.CorpusParameterName = CorpusParameterName.Trim();
        settings.UndergroundParameterName = UndergroundParameterName.Trim();
        settings.ParkingCategoryName = ParkingCategoryName.Trim();
        settings.FoundationSlabTypeCode = FoundationSlabTypeCode.Trim();
        settings.FloorSlabTypeCode = FloorSlabTypeCode.Trim();
        settings.TypeCodeParameterName = TypeCodeParameterName.Trim();
        settings.ConcreteTypeCodePrefix = ConcreteTypeCodePrefix.Trim();
        settings.UndergroundWallTypeCodes = SplitPrefixes(UndergroundWallTypeCodes);
        settings.AboveGroundWallTypeCodes = SplitPrefixes(AboveGroundWallTypeCodes);
        settings.ExcludedWallCodePrefixes = SplitPrefixes(ExcludedWallCodePrefixes);
        settings.ContourGapClosingMeters = ParseGapClosing();
        settings.IncludeLinkedDocuments = IncludeLinkedDocuments;
        settings.TypicalFloorFirstFloor = ParseTypicalFloor();
    }

    private static List<string> SplitPrefixes(string text) =>
        (text ?? string.Empty)
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .ToList();

    private double ParseGapClosing()
    {
        return double.TryParse(ContourGapClosingMetersText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
               && value >= 0
            ? value
            : 0;
    }

    private int ParseTypicalFloor() =>
        int.TryParse(TypicalFloorFirstFloorText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int floor)
            ? floor
            : 2;

    /// <summary>
    ///     Persists the live fields. The settings are loaded first, so the saved window geometry and
    ///     column widths survive, and the stored ТЭП settings are updated rather than replaced.
    /// </summary>
    private void SaveAfterEdit()
    {
        if (_initializing) return;

        _initializing = true;
        try
        {
            var settings = _store.Load();
            settings.Tep ??= new TepSettings();
            ApplyTo(settings.Tep);
            settings.Tep.Normalize();
            _store.Save(settings);

            var normalizedFloor = settings.Tep.TypicalFloorFirstFloor.ToString(CultureInfo.InvariantCulture);
            if (!string.Equals(TypicalFloorFirstFloorText, normalizedFloor, StringComparison.Ordinal))
                TypicalFloorFirstFloorText = normalizedFloor;

            var normalizedGap = settings.Tep.ContourGapClosingMeters.ToString("0.###", CultureInfo.InvariantCulture);
            if (!string.Equals(ContourGapClosingMetersText, normalizedGap, StringComparison.Ordinal))
                ContourGapClosingMetersText = normalizedGap;

            SaveStateText = "Сохранено: " + DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture) + ".";
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Tep: не удалось сохранить настройки.");
            SaveStateText = "Не удалось сохранить настройки: " + exception.Message;
        }
        finally
        {
            _initializing = false;
        }
    }
}
