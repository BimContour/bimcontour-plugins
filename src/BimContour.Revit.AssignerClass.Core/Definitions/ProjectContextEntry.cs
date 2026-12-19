using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>One context file kept for a document.</summary>
public sealed class ProjectContextFile
{
    public ProjectContextFile(string fileName, DateTime addedUtc)
    {
        FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
        AddedUtc = addedUtc;
    }

    /// <summary>The file name inside the document's project folder.</summary>
    public string FileName { get; }

    /// <summary>When the file was added or last saved, in UTC.</summary>
    public DateTime AddedUtc { get; }
}
