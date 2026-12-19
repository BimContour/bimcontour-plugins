using BimContour.Revit.Cutoff.Core.Settings;

namespace BimContour.Revit.Cutoff.Core.Planning;

/// <summary>
///     Числовые пороги операции «поднять высоту помещений до низа перекрытия». Значения перенесены
///     из прежней редакции (<c>RoomHeightToSlab</c>) без изменений: менять их нельзя, иначе
///     результаты на тех же моделях разойдутся с историей. Живут в Core, чтобы юнит-тесты
///     проверяли правила без Revit API.
/// </summary>
public static class RoomHeightLimits
{
    /// <summary>Миллиметров в футе (единица измерения Revit API).</summary>
    public const double MillimetresPerFoot = 304.8;

    /// <summary>Допуск сверки верха помещения с низом перекрытия, мм (по умолчанию).</summary>
    public const double UndersideToleranceMm = CutoffDefaults.UndersideToleranceMm;

    /// <summary>Минимальная высота помещения: перекрытие ближе этого над низом не считается, мм.</summary>
    public const double MinRoomHeightMm = 500.0;

    /// <summary>Старт луча вверх от фактического низа помещения, мм.</summary>
    public const double RayStartOffsetMm = 1.0;

    /// <summary>Длина луча вверх (практический предел поиска перекрытия), мм.</summary>
    public const double RayLengthMm = 100000.0;

    /// <summary>Сдвиг точки на контуре помещения внутрь, чтобы луч не задел стену, мм.</summary>
    public const double SampleInsetMm = 100.0;

    /// <summary>Точки сэмплов ближе этого расстояния считаются одной точкой, мм.</summary>
    public const double SampleDedupMm = 10.0;

    /// <summary>Максимальное число сэмплов помещения (точка размещения + распределённые по контуру).</summary>
    public const int MaxSamples = 12;

    /// <summary>Порог «надземности»: нижняя отметка габарита помещения не ниже, мм.</summary>
    public const double AboveGroundThresholdMm = -10.0;

    /// <summary>Минимальный объём солида, который считается геометрией (футы³).</summary>
    public const double SolidVolumeEpsilon = 1e-9;

    /// <summary>Площадь помещения, ниже которой оно считается неразмещённым (футы²).</summary>
    public const double RoomAreaEpsilon = 1e-9;

    /// <summary>Эпсилон быстрого отсева солидов перекрытия по габариту (футы).</summary>
    public const double BoundsEpsilonFeet = 1e-6;

    /// <summary>
    ///     Помещение считается надземным, если его нижняя отметка не ниже
    ///     <see cref="AboveGroundThresholdMm" />. Помещение без прочитанного габарита надземным не
    ///     считается — фильтр «только надземные» пропускает его так же, как подземное.
    /// </summary>
    /// <param name="bottomZFeet">Нижняя отметка габарита помещения (футы); <see langword="null" /> — габарит не прочитан.</param>
    public static bool IsAboveGround(double? bottomZFeet)
        => bottomZFeet is double bottomZ && bottomZ >= AboveGroundThresholdMm / MillimetresPerFoot;
}
