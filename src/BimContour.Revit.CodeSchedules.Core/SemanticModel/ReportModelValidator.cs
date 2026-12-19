using System;
using System.Collections.Generic;
using System.Linq;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>
///     Validates a parsed report model and collects non-blocking warnings: a rule that would match
///     every element, an unknown field or operator, a position without a code or parameters, and a
///     duplicate classifier code. The plugin still loads such a model — the affected position is
///     skipped or shown as a warning instead of blocking all other positions.
/// </summary>
public sealed class ReportModelValidator
{
    /// <summary>Validates the positions of a model.</summary>
    /// <param name="positions">The positions in export order.</param>
    /// <returns>The warnings in a stable order (position by position).</returns>
    public IReadOnlyList<string> Validate(IReadOnlyList<ReportPosition> positions)
    {
        if (positions is null) throw new ArgumentNullException(nameof(positions));

        var warnings = new List<string>();
        if (positions.Count == 0)
        {
            warnings.Add("В модели нет ни одной позиции.");
            return warnings;
        }

        var enabled = positions.Where(position => position.Enabled).ToList();
        if (enabled.Count == 0)
            warnings.Add("В модели нет включённых позиций: создавать спецификации и виды не из чего.");

        var codes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var position in enabled)
        {
            var label = PositionLabel(position);

            if (position.Code.Length == 0)
            {
                warnings.Add($"Позиция {label}: не заполнен код классификатора.");
            }
            else if (codes.TryGetValue(position.Code, out var count))
            {
                codes[position.Code] = count + 1;
                warnings.Add($"Позиция {label}: код встречается в модели несколько раз.");
            }
            else
            {
                codes[position.Code] = 1;
            }

            if (position.Article.Length == 0)
                warnings.Add($"Позиция {label}: не заполнено название статьи.");

            ValidateClassification(position, label, warnings);
            if (position.Parameters.Required.Count == 0)
                warnings.Add($"Позиция {label}: в модели нет обязательных параметров.");

            if (position.Parameters.EffectiveColumns.Count == 0)
                warnings.Add($"Позиция {label}: в модели нет столбцов спецификации.");
        }

        return warnings;
    }

    /// <summary>Validates an already built model.</summary>
    public IReadOnlyList<string> Validate(ReportModel model)
    {
        if (model is null) throw new ArgumentNullException(nameof(model));
        return Validate(model.Positions);
    }

    private static void ValidateClassification(
        ReportPosition position,
        string label,
        ICollection<string> warnings)
    {
        var classification = position.Classification;
        if (classification.Method == ClassificationMethod.Unknown)
        {
            warnings.Add($"Позиция {label}: неизвестный способ классификации — статья не будет сопоставлена.");
            return;
        }

        if (classification.IsEmptyRule)
        {
            warnings.Add($"Позиция {label}: пустое правило классификации — статья не будет сопоставлена.");
            return;
        }

        if (classification.Method == ClassificationMethod.ClassifierDescription
            && classification.Values.Count == 0
            && !classification.AllConditions.Any(condition =>
                condition.Field.Kind == FieldReferenceKind.TypeParameter))
        {
            warnings.Add($"Позиция {label}: не заполнено описание классификатора.");
        }

        if (classification.Method == ClassificationMethod.Category && classification.Categories.Count == 0)
            warnings.Add($"Позиция {label}: не заполнена категория Revit.");

        foreach (var condition in classification.AllConditions)
        {
            if (!condition.Field.IsKnown)
            {
                warnings.Add($"Позиция {label}: неизвестное поле условия «{condition.RawField}» — условие пропущено.");
            }

            if (condition.Operator == ComparisonOperator.Unknown)
            {
                warnings.Add($"Позиция {label}: неизвестный оператор условия «{condition.RawField}» — условие пропущено.");
            }

            if (condition.Value.IsEmpty
                && condition.Field.Kind is FieldReferenceKind.Bounding or FieldReferenceKind.Material)
            {
                warnings.Add($"Позиция {label}: пустое значение условия «{condition.RawField}» — условие пропущено.");
            }

            if (condition.Operator is (ComparisonOperator.In or ComparisonOperator.NotIn)
                && condition.Value.Kind != ConditionValueKind.Array)
            {
                warnings.Add($"Позиция {label}: оператор списка у «{condition.RawField}» без списка значений — условие пропущено.");
            }
        }
    }

    private static string PositionLabel(ReportPosition position)
    {
        if (position.Code.Length > 0) return position.Code;
        return position.Article.Length > 0 ? "«" + position.Article + "»" : "без кода";
    }
}
