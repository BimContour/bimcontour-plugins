using System.Linq;
using System.Windows.Media;
using BimContour.Revit.MullionMerge.Core.Results;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>One row of the results table.</summary>
public sealed class MergeResultRowViewModel
{
    private static readonly Brush AppliedBrush = CreateBrush(0x10, 0x7C, 0x10);
    private static readonly Brush SkippedBrush = CreateBrush(0x61, 0x61, 0x61);
    private static readonly Brush ErrorBrush = CreateBrush(0xC6, 0x28, 0x28);

    private MergeResultRowViewModel(MergeReportRow row)
    {
        Id = row.WallId;
        WallTypeName = row.WallTypeName;
        StatusLabel = MergeText.StatusLabel(row.Status);
        Message = row.Message;
        PreservedPanels = row.PreservedPanelIds.Count == 0
            ? "—"
            : string.Join(", ", row.PreservedPanelIds);
        StatusBrush = row.Status switch
        {
            MergeStatus.Applied => AppliedBrush,
            MergeStatus.Error => ErrorBrush,
            _ => SkippedBrush
        };
    }

    public long Id { get; }
    public string WallTypeName { get; }
    public string StatusLabel { get; }
    public string Message { get; }
    public string PreservedPanels { get; }
    public Brush StatusBrush { get; }

    public static MergeResultRowViewModel FromResult(MergeReportRow row) => new(row);

    private static Brush CreateBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
