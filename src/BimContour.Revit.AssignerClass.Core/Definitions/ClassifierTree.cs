using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>The classifier code tree built from a flat list of <see cref="CodeEntry" /> items.</summary>
public sealed class ClassifierTree
{
    public ClassifierTree(IReadOnlyList<CodeNode> roots)
    {
        Roots = roots ?? throw new ArgumentNullException(nameof(roots));
    }

    /// <summary>The top-level code nodes.</summary>
    public IReadOnlyList<CodeNode> Roots { get; }
}
