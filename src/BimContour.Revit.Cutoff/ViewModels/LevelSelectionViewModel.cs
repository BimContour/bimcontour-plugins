using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.Cutoff.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>
///     Единственный выбор этажей плагина: таблица уровней — шаг 3 вкладки «Главное», а все шаги
///     пайплайна читают из неё один и тот же набор id.
/// </summary>
/// <remarks>
///     Отдельной таблицы для отсечек нет: шаги 4–5 находятся на той же вкладке и читают
///     <see cref="SelectedLevelIds" />.
/// </remarks>
public sealed partial class LevelSelectionViewModel : ObservableObject
{
    private readonly SelectAllTracker<LevelOptionRow> _selectAll;

    /// <summary>Создаёт общий выбор этажей.</summary>
    public LevelSelectionViewModel()
    {
        _selectAll = new SelectAllTracker<LevelOptionRow>(
            row => row.IsSelected,
            (row, value) => row.IsSelected = value,
            value => IsAllSelected = value);
    }

    /// <summary>Уровни документа с отметками для ограничения операции.</summary>
    public ObservableCollection<LevelOptionRow> Levels { get; } = new();

    /// <summary>
    ///     Состояние чекбокса «выбрать все» в заголовке таблицы этажей: <c>true</c> — отмечены все,
    ///     <c>false</c> — ни одной, <c>null</c> — отмечена часть.
    /// </summary>
    [ObservableProperty]
    private bool? _isAllSelected;

    /// <summary>Выбранные id уровней; пусто — все уровни.</summary>
    public IReadOnlyList<long> SelectedLevelIds => Levels.Where(level => level.IsSelected).Select(level => level.Id).ToList();

    partial void OnIsAllSelectedChanged(bool? value) => _selectAll.Apply(value);

    /// <summary>
    ///     Перечитывает уровни документа, сохраняя отметки пользователя: окно немодальное, модель
    ///     могли изменить между показами.
    /// </summary>
    /// <param name="document">Активный документ Revit.</param>
    public void Reload(Document document)
    {
        var selected = Levels.Where(level => level.IsSelected).Select(level => level.Id).ToHashSet();
        Levels.Clear();
        var levels = new FilteredElementCollector(document)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(level => level.Elevation)
            .Select(level => new LevelOptionRow(ElementIdCompat.ToLong(level.Id), level.Name, level.Elevation * 304.8))
            .ToList();
        foreach (var level in levels)
        {
            level.IsSelected = selected.Contains(level.Id);
            Levels.Add(level);
        }

        _selectAll.Track(Levels);
    }
}
