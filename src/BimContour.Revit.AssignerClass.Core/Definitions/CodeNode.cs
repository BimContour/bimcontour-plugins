using System;
using System.Collections.Generic;

namespace BimContour.Revit.AssignerClass.Core.Definitions;

/// <summary>
///     A node of the classifier tree. <see cref="Code" /> is the full dotted code of the node; an
///     intermediate node built from a code segment without its own <see cref="CodeEntry" /> has no
///     <see cref="Title" /> and no <see cref="HasOwnValue" />.
/// </summary>
public sealed class CodeNode
{
    public CodeNode(string code, string? title, bool hasOwnValue, IReadOnlyList<CodeNode> children)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Title = title;
        HasOwnValue = hasOwnValue;
        Children = children ?? throw new ArgumentNullException(nameof(children));
    }

    /// <summary>The full dotted code of the node, for example <c>21.02</c>.</summary>
    public string Code { get; }

    /// <summary>The title of the code entry; <see langword="null" /> for intermediate nodes.</summary>
    public string? Title { get; }

    /// <summary>
    ///     Whether the node's full code is itself an entry of the source set — such a node is both a
    ///     value and, when it has children, a branch.
    /// </summary>
    public bool HasOwnValue { get; }

    /// <summary>The child nodes ordered naturally by their last code segment.</summary>
    public IReadOnlyList<CodeNode> Children { get; }
}
