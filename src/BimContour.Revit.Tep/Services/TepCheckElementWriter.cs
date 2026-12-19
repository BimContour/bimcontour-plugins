using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Revit.DB;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Model;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Settings;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Служебные параметры проверочного элемента ТЭП: на каждом построенном или переиспользованном
///     элементе плагин best-effort записывает принадлежность позиции и её расчётную величину —
///     «Demo_Описание» (текст «ТЭП: &lt;название&gt; (&lt;код&gt;)»), **«Demo_Количество»** (величина
///     числом в единицах позиции: м / м² / м³ — это Number-параметр без единиц, он экспортируется
///     в Power BI), «Demo_Номер корпуса», «Demo_Номер этажа» и «Demo_Подземная часть (0 или 1)». Там же
///     обновляется «Demo_Примечание» (<see cref="TepCheckElementNote" />) — величина с единицей
///     измерения, а старый параметр «Demo_Длина элемента» обнуляется: это параметр типа length,
///     и записанная в него величина читалась бы в миллиметрах (×304,8), а не в единицах позиции.
/// </summary>
/// <remarks>
///     Параметры необязательны: если параметра нет в проекте, он только для чтения или другого типа
///     хранения, запись пропускается — проверочный элемент всё равно строится, а причина один раз
///     попадает в сообщения прогона. Значение пишется только при отличии от текущего, чтобы повторный
///     расчёт не помечал документ изменённым без необходимости. Работает на Revit-потоке и внутри
///     транзакции вызывающего. Экземпляр создаётся на один прогон построения, поэтому повторяющиеся
///     сообщения об отсутствующих параметрах не копятся.
/// </remarks>
internal sealed class TepCheckElementWriter
{
    /// <summary>Имя параметра экземпляра с описанием проверочного элемента.</summary>
    public const string DescriptionParameterName = "Demo_Описание";

    /// <summary>
    ///     Имя параметра экземпляра с расчётной величиной проверочного элемента: это Number-параметр
    ///     (spec `autodesk.spec.aec:number`, без единиц измерения), его значение экспортируется в Power BI
    ///     как Pars['Demo_Количество']. Параметр «Demo_Длина элемента» для величины не используется: это
    ///     length-параметр, и Revit трактовал бы записанное число как футы (проектные мм = ×304,8).
    /// </summary>
    public const string ValueParameterName = "Demo_Количество";

    /// <summary>
    ///     Прежний параметр носителя величины («Demo_Длина элемента», length). Плагин его больше не
    ///     заполняет и best-effort обнуляет на своих проверочных элементах, чтобы там не оставалось
    ///     масштабированное значение.
    /// </summary>
    public const string LegacyValueParameterName = "Demo_Длина элемента";

    private const double ValueTolerance = 1e-6;

