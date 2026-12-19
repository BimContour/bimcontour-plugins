using System.Globalization;
using System.Text;

namespace BimContour.Revit.ModelComparer.Models;

/// <summary>
///     Formats the one-line summary of the linked models a comparison run included: how many links of
///     each model were loaded, how many elements they added and how many links were skipped because
///     they are unloaded. The text is shown under the run summary only when the run included linked
///     elements, so it never reads as a failure of a run that did not ask for links.
/// </summary>
public static class LinkSummaryText
{
    private const string NoLinksText = "Связи включены, но связанных моделей в документах нет.";

    /// <summary>
    ///     Formats the links of both compared models as
    ///     «Связи: старая — загружено 2 из 3, элементов 1500; новая — загружено 2 из 2, элементов 1600.».
    ///     When at least one link is unloaded the final period is replaced by
    ///     «; выгруженные связи пропущены: 1.». When neither model has links the result is
    ///     «Связи включены, но связанных моделей в документах нет.». Numbers carry no group separators,
    ///     so the line does not depend on the current culture.
    /// </summary>
    /// <param name="originalLinks">The links of the old model as the snapshot reader found them.</param>
    /// <param name="modifiedLinks">The links of the new model as the snapshot reader found them.</param>
    /// <returns>The one-line link summary of the run.</returns>
    /// <exception cref="ArgumentNullException">A link list is <see langword="null" />.</exception>
    public static string Format(
        IReadOnlyList<LinkSnapshotInfo> originalLinks,
        IReadOnlyList<LinkSnapshotInfo> modifiedLinks)
    {
        if (originalLinks is null) throw new ArgumentNullException(nameof(originalLinks));
        if (modifiedLinks is null) throw new ArgumentNullException(nameof(modifiedLinks));

        if (originalLinks.Count == 0 && modifiedLinks.Count == 0) return NoLinksText;

        var original = Summarize(originalLinks);
        var modified = Summarize(modifiedLinks);
        var skipped = original.UnloadedCount + modified.UnloadedCount;

        var builder = new StringBuilder(160);
        builder.Append("Связи: старая — загружено ").Append(FormatNumber(original.LoadedCount));
        builder.Append(" из ").Append(FormatNumber(originalLinks.Count));
        builder.Append(", элементов ").Append(FormatNumber(original.ElementCount));
        builder.Append("; новая — загружено ").Append(FormatNumber(modified.LoadedCount));
        builder.Append(" из ").Append(FormatNumber(modifiedLinks.Count));
        builder.Append(", элементов ").Append(FormatNumber(modified.ElementCount));

        if (skipped == 0)
        {
            builder.Append('.');
        }
        else
        {
            builder.Append("; выгруженные связи пропущены: ").Append(FormatNumber(skipped)).Append('.');
        }

        return builder.ToString();
    }

    /// <summary>The counters of one model's links: loaded ones, their elements and the unloaded ones.</summary>
    private static LinkCounters Summarize(IReadOnlyList<LinkSnapshotInfo> links)
    {
        var loadedCount = 0;
        var unloadedCount = 0;
        var elementCount = 0;

        foreach (var link in links)
        {
            if (link.IsLoaded) loadedCount++;
            else unloadedCount++;

            elementCount += link.ElementCount;
        }

        return new LinkCounters(loadedCount, unloadedCount, elementCount);
    }

    private static string FormatNumber(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>The counters of the links of one model.</summary>
    private readonly struct LinkCounters
    {
        public LinkCounters(int loadedCount, int unloadedCount, int elementCount)
        {
            LoadedCount = loadedCount;
            UnloadedCount = unloadedCount;
            ElementCount = elementCount;
        }

        public int LoadedCount { get; }

        public int UnloadedCount { get; }

        public int ElementCount { get; }
    }
}
