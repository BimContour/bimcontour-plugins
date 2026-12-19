using System;
using System.Collections.Generic;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Вкладка «Настройки»: рабочие наборы, допуски и профили отсечек. Сохраняет значения в
///     <c>settings.json</c> плагина; операции читают настройки при запуске.
/// </summary>
public sealed partial class SettingsTabViewModel : StatusViewModelBase
{
    private readonly JsonSettingsStore<AppSettings> _store;
    private readonly ILogger<SettingsTabViewModel> _logger;
    private bool _initialized;

    /// <summary>Создаёт вкладку настроек.</summary>
    public SettingsTabViewModel(JsonSettingsStore<AppSettings> store, ILogger<SettingsTabViewModel> logger)
    {
        _store = store;
        _logger = logger;
    }

    /// <summary>Рабочий набор 3D-объёмов помещений.</summary>
    [ObservableProperty]
    private string _roomVolumesWorksetText = CutoffDefaults.RoomVolumesWorksetName;

    /// <summary>Рабочий набор отсечек.</summary>
    [ObservableProperty]
    private string _cutoffsWorksetText = CutoffDefaults.CutoffsWorksetName;

    /// <summary>Включать режим совместной работы, если модель не в нём.</summary>
    [ObservableProperty]
    private bool _enableWorksharingIfNeeded = true;

    /// <summary>Обрабатывать только надземные помещения.</summary>
    [ObservableProperty]
    private bool _roomAboveGroundOnly;

    /// <summary>Допуск сверки верха помещения с перекрытием, мм.</summary>
    [ObservableProperty]
    private string _roomUndersideToleranceText = CutoffDefaults.UndersideToleranceMm.ToString("0.#");

    /// <summary>Пересоздавать существующие объёмы помещений.</summary>
    [ObservableProperty]
    private bool _roomReplaceVolumes = true;

    /// <summary>
    ///     Сторона профиля внутренней отсечки, мм. В текущей версии профиль фиксирован (50×50), поле
    ///     скрыто в окне и сохраняется в <c>settings.json</c> для совместимости.
    /// </summary>
    [ObservableProperty]
    private string _internalLegText = CutoffDefaults.InternalLegMm.ToString("0.#");

    /// <summary>
    ///     Толщина профиля внутренней отсечки, мм. В текущей версии профиль квадратный (50×50), поле
    ///     скрыто в окне и сохраняется в <c>settings.json</c> для совместимости.
    /// </summary>
    [ObservableProperty]
    private string _internalThicknessText = CutoffDefaults.InternalThicknessMm.ToString("0.#");

    /// <summary>Допуск поиска стен внутренней отсечки, мм.</summary>
    [ObservableProperty]
    private string _internalWallToleranceText = CutoffDefaults.InternalWallToleranceMm.ToString("0.#");

    /// <summary>Допуск поиска опорной конструкции, мм.</summary>
    [ObservableProperty]
    private string _internalSupportToleranceText = CutoffDefaults.InternalSupportToleranceMm.ToString("0.#");

    /// <summary>Части имён помещений, объёмы которых не участвуют во внутренней отсечке (через «;»).</summary>
    [ObservableProperty]
    private string _internalExcludeRoomNamesText = CutoffDefaults.ExcludedRoomNameFragments;

    /// <summary>
    ///     Считать фасадами только наружные стены/витражи: у внутренней перегородки помещения есть
    ///     с обеих сторон, отсечки по ней не строятся.
    /// </summary>
    [ObservableProperty]
    private bool _internalExteriorFacadesOnly = true;

    /// <summary>
    ///     Строить только горизонтальные отрезки по фасаду, без вертикальных на примыканиях к
    ///     внутренним стенам и колоннам.
    /// </summary>
    [ObservableProperty]
    private bool _internalHorizontalOnly = true;

    /// <summary>Пересоздавать существующую внутреннюю отсечку.</summary>
    [ObservableProperty]
    private bool _internalReplaceExisting = true;

    /// <summary>Убирать дубли межэтажных рёбер объёмов.</summary>
    [ObservableProperty]
    private bool _internalDeduplicateInterstory = true;

    /// <summary>Часть имени связи с фасадной моделью.</summary>
    [ObservableProperty]
    private string _facadeLinkNameText = string.Empty;

