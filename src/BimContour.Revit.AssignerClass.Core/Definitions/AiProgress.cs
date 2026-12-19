namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>The progress of one AI assignment run, reported after every batch.</summary>
public sealed class AiProgress
{
    public AiProgress(int batchIndex, int batchCount, int processedElements, int totalElements)
    {
        BatchIndex = batchIndex;
        BatchCount = batchCount;
        ProcessedElements = processedElements;
        TotalElements = totalElements;
    }

    /// <summary>The batch being reported, 1-based.</summary>
    public int BatchIndex { get; }

    /// <summary>The total number of batches in the run.</summary>
    public int BatchCount { get; }

    /// <summary>How many elements have been processed so far.</summary>
    public int ProcessedElements { get; }

    /// <summary>How many elements the run covers.</summary>
    public int TotalElements { get; }
}
