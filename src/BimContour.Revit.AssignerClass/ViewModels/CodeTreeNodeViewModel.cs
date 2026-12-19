using System.Collections.ObjectModel;
using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     A node of the «Коды» tab tree: an intermediate code branch or a leaf code with a checkbox
///     that puts the code into the working set.
/// </summary>
public sealed partial class CodeTreeNodeViewModel : ObservableObject
{
    /// <summary>
    ///     Creates the node from its core tree counterpart. Children are added by the caller.
    /// </summary>
    public CodeTreeNodeViewModel(CodeNode node)
    {
        Node = node ?? throw new ArgumentNullException(nameof(node));
        Code = node.Code;
        Title = node.Title;
        HasOwnValue = node.HasOwnValue;
        IsLeaf = node.Children.Count == 0;
    }

    /// <summary>
    ///     The core tree node this view model was built from.
    /// </summary>
    public CodeNode Node { get; }

    /// <summary>The full dotted code of the node, for example <c>21.02.01</c>.</summary>
    public string Code { get; }

    /// <summary>The code title; <see langword="null" /> for intermediate branches.</summary>
    public string? Title { get; }

    /// <summary>Whether the node is a code (no children) rather than an intermediate branch.</summary>
    public bool IsLeaf { get; }

    /// <summary>Whether the node's own code is a value of the source set, not just a prefix branch.</summary>
    public bool HasOwnValue { get; }

    /// <summary>The inverse of <see cref="IsLeaf" />, for view bindings that show one or the other.</summary>
    public bool IsBranch => !IsLeaf;

    /// <summary>Whether the node carries a checkbox that puts its code into the working set.</summary>
    public bool IsSelectable => IsLeaf || HasOwnValue;

    public ObservableCollection<CodeTreeNodeViewModel> Children { get; } = new();

    /// <summary>
    ///     The branch caption: «код — название» when the branch is itself a value, the title when the
    ///     classifier has one, the code otherwise.
    /// </summary>
    public string BranchText => HasOwnValue ? LeafText : string.IsNullOrWhiteSpace(Title) ? Code : Title!;

    /// <summary>The leaf caption: «код — название», or the bare code when it has no title.</summary>
    public string LeafText => string.IsNullOrWhiteSpace(Title) ? Code : $"{Code} — {Title}";

    /// <summary>Expansion state of a branch; branches start expanded.</summary>
    [ObservableProperty] private bool _isExpanded = true;

    /// <summary>Whether the code is in the working set. Only selectable nodes are checked.</summary>
    [ObservableProperty] private bool _isChecked;

    /// <summary>Whether the node passes the current search filter; hidden nodes stay out of the tree.</summary>
    [ObservableProperty] private bool _isVisible = true;

    /// <summary>Whether the node itself matches the search text, by code or by title.</summary>
    public bool Contains(string text)
        => text.Length == 0
           || Code.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0
           || (Title?.IndexOf(text, StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;

    partial void OnIsCheckedChanged(bool value) => CheckedChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>Raised after <see cref="IsChecked" /> changes; used to keep the selected count in sync.</summary>
    public event EventHandler? CheckedChanged;
}