    /// <summary>Код классификатора фасадных стен.</summary>
    [ObservableProperty]
    private string _facadeCodeText = CutoffDefaults.FacadeCode;

    /// <summary>
    ///     Сторона профиля внешней отсечки, мм. В текущей версии профиль фиксирован (30×30), поле
    ///     скрыто в окне и сохраняется в <c>settings.json</c> для совместимости.
    /// </summary>
    [ObservableProperty]
    private string _externalSectionText = CutoffDefaults.ExternalSectionMm.ToString("0.#");

    /// <summary>
    ///     Допуск поиска фасадных стен, мм. В текущей версии внешняя отсечка строится по контуру
    ///     витражей, допуск не используется; значение скрыто в окне и сохраняется в
    ///     <c>settings.json</c> для совместимости.
    /// </summary>
    [ObservableProperty]
    private string _externalWallToleranceText = CutoffDefaults.ExternalWallToleranceMm.ToString("0.#");

    /// <summary>Зазор от внешней грани витража до грани профиля внешней отсечки, мм.</summary>
    [ObservableProperty]
    private string _externalOutsideOffsetText = CutoffDefaults.ExternalOutsideOffsetMm.ToString("0.#");

    /// <summary>Отступ контура внутрь витража, мм: верхняя и нижняя линии отодвигаются от краёв.</summary>
    [ObservableProperty]
    private string _externalInsideOffsetText = CutoffDefaults.ExternalInsideOffsetMm.ToString("0.#");

    /// <summary>
    ///     Комментарии фасада через «;»/«,»: такие стены/витражи не участвуют ни во внутренней, ни
    ///     во внешней отсечке (по умолчанию «Ограждение_Витраж»).
    /// </summary>
    [ObservableProperty]
    private string _excludeFacadeCommentsText = CutoffDefaults.ExcludedFacadeComment;

    /// <summary>Пересоздавать существующую внешнюю отсечку.</summary>
    [ObservableProperty]
    private bool _externalReplaceExisting = true;

    /// <summary>Загружает сохранённые настройки в поля вкладки.</summary>
    public void Initialize()
    {
        // Окно можно открыть повторно, не закрывая плагин: перечитывать файл нужно только в первый
        // раз, иначе несохранённые правки пользователя молча пропали бы при повторном показе.
        if (_initialized) return;

        ApplySettings(Load());
        _initialized = true;
        SetStatus("Настройки загружены.", StatusMessageType.Info);
    }

    /// <summary>Сохраняет поля вкладки в настройки плагина.</summary>
    [RelayCommand]
    private void Save()
    {
        try
        {
            var settings = Load();
            settings.RoomVolumesWorksetName = string.IsNullOrWhiteSpace(RoomVolumesWorksetText)
                ? CutoffDefaults.RoomVolumesWorksetName : RoomVolumesWorksetText.Trim();
            settings.CutoffsWorksetName = string.IsNullOrWhiteSpace(CutoffsWorksetText)
                ? CutoffDefaults.CutoffsWorksetName : CutoffsWorksetText.Trim();
            settings.EnableWorksharingIfNeeded = EnableWorksharingIfNeeded;
            settings.RoomAboveGroundOnly = RoomAboveGroundOnly;
            settings.RoomUndersideToleranceMm = ParseDouble(RoomUndersideToleranceText, CutoffDefaults.UndersideToleranceMm, 1, 500);
            settings.RoomReplaceVolumes = RoomReplaceVolumes;
            settings.InternalLegMm = ParseDouble(InternalLegText, CutoffDefaults.InternalLegMm, 10, 1000);
            settings.InternalThicknessMm = ParseDouble(InternalThicknessText, CutoffDefaults.InternalThicknessMm, 10, 1000);
            settings.InternalWallToleranceMm = ParseDouble(InternalWallToleranceText, CutoffDefaults.InternalWallToleranceMm, 10, 5000);
            settings.InternalSupportToleranceMm = ParseDouble(InternalSupportToleranceText, CutoffDefaults.InternalSupportToleranceMm, 10, 5000);
            settings.InternalExcludeRoomNames = InternalExcludeRoomNamesText.Trim();
            settings.InternalExteriorFacadesOnly = InternalExteriorFacadesOnly;
            settings.InternalHorizontalOnly = InternalHorizontalOnly;
            settings.InternalReplaceExisting = InternalReplaceExisting;
            settings.InternalDeduplicateInterstory = InternalDeduplicateInterstory;
            settings.FacadeLinkNameContains = FacadeLinkNameText.Trim();
            settings.FacadeCode = string.IsNullOrWhiteSpace(FacadeCodeText) ? CutoffDefaults.FacadeCode : FacadeCodeText.Trim();
            settings.ExternalSectionMm = ParseDouble(ExternalSectionText, CutoffDefaults.ExternalSectionMm, 10, 1000);
            settings.ExternalWallToleranceMm = ParseDouble(ExternalWallToleranceText, CutoffDefaults.ExternalWallToleranceMm, 10, 5000);
            settings.ExternalOutsideOffsetMm = ParseDouble(ExternalOutsideOffsetText, CutoffDefaults.ExternalOutsideOffsetMm, 0, 2000);
            settings.ExternalInsideOffsetMm = ParseDouble(ExternalInsideOffsetText, CutoffDefaults.ExternalInsideOffsetMm, 0, 2000);
            settings.ExcludeFacadeComments = string.IsNullOrWhiteSpace(ExcludeFacadeCommentsText)
                ? CutoffDefaults.ExcludedFacadeComment
                : ExcludeFacadeCommentsText.Trim();
            settings.ExternalReplaceExisting = ExternalReplaceExisting;
            _store.Save(settings);

            // Показываем то, что реально записалось: нечисло и значения вне диапазона приводятся к
            // дефолту/границе, чтобы текст в поле не расходился с сохранённым значением.
            ApplySettings(settings);
            SetStatus("Настройки сохранены.", StatusMessageType.Info);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Cutoff: не удалось сохранить настройки.");
            SetStatus(exception.Message, StatusMessageType.Error);
        }
    }

