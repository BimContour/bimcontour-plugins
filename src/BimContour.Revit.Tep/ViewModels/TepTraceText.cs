using System.Text;
using BimContour.Revit.Tep.Core.Calculation;
using BimContour.Revit.Tep.Core.Positions;
using BimContour.Revit.Tep.Core.Text;

namespace BimContour.Revit.Tep.ViewModels;

/// <summary>
///     Builds the text of the «Проверочный след» pane from the calculation trace of a position: the
///     position header, the applied method and status, then every trace section with its column
///     headers, rows and note. The text is monospace and read-only, so a reviewer can select and copy
///     the whole calculation.
/// </summary>
public static class TepTraceText
{
    /// <summary>The column separator of the trace tables.</summary>
    private const string ColumnSeparator = " | ";

    private const string NoSelection =
        "Выберите позицию в таблице — здесь появится проверочный след: шаги расчёта, исходные этажи, документы и формулы.";

    /// <summary>The hint shown while no position is selected.</summary>
    public static string Hint => NoSelection;

    /// <summary>
    ///     Formats the full calculation trace of <paramref name="result" /> as plain monospace text.
    /// </summary>
    /// <param name="result">The calculated position, including its trace.</param>
    public static string Format(TepPositionResult result)
    {
        if (result is null) throw new ArgumentNullException(nameof(result));

        var builder = new StringBuilder();
        builder.Append("Позиция ").Append(result.Position.Order)
            .Append(". ").AppendLine(result.Position.Title);
        builder.Append("Метод: ").AppendLine(result.MethodDisplayName);
        builder.Append("Статус: ").AppendLine(result.StatusText);
        builder.Append("Единица: ").AppendLine(TepUnitText.Short(result.Position.Unit));
        builder.Append("Значение: ").AppendLine(result.ValueText);
        builder.Append("Порядок вывода: №").Append(result.Position.Order).Append(", группа «")
            .Append(result.Position.Group).AppendLine("».");
        builder.Append("Пояснение каталога: ").AppendLine(result.Position.Hint);

        if (!string.IsNullOrWhiteSpace(result.Result.Note))
        {
            builder.AppendLine();
            builder.Append("Примечание: ").AppendLine(result.Result.Note);
        }

        builder.AppendLine();
        AppendTrace(builder, result.Result.Trace);
        return builder.ToString().TrimEnd();
    }

    private static void AppendTrace(StringBuilder builder, TepTrace trace)
    {
        if (trace.IsEmpty)
        {
            builder.AppendLine("Проверочный след пуст: метод не раскрывает промежуточные данные.");
            return;
        }

        var step = 1;
        foreach (TepTraceSection section in trace.Sections)
        {
            builder.Append("Шаг ").Append(step++).Append(". ").AppendLine(section.Title);

            if (section.Headers.Count > 0)
                builder.Append("    ").AppendLine(string.Join(ColumnSeparator, section.Headers));

            foreach (string[] row in section.Rows)
                builder.Append("    ").AppendLine(string.Join(ColumnSeparator, row));

            if (!string.IsNullOrWhiteSpace(section.Note))
                builder.Append("    ").AppendLine(section.Note);

            builder.AppendLine();
        }

        // The loop appends a separator after every section, including the last one.
        builder.Length -= Environment.NewLine.Length;
    }
}
