using Autodesk.Revit.DB;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.Cutoff.ViewModels;

/// <summary>Один уровень в таблице выбора этажей вкладки «Главное» (шаг 3).</summary>
public sealed partial class LevelOptionRow : ObservableObject
{
    /// <summary>Создаёт строку уровня.</summary>
    public LevelOptionRow(long id, string name, double elevationMm)
    {
        Id = id;
        Name = name;
        ElevationMm = elevationMm;
    }

    /// <summary>Id уровня в документе.</summary>
    public long Id { get; }

    /// <summary>Имя уровня.</summary>
    public string Name { get; }

    /// <summary>Отметка уровня, мм.</summary>
    public double ElevationMm { get; }

    /// <summary>Отметка для таблицы.</summary>
    public string ElevationText => ElevationMm.ToString("0.#");

    /// <summary>Выбран ли уровень (ничего не отмечено — все уровни).</summary>
    [ObservableProperty]
    private bool _isSelected;
}
