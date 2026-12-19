namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     User-facing names of the target categories. Kept in the domain so the UI and the result messages
///     use one wording instead of repeating the strings.
/// </summary>
public static class TargetText
{
    /// <summary>The Russian name of the target category shown in the UI and in the result rows.</summary>
    /// <param name="kind">The target category.</param>
    public static string Name(TargetKind kind) => kind switch
    {
        TargetKind.Fascia => "Выступающий профиль",
        TargetKind.Gutter => "Желоб",
        TargetKind.SlabEdge => "Краевой выступ",
        _ => "Стены"
    };

    /// <summary>
    ///     The name of the element a profile lives on — a roof for a fascia and a gutter, a floor for a
    ///     slab edge. Empty for walls: they have no host element.
    /// </summary>
    /// <param name="kind">The target category.</param>
    public static string HostName(TargetKind kind) => kind switch
    {
        TargetKind.Fascia => "стена",
        TargetKind.Gutter => "крыша",
        TargetKind.SlabEdge => "перекрытие",
        _ => string.Empty
    };

    /// <summary>
    ///     Tells whether the target creates an element that is not a wall: a wall sweep («Выступающий
    ///     профиль») or a hosted profile («Желоб», «Краевой выступ»). Both live on a host element and are
    ///     accepted and rejected by the host kind.
    /// </summary>
    /// <param name="kind">The target category.</param>
    public static bool IsProfile(TargetKind kind) => kind != TargetKind.Walls;

    /// <summary>Tells whether the target creates walls of the «Стены» category.</summary>
    /// <param name="kind">The target category.</param>
    public static bool CreatesWalls(TargetKind kind) => kind == TargetKind.Walls;
}
