using BimContour.Revit.AssignerClass.Core.Definitions;

namespace BimContour.Revit.AssignerClass.ViewModels;

/// <summary>
///     One row of the «Позиции» table: the classifier code, its title and the editable description
///     the AI sees. A position carries no model categories; the description is either typed by the
///     user or written by «Заполнить с помощью ИИ».
/// </summary>
public sealed partial class PositionRowViewModel : ObservableObject
{
    /// <summary>Creates the row from a position.</summary>
    /// <param name="position">The position the row is built from.</param>
    public PositionRowViewModel(ClassifierPosition position)
    {
        if (position is null) throw new ArgumentNullException(nameof(position));

        Code = position.Code;
        Title = position.Title;
        _description = position.Description ?? string.Empty;
    }

    /// <summary>The dotted classifier code.</summary>
    public string Code { get; }

    /// <summary>The code's title from the source catalog; <see langword="null" /> when none.</summary>
    public string? Title { get; }

    /// <summary>The table caption: the code, plus the title when the source catalog had one.</summary>
    public string CodeText => string.IsNullOrWhiteSpace(Title) ? Code : $"{Code} — {Title}";

    /// <summary>The description passed to the AI. Editable; empty text is saved as no description.</summary>
    [ObservableProperty] private string _description;

    /// <summary>Converts the row back to the core position; an empty description becomes <see langword="null" />.</summary>
    public ClassifierPosition ToPosition()
    {
        return new ClassifierPosition(
            Code,
            string.IsNullOrWhiteSpace(Description) ? null : Description,
            Title);
    }
}
