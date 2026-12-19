using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.Revit.DB;

namespace BimContour.Revit.Cutoff.Services;

/// <summary>
///     Работа с рабочими наборами модели: поиск/создание набора по имени и назначение его
///     элементу. Общая для объёмов помещений и отсечек, поэтому живёт отдельным сервисом.
/// </summary>
public sealed class WorksetService
{
    /// <summary>
    ///     Находит пользовательский рабочий набор по имени или создаёт его. Если модель не в режиме
    ///     совместной работы, при <paramref name="enableWorksharingIfNeeded" /> включает его (иначе
    ///     наборы создать нельзя).
    /// </summary>
    /// <param name="document">Документ модели.</param>
    /// <param name="worksetName">Имя набора; пустое имя — набор не нужен, возвращается <see cref="WorksetId.InvalidWorksetId" />.</param>
    /// <param name="enableWorksharingIfNeeded">Включать режим совместной работы, если модель не в нём.</param>
    /// <returns>Id рабочего набора или <see cref="WorksetId.InvalidWorksetId" />, когда имя пустое.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Модель не в режиме совместной работы, а включать его запрещено настройкой, либо набор не
    ///     удалось создать.
    /// </exception>
    public WorksetId EnsureWorkset(Document document, string worksetName, bool enableWorksharingIfNeeded)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (string.IsNullOrWhiteSpace(worksetName)) return WorksetId.InvalidWorksetId;

        if (!document.IsWorkshared)
        {
            if (!enableWorksharingIfNeeded)
            {
                throw new InvalidOperationException(
                    $"Модель не в режиме совместной работы: рабочий набор «{worksetName}» создать нельзя.");
            }

            document.EnableWorksharing("Общие уровни и сетки", "Рабочие наборы");
        }

        var existing = FindWorkset(document, worksetName);
        if (existing is not null) return existing.Id;

        using var transaction = new Transaction(document, $"Отсечки: создать рабочий набор «{worksetName.Trim()}»");
        transaction.Start();
        var workset = Workset.Create(document, worksetName.Trim());
        transaction.Commit();
        return workset.Id;
    }

    /// <summary>Находит пользовательский рабочий набор по имени; <see langword="null" /> — не найден.</summary>
    public Workset? FindWorkset(Document document, string worksetName)
    {
        if (document is null || !document.IsWorkshared || string.IsNullOrWhiteSpace(worksetName)) return null;

        foreach (var workset in new FilteredWorksetCollector(document).OfKind(WorksetKind.UserWorkset).ToWorksets())
        {
            if (string.Equals(workset.Name.Trim(), worksetName.Trim(), StringComparison.OrdinalIgnoreCase))
                return workset;
        }

        return null;
    }

    /// <summary>Имя рабочего набора элемента модели; <see langword="null" />, если документ не в режиме совместной работы.</summary>
    public string? NameOf(Document document, Element element)
    {
        if (document is null || element is null || !document.IsWorkshared) return null;

        var worksetId = element.WorksetId;
        return worksetId == WorksetId.InvalidWorksetId ? null : document.GetWorksetTable().GetWorkset(worksetId)?.Name;
    }

    /// <summary>
    ///     Назначает элементу рабочий набор. Возвращает <see langword="false" />, если параметр
    ///     набора не записывается (тогда вызывающий решает, считать это ошибкой или пропуском).
    /// </summary>
    public bool TryAssign(Element element, WorksetId worksetId)
    {
        if (element is null || worksetId == WorksetId.InvalidWorksetId) return false;

        var parameter = element.get_Parameter(BuiltInParameter.ELEM_PARTITION_PARAM);
        if (parameter is null || parameter.IsReadOnly) return false;

        parameter.Set(worksetId.IntegerValue);
        return true;
    }

    /// <summary>Проверяет, что элемент лежит в заданном рабочем наборе.</summary>
    public bool IsInWorkset(Element element, WorksetId worksetId)
        => element is not null && worksetId != WorksetId.InvalidWorksetId && element.WorksetId == worksetId;

    /// <summary>Форматирует отметку в миллиметрах для сообщений интерфейса.</summary>
    public static string FormatMillimetres(double feetValue)
        => Math.Round(feetValue * 304.8, 1).ToString("0.#", CultureInfo.CurrentCulture);
}
