using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Tep.Services;

/// <summary>
///     Рабочий набор плагина «ТЭП»: все проверочные элементы (стены периметра, объёмы этажей,
///     проверочные перекрытия) размещаются в отдельном пользовательском рабочем наборе, чтобы их можно
///     было скрыть, изолировать или удалить одним действием и они не смешивались с рабочими наборами
///     пользователя. В модели без совместной работы рабочих наборов нет — размещение просто не меняется.
/// </summary>
/// <remarks>
///     Набор создаётся в текущей транзакции при первом создании проверочных элементов (имя —
///     <see cref="TepConstants.CheckWorksetName" />). Ошибки создания/назначения не прерывают расчёт:
///     элементы остаются в активном рабочем наборе, причина пишется в предупреждения прогона.
///     Создание рабочего набора требует активной транзакции, поэтому <see cref="Enter" /> вызывается
///     внутри транзакции сервиса, а не до неё.
/// </remarks>
internal sealed class TepWorksetScope
{
    private readonly ICollection<string> _messages;
    private WorksetId? _worksetId;
    private bool _failureReported;

    private TepWorksetScope(WorksetId? worksetId, ICollection<string> messages)
    {
        _worksetId = worksetId;
        _messages = messages;
    }

    /// <summary>Проверочные элементы будут размещены в рабочем наборе «ТЭП».</summary>
    public bool IsActive => _worksetId is not null;

    /// <summary>
    ///     Находит существующий пользовательский рабочий набор «ТЭП» без изменения документа.
    ///     Возвращает <see langword="null" /> в модели без совместной работы или если набора ещё нет.
    /// </summary>
    public static WorksetId? FindExisting(Document document)
    {
        if (document is null || !document.IsWorkshared) return null;

        try
        {
            foreach (Workset workset in new FilteredWorksetCollector(document)
                         .OfKind(WorksetKind.UserWorkset)
                         .ToWorksets())
            {
                if (string.Equals(workset.Name, TepConstants.CheckWorksetName, StringComparison.OrdinalIgnoreCase))
                    return workset.Id;
            }
        }
        catch (Exception)
        {
            // Рабочие наборы не прочитались (модель без прав на совместную работу) — назначения не будет.
        }

        return null;
    }

    /// <summary>
    ///     Возвращает область назначения рабочего набора «ТЭП», создавая набор при отсутствии.
    ///     Вызывается внутри транзакции: создание рабочего набора — изменение документа.
    /// </summary>
    /// <param name="document">Документ, в котором создаются проверочные элементы.</param>
    /// <param name="messages">Предупреждения прогона: сюда попадает создание набора и причины ошибок.</param>
    public static TepWorksetScope Enter(Document document, ICollection<string> messages)
    {
        if (document is null || !document.IsWorkshared) return new TepWorksetScope(null, messages);

        WorksetId? existing = FindExisting(document);
        if (existing is not null) return new TepWorksetScope(existing, messages);

        try
        {
            Workset created = Workset.Create(document, TepConstants.CheckWorksetName);
            messages.Add("Создан рабочий набор «" + TepConstants.CheckWorksetName
                         + "»: проверочные элементы размещаются в нём.");
            return new TepWorksetScope(created.Id, messages);
        }
        catch (Exception exception)
        {
            messages.Add("Не удалось создать рабочий набор «" + TepConstants.CheckWorksetName
                         + "» (" + exception.Message + ") — проверочные элементы останутся в активном рабочем наборе.");
            return new TepWorksetScope(null, messages);
        }
    }

    /// <summary>
    ///     Проверочный элемент размещён не в рабочем наборе плагина (набор существует).
    ///     Нужен, чтобы переиспользуемые элементы прошлых прогонов исправить одной транзакцией.
    /// </summary>
    public static bool NeedsFix(Element? element, WorksetId? worksetId)
    {
        if (element is null || worksetId is null) return false;

        try
        {
            return element.WorksetId != worksetId;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Размещает элемент в рабочем наборе «ТЭП»; в одиночной модели ничего не делает.</summary>
    public void Apply(Element? element)
    {
        if (element is null || _worksetId is null) return;

        try
        {
            Parameter? parameter = element.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
            if (parameter is null || parameter.IsReadOnly)
            {
                ReportFailure("у элемента нет доступного параметра рабочего набора");
                return;
            }

            parameter.Set(_worksetId.IntegerValue);
        }
        catch (Exception exception)
        {
            ReportFailure(exception.Message);
        }
    }

    /// <summary>Ошибка назначения пишется один раз за прогон, а не на каждый элемент.</summary>
    private void ReportFailure(string reason)
    {
        if (_failureReported) return;

        _failureReported = true;
        _messages.Add("Не удалось разместить проверочные элементы в рабочем наборе «"
                      + TepConstants.CheckWorksetName + "» (" + reason + ").");
    }
}
