namespace BimContour.Revit.WallByFace.Core.Targets;

/// <summary>
///     Which category the plugin creates per source element: the walls by face — the original mode of
///     «Стены по граням» — or a hosted profile along the edges of the element. The values are stored in
///     the settings file as <see cref="int" />, so an old settings file keeps loading: the walls keep
///     the default zero.
/// </summary>
public enum TargetKind
{
    /// <summary>Real walls on the selected faces; the original «Стены по граням» mode.</summary>
    Walls = 0,

    /// <summary>«Выступающий профиль» (<c>OST_Fascia</c>) along the edges of a roof.</summary>
    Fascia = 1,

    /// <summary>«Желоб» (<c>OST_Gutter</c>) along the edges of a roof.</summary>
    Gutter = 2,

    /// <summary>«Краевой выступ» (<c>OST_EdgeSlab</c>) along the edges of a floor.</summary>
    SlabEdge = 3
}
