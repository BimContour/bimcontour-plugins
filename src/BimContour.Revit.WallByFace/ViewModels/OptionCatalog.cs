using BimContour.Revit.WallByFace.Core.Targets;

namespace BimContour.Revit.WallByFace.ViewModels;

/// <summary>
///     The labels the window asks the engine to select: the target category, the edge rule, the face
///     choice and the rule operators.
/// </summary>
public static class OptionCatalog
{
    /// <summary>
    ///     The target categories of a run, matched by the core <c>TargetKind</c> value: walls are built
    ///     by the faces of the elements, the profile categories by their edges.
    /// </summary>
    public static IReadOnlyList<OptionItem> Targets { get; } = new[]
    {
        new OptionItem((int)TargetKind.Walls, TargetText.Name(TargetKind.Walls)),
        new OptionItem((int)TargetKind.Fascia, TargetText.Name(TargetKind.Fascia)),
        new OptionItem((int)TargetKind.Gutter, TargetText.Name(TargetKind.Gutter)),
        new OptionItem((int)TargetKind.SlabEdge, TargetText.Name(TargetKind.SlabEdge))
    };

    /// <summary>The edge rules offered for the profile targets, matched by the core <c>EdgeMode</c> value.</summary>
    public static IReadOnlyList<OptionItem> EdgeModes { get; } = new[]
    {
        new OptionItem((int)EdgeMode.Bottom, "Нижние (карнизные) кромки"),
        new OptionItem((int)EdgeMode.Contour, "Весь контур элемента")
    };

    /// <summary>
    ///     What the walls are built from, matched by the core <c>WallBasis</c> value: the faces of the
    ///     source elements (the original modes) or their edges rebuilt as wall location curves.
    /// </summary>
    public static IReadOnlyList<OptionItem> WallBases { get; } = new[]
    {
        new OptionItem((int)WallBasis.Faces, "По граням элемента"),
        new OptionItem((int)WallBasis.Edges, "По кромкам (по трассе)")
    };

    /// <summary>
    ///     The face choices offered by the setup tab, matched by the core <c>FaceMode</c> value: the
    ///     side faces of walls, panels and generic models relative to the building, the same sides
    ///     relative to the element's own local axes, and the soffit directions after them.
    /// </summary>
    public static IReadOnlyList<OptionItem> FaceModes { get; } = new[]
    {
        new OptionItem(2, "Наружная грань (смотрит от здания)"),
        new OptionItem(3, "Внутренняя грань (смотрит в здание)"),
        new OptionItem(4, "Спереди (ось +Y элемента)"),
        new OptionItem(5, "Сзади (ось −Y элемента)"),
        new OptionItem(6, "Слева (ось −X элемента)"),
        new OptionItem(7, "Справа (ось +X элемента)"),
        new OptionItem(0, "Вниз (наружная сторона подшивки)"),
        new OptionItem(1, "Вверх (верхняя сторона)")
    };

    /// <summary>The rule operators offered by the setup tab, matched by the core operator value.</summary>
    public static IReadOnlyList<OptionItem> Operators { get; } = new[]
    {
        new OptionItem(0, "Равно"),
        new OptionItem(1, "Не равно"),
        new OptionItem(6, "Содержит"),
        new OptionItem(7, "Не содержит"),
        new OptionItem(8, "Параметр есть")
    };
}