    private void ApplySettings(AppSettings settings)
    {
        RoomVolumesWorksetText = settings.RoomVolumesWorksetName;
        CutoffsWorksetText = settings.CutoffsWorksetName;
        EnableWorksharingIfNeeded = settings.EnableWorksharingIfNeeded;
        RoomAboveGroundOnly = settings.RoomAboveGroundOnly;
        RoomUndersideToleranceText = settings.RoomUndersideToleranceMm.ToString("0.#");
        RoomReplaceVolumes = settings.RoomReplaceVolumes;
        InternalLegText = settings.InternalLegMm.ToString("0.#");
        InternalThicknessText = settings.InternalThicknessMm.ToString("0.#");
        InternalWallToleranceText = settings.InternalWallToleranceMm.ToString("0.#");
        InternalSupportToleranceText = settings.InternalSupportToleranceMm.ToString("0.#");
        InternalExcludeRoomNamesText = settings.InternalExcludeRoomNames;
        InternalExteriorFacadesOnly = settings.InternalExteriorFacadesOnly;
        InternalHorizontalOnly = settings.InternalHorizontalOnly;
        InternalReplaceExisting = settings.InternalReplaceExisting;
        InternalDeduplicateInterstory = settings.InternalDeduplicateInterstory;
        FacadeLinkNameText = settings.FacadeLinkNameContains;
        FacadeCodeText = settings.FacadeCode;
        ExternalSectionText = settings.ExternalSectionMm.ToString("0.#");
        ExternalWallToleranceText = settings.ExternalWallToleranceMm.ToString("0.#");
        ExternalOutsideOffsetText = settings.ExternalOutsideOffsetMm.ToString("0.#");
        ExternalInsideOffsetText = settings.ExternalInsideOffsetMm.ToString("0.#");
        ExcludeFacadeCommentsText = string.IsNullOrWhiteSpace(settings.ExcludeFacadeComments)
            ? CutoffDefaults.ExcludedFacadeComment
            : settings.ExcludeFacadeComments;
        ExternalReplaceExisting = settings.ExternalReplaceExisting;
    }

    private AppSettings Load()
    {
        try
        {
            return _store.Load();
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Cutoff: не удалось загрузить настройки.");
            return new AppSettings();
        }
    }

    private static double ParseDouble(string text, double fallback, double minimum, double maximum)
    {
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out var value)
            && !double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out value))
        {
            return fallback;
        }

        return Math.Min(Math.Max(value, minimum), maximum);
    }
}
