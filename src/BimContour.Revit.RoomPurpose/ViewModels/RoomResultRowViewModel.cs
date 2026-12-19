using System.Globalization;
using BimContour.Revit.RoomPurpose.Core.Definitions;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One row of the «Результаты» table: the element id, name and category, the localized status,
///     the written value, the source and the skip reason.
/// </summary>
public sealed class RoomResultRowViewModel
{
    public RoomResultRowViewModel(ElementResult result)
    {
        Result = result;
        Id = result.ElementId.ToString(CultureInfo.InvariantCulture);
        Name = result.ElementName;
        Category = result.Category;
        StatusLabel = RoomStatusLabel.For(result.Status);
        WrittenValue = result.WrittenValue;
        FloorNumber = result.FloorNumber;
        Source = result.Source;
        Reason = result.Reason;
    }

    /// <summary>The underlying result, used by the column filters.</summary>
    public ElementResult Result { get; }

    public string Id { get; }

    public string Name { get; }

    public string Category { get; }

    public string StatusLabel { get; }

    public string WrittenValue { get; }

    public string FloorNumber { get; }

    public string Source { get; }

    public string Reason { get; }
}
