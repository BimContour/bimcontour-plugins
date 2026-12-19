using System;
using System.Globalization;
using System.Text;

namespace BimContour.Revit.SmartContour.Core.Dimensions;

/// <summary>
///     User-facing Russian texts of the dimension chain results: status labels, the dimension id and
///     the one-line summary. Kept in the domain so the wording is unit tested once.
/// </summary>
public static class DimensionChainText
{
    /// <summary>«Создан» or «Пропущен».</summary>
    public static string StatusLabel(bool created) => created ? "Создан" : "Пропущен";

    /// <summary>The dimension id as text, or a dash for a skipped chain.</summary>
    public static string DimensionId(long? dimensionId) =>
        dimensionId.HasValue ? dimensionId.Value.ToString(CultureInfo.InvariantCulture) : "—";

    /// <summary>The one-line summary of a dimension chain run.</summary>
    public static string Summary(int chainCount, int createdCount, int skippedCount, int tickCount)
    {
        var builder = new StringBuilder();
        builder.Append("Размерные цепочки: цепочек ").Append(chainCount);
        builder.Append(", создано ").Append(createdCount);
        builder.Append(", пропущено ").Append(skippedCount);
        builder.Append(", тиков ").Append(tickCount).Append('.');
        return builder.ToString();
    }

    /// <summary>The summary of a run that could not build any chain.</summary>
    public static string NoChains => "Размерные цепочки не построены: на виде нет замкнутого контура перекрытий.";
}
