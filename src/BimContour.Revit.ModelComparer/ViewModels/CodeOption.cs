namespace BimContour.Revit.ModelComparer.ViewModels;

/// <summary>
///     One item of the «Код по классификатору» picker of the «Параметры» tab: a classification code
///     that both models carry on the matched pair, with its classifier description when the classifier table
///     knows the code, or the special item of the matched rooms, whose parameters the table keeps
///     without a code.
/// </summary>
public sealed class CodeOption
{
    private const string RoomsDisplayText = "Помещения (без кода)";

    /// <summary>Creates the picker item of one matched code.</summary>
    /// <param name="code">The classification code the pair carries in both models; empty for the room item.</param>
    /// <param name="description">The classifier description of the code; empty when the table has none.</param>
    /// <param name="isRoomCategory">
    ///     Whether the item stands for the matched rooms instead of a classification code; the room
    ///     item carries no code.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="code" /> is <see langword="null" />.</exception>
    public CodeOption(string code, string description, bool isRoomCategory = false)
    {
        Code = code ?? throw new ArgumentNullException(nameof(code));
        Description = description ?? string.Empty;
        IsRoomCategory = isRoomCategory;
    }

    /// <summary>The classification code; empty for the room item.</summary>
    public string Code { get; }

    /// <summary>The classifier description from the classifier table; empty when the table has none.</summary>
    public string Description { get; }

    /// <summary>Whether the item stands for the matched rooms instead of a classification code.</summary>
    public bool IsRoomCategory { get; }

    /// <summary>
    ///     «код — описание», the code alone when the table has no description for it, or the room
    ///     item text.
    /// </summary>
    public string DisplayText => IsRoomCategory
        ? RoomsDisplayText
        : Description.Length == 0
            ? Code
            : $"{Code} — {Description}";

    /// <summary>The item of the matched rooms; its parameters come from the table rows without a code.</summary>
    public static CodeOption ForRooms() => new(string.Empty, string.Empty, isRoomCategory: true);
}
