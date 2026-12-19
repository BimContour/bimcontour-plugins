using BimContour.Revit.WallByFace.Core.Contours;

namespace BimContour.Revit.WallByFace.Core.Results;

/// <summary>The user-facing Russian texts of the contour engine.</summary>
public static class ContourText
{
    /// <summary>Describes a contour issue kind.</summary>
    public static string Issue(ContourIssueKind kind) => kind switch
    {
        ContourIssueKind.OpenChain => "Контур не замкнут: у цепочки стен есть свободные концы.",
        ContourIssueKind.Branch => "В узле контура сходятся более двух стен — контур неоднозначен.",
        ContourIssueKind.Degenerate => "Вырожденная стена: длина оси равна нулю.",
        ContourIssueKind.DuplicateWall => "Стена встречается в контуре дважды.",
        ContourIssueKind.TooFewWalls => "Недостаточно стен для замкнутого контура.",
        _ => "Стена не вошла в замкнутый контур."
    };

    /// <summary>Describes an arc whose radius collapses when the contour is offset.</summary>
    public static string ArcCollapsed(long wallId) =>
        $"Смещение слишком велико: дуга стены {wallId} схлопывается.";

    /// <summary>Describes two neighbouring offset curves that cannot be joined.</summary>
    public static string JointNotResolved(long firstWallId, long secondWallId) =>
        $"Не удалось состыковать смещённые участки стен {firstWallId} и {secondWallId}.";

    /// <summary>Describes an offset segment that turned against the contour direction.</summary>
    public static string SegmentInverted(long wallId) =>
        $"Смещение слишком велико: смещённый участок стены {wallId} вывернулся.";

    /// <summary>Describes an offset segment whose length became zero.</summary>
    public static string SegmentTooShort(long wallId) =>
        $"Смещение слишком велико: у стены {wallId} не осталось длины.";

    /// <summary>Describes a self-intersecting offset contour.</summary>
    public static string SelfIntersection(long wallId) =>
        $"Смещение слишком велико: смещённый контур самопересекается (стена {wallId}).";

    /// <summary>Describes an attempt to offset an empty contour.</summary>
    public static string EmptyLoop() => "Контур пуст — смещать нечего.";
}
