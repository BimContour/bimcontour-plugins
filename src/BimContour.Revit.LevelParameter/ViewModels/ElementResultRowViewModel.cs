using System.Globalization;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.ViewModels;

/// <summary>
///     One row of the «Результаты» table: the element id, name and category, the localized status, the
///     written value and the skip reason.
/// </summary>
public sealed class ElementResultRowViewModel
{
    public ElementResultRowViewModel(ElementResult result)
    {
        Result = result;
        Id = result.ElementId.ToString(CultureInfo.InvariantCulture);
        Name = result.ElementName;
        Category = result.Category;
        StatusLabel = ElementStatusLabel.For(result.Status);
        WrittenValue = result.WrittenValue;
        Reason = result.Reason;
    }

    /// <summary>The underlying result, used by the column filters.</summary>
    public ElementResult Result { get; }

    public string Id { get; }

    public string Name { get; }

    public string Category { get; }

    public string StatusLabel { get; }

    public string WrittenValue { get; }

    public string Reason { get; }
}
