using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One editable row of the «Справочники» editor table: the code and its title. The row converts
///     back to a <see cref="CodeEntry" /> when the set is saved or applied.
/// </summary>
public sealed partial class CodeEntryRowViewModel : ObservableObject
{
    /// <summary>Creates an editable row from a code entry.</summary>
    public CodeEntryRowViewModel(CodeEntry entry)
        : this(entry.Code, entry.Title)
    {
    }

    /// <summary>Creates an editable row from the raw cell values.</summary>
    public CodeEntryRowViewModel(string code, string? title)
    {
        _code = code ?? string.Empty;
        _title = title ?? string.Empty;
    }

    /// <summary>The dotted classifier code. Edited in place.</summary>
    [ObservableProperty] private string _code;

    /// <summary>The code's title; empty text means no title.</summary>
    [ObservableProperty] private string _title;

    /// <summary>
    ///     Converts the row back to a core entry: the code is trimmed and an empty title becomes
    ///     <see langword="null" />.
    /// </summary>
    public CodeEntry ToEntry()
    {
        return new CodeEntry(
            Code.Trim(),
            string.IsNullOrWhiteSpace(Title) ? null : Title.Trim());
    }
}