    private readonly TepSettings _settings;
    private readonly List<string> _messages;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    /// <summary>Создаёт писатель параметров на один прогон построения проверочных элементов.</summary>
    /// <param name="settings">Настройки расчёта: имена параметров корпуса, этажа и подземной части.</param>
    /// <param name="messages">Сообщения прогона: причины, по которым параметр не записан (один раз на параметр).</param>
    public TepCheckElementWriter(TepSettings settings, List<string> messages)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _messages = messages ?? throw new ArgumentNullException(nameof(messages));
    }

    /// <summary>
    ///     Записывает на проверочный элемент служебные параметры и расчётную величину с единицей
    ///     измерения. Элемент и его параметры необязательны: при ошибке записи элемент остаётся
    ///     построенным, а причина попадает в сообщения прогона.
    /// </summary>
    /// <param name="element">Проверочный элемент; <see langword="null" /> — писать некуда.</param>
    /// <param name="code">Код позиции, для которой построен элемент.</param>
    /// <param name="value">Расчётная величина позиции (в единицах <paramref name="unit" />).</param>
    /// <param name="unit">Единица измерения величины.</param>
    /// <param name="corpus">
    ///     Корпус модели из снимка (<see cref="TepModelSnapshot.DefaultCorpus" />); пусто или
    ///     <see cref="TepCorpus.UnknownName" /> — параметр корпуса не пишется.
    /// </param>
    /// <param name="floorNumber">Номер этажа, к которому относится элемент; <see langword="null" /> — не применим.</param>
    /// <param name="underground">Элемент относится к подземной части (1), иначе к надземной (0).</param>
    public void Apply(
        Element? element,
        TepCheckElementCode code,
        double value,
        TepUnit unit,
        string? corpus,
        int? floorNumber,
        bool underground)
    {
        if (element is null) return;
        if (code is null) throw new ArgumentNullException(nameof(code));

        TepCheckElementNote.Apply(element, value, unit);
        SetText(element, DescriptionParameterName, code.Description);
        SetNumber(element, ValueParameterName, value);
        ResetLegacyValue(element);
        if (corpus is not null && !TepCorpus.IsUnknown(corpus)) SetText(element, _settings.CorpusParameterName, corpus.Trim());
        if (floorNumber is int floor) SetNumber(element, _settings.FloorParameterName, floor);
        SetFlag(element, _settings.UndergroundParameterName, underground);
    }

    /// <summary>
    ///     Обнуляет прежний носитель величины («Demo_Длина элемента», length-параметр): в нём осталось бы
    ///     значение, которое Revit записал как футы и показывает в миллиметрах (×304,8).
    ///     Параметр необязателен; элемент не должен терять построение из-за того, что его нельзя обнулить.
    /// </summary>
    private void ResetLegacyValue(Element element)
    {
        Parameter? parameter = Find(element, LegacyValueParameterName);
        if (parameter is null) return;

        try
        {
            if (parameter.IsReadOnly)
            {
                ReportReadOnly(LegacyValueParameterName);
                return;
            }

            if (parameter.StorageType != StorageType.Double)
            {
                ReportWrongType(LegacyValueParameterName, "числовой");
                return;
            }

            if (Math.Abs(parameter.AsDouble()) <= ValueTolerance) return;
            parameter.Set(0.0);
        }
        catch (Exception exception)
        {
            ReportError(LegacyValueParameterName, exception);
        }
    }

    /// <summary>Текстовый параметр: запись только при отличии, причина — в сообщения один раз.</summary>
    private void SetText(Element element, string? parameterName, string value)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return;

        Parameter? parameter = Find(element, parameterName!);
        if (parameter is null) return;

        try
        {
            if (parameter.IsReadOnly)
            {
                ReportReadOnly(parameterName!);
                return;
            }

            if (parameter.StorageType != StorageType.String)
            {
                ReportWrongType(parameterName!, "текстовый");
                return;
            }

            if (string.Equals(parameter.AsString(), value, StringComparison.Ordinal)) return;
            parameter.Set(value);
        }
        catch (Exception exception)
        {
            ReportError(parameterName!, exception);
        }
    }

    /// <summary>
    ///     Числовой параметр: у Number-параметра (Revit отдаёт его как <see cref="StorageType.Double" />)
    ///     пишется значение как есть, у целого — округлённое, у текстового — инвариантная строка числа.
    /// </summary>
    private void SetNumber(Element element, string? parameterName, double value)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return;

        Parameter? parameter = Find(element, parameterName!);
        if (parameter is null) return;

        try
        {
            if (parameter.IsReadOnly)
            {
                ReportReadOnly(parameterName!);
                return;
            }

            switch (parameter.StorageType)
            {
                case StorageType.Double:
                    if (Math.Abs(parameter.AsDouble() - value) <= ValueTolerance) return;
                    parameter.Set(value);
                    return;
                case StorageType.Integer:
                    int integer = (int)Math.Round(value, MidpointRounding.AwayFromZero);
                    if (parameter.AsInteger() == integer) return;
                    parameter.Set(integer);
                    return;
                case StorageType.String:
                    string text = value.ToString(CultureInfo.InvariantCulture);
                    if (string.Equals(parameter.AsString(), text, StringComparison.Ordinal)) return;
                    parameter.Set(text);
                    return;
                default:
                    ReportWrongType(parameterName!, "числовой");
                    return;
            }
        }
        catch (Exception exception)
        {
            ReportError(parameterName!, exception);
        }
    }

    /// <summary>
    ///     Признак 0/1: «Demo_Подземная часть (0 или 1)» в моделях бывает и целым, и вещественным
    ///     (валюта Revit), поэтому поддерживаются оба типа хранения, а также текст.
    /// </summary>
    private void SetFlag(Element element, string? parameterName, bool value)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) return;

        Parameter? parameter = Find(element, parameterName!);
        if (parameter is null) return;

        try
        {
            if (parameter.IsReadOnly)
            {
                ReportReadOnly(parameterName!);
                return;
            }

            switch (parameter.StorageType)
            {
                case StorageType.Double:
                    double number = value ? 1.0 : 0.0;
                    if (Math.Abs(parameter.AsDouble() - number) <= ValueTolerance) return;
                    parameter.Set(number);
                    return;
                case StorageType.Integer:
                    int integer = value ? 1 : 0;
                    if (parameter.AsInteger() == integer) return;
                    parameter.Set(integer);
                    return;
                case StorageType.String:
                    string text = value ? "1" : "0";
                    if (string.Equals(parameter.AsString(), text, StringComparison.Ordinal)) return;
                    parameter.Set(text);
                    return;
                default:
                    ReportWrongType(parameterName!, "числовой");
                    return;
            }
        }
        catch (Exception exception)
        {
            ReportError(parameterName!, exception);
        }
    }

    /// <summary>Параметр экземпляра по имени; отсутствие параметра — причина в сообщениях (один раз).</summary>
    private Parameter? Find(Element element, string parameterName)
    {
        try
        {
            Parameter? parameter = element.LookupParameter(parameterName);
            if (parameter is not null) return parameter;

            ReportOnce(
                "missing:" + parameterName,
                "У проверочных элементов нет параметра «" + parameterName + "» — служебное значение не записано.");
            return null;
        }
        catch (Exception exception)
        {
            ReportOnce(
                "read:" + parameterName,
                "Параметр «" + parameterName + "» проверочного элемента не прочитан («" + exception.Message
                + "») — служебное значение не записано.");
            return null;
        }
    }

    private void ReportReadOnly(string parameterName) =>
        ReportOnce(
            "readonly:" + parameterName,
            "Параметр «" + parameterName + "» у проверочных элементов только для чтения — служебное значение не записано.");

    private void ReportWrongType(string parameterName, string expected) =>
        ReportOnce(
            "type:" + parameterName,
            "Параметр «" + parameterName + "» у проверочных элементов не " + expected
            + " — служебное значение не записано.");

    private void ReportError(string parameterName, Exception exception) =>
        ReportOnce(
            "error:" + parameterName,
            "Не удалось записать параметр «" + parameterName + "» проверочного элемента: " + exception.Message);

    private void ReportOnce(string key, string message)
    {
        if (_reported.Add(key)) _messages.Add(message);
    }
}
