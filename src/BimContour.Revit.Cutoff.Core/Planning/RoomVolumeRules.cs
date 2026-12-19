using System;
using System.Globalization;
using BimContour.Revit.Cutoff.Core.Settings;

namespace BimContour.Revit.Cutoff.Core.Planning;

/// <summary>
///     Чистые правила 3D-объёмов помещений: маркер объёма (ApplicationId, комментарий «Объем
///     помещения N; RoomId=id») и перевод единиц. Без Revit API — проверяется юнит-тестами.
/// </summary>
public static class RoomVolumeRules
{
    /// <summary>Свой ли это объём помещения.</summary>
    public static bool IsOwnApplicationId(string? applicationId)
        => string.Equals(applicationId, CutoffDefaults.RoomVolumeApplicationId, StringComparison.Ordinal);

    /// <summary>Футов в метре (Revit API работает в футах).</summary>
    public const double FeetPerMeter = 1.0 / 0.3048;

    /// <summary>Коэффициент перевода объёма из футов³ в метры³.</summary>
    public const double CubicFeetToCubicMeters = 0.028316846592;

    /// <summary>Коэффициент перевода площади из футов² в метры².</summary>
    public const double SquareFeetToSquareMeters = 0.09290304;

    /// <summary>Допуск сверки габаритов созданного объёма с габаритом помещения, мм.</summary>
    public const double ValidationToleranceMm = 1.0;

    /// <summary>Вершины контура ближе этого расстояния склеиваются, мм.</summary>
    public const double BoundaryVertexToleranceMm = 0.1;

    /// <summary>Последняя вершина контура ближе этого притягивается к первой, мм.</summary>
    public const double BoundaryClosingToleranceMm = 50.0;

    /// <summary>
    ///     Текст комментария созданного объёма: «Объем помещения &lt;номер&gt;; RoomId=&lt;id&gt;»
    ///     (буква «е», как в исходном алгоритме).
    /// </summary>
    /// <param name="number">Номер помещения.</param>
    /// <param name="roomId">Id помещения.</param>
    public static string BuildComment(string number, long roomId)
        => CutoffDefaults.RoomVolumeCommentPrefix + number
           + "; " + CutoffDefaults.RoomIdCommentToken + roomId.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     Разбирает id помещения из комментария объёма по токену «RoomId=». В отличие от исходного
    ///     <c>Contains("RoomId=12")</c>, токен читается целиком, поэтому «RoomId=123» не считается
    ///     объёмом помещения 12.
    /// </summary>
    /// <param name="comment">Комментарий элемента «Обобщенные модели».</param>
    /// <param name="roomId">Найденный id помещения; 0 — не найден.</param>
    public static bool TryParseRoomId(string? comment, out long roomId)
    {
        roomId = 0;
        if (string.IsNullOrEmpty(comment)) return false;

        var searchFrom = 0;
        while (searchFrom < comment!.Length)
        {
            var tokenIndex = comment.IndexOf(CutoffDefaults.RoomIdCommentToken, searchFrom, StringComparison.Ordinal);
            if (tokenIndex < 0) return false;

            var digitsStart = tokenIndex + CutoffDefaults.RoomIdCommentToken.Length;
            var digitsEnd = digitsStart;
            while (digitsEnd < comment.Length && comment[digitsEnd] >= '0' && comment[digitsEnd] <= '9') digitsEnd++;

            if (digitsEnd > digitsStart
                && long.TryParse(
                    comment.Substring(digitsStart, digitsEnd - digitsStart),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var value)
                && value > 0)
            {
                roomId = value;
                return true;
            }

            searchFrom = digitsStart;
        }

        return false;
    }

    /// <summary>Есть ли в комментарии токен «RoomId=&lt;id&gt;» именно этого помещения.</summary>
    public static bool ContainsRoomId(string? comment, long roomId)
        => TryParseRoomId(comment, out var parsed) && parsed == roomId;

    /// <summary>Перевод объёма из футов³ в метры³ (без округления).</summary>
    public static double ToCubicMeters(double cubicFeet) => cubicFeet * CubicFeetToCubicMeters;

    /// <summary>Перевод площади из футов² в метры² (без округления).</summary>
    public static double ToSquareMeters(double squareFeet) => squareFeet * SquareFeetToSquareMeters;
}
