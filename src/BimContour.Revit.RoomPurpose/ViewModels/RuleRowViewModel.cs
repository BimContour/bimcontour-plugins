using BimContour.Revit.RoomPurpose.Core.Rules;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BimContour.Revit.RoomPurpose.ViewModels;

/// <summary>
///     One editable row of the rules table: the condition number, the source, the parameter to read,
///     the expected value, the result value, the marker text, the rooms match mode and the
///     base-result filter. The row order is the evaluation order — the first matching base rule wins,
///     then the first matching refinement of its result; <see cref="Number" /> is the row's place in
///     it, kept current by the owning tab. A hatch rule reads no parameter; the marker is used by the
///     element name rule (the name texts), the room name source (the room name texts) and the room pair
///     source (the text of the other room's value); the match mode by the room sources, the base-result
///     filter by refinements.
/// </summary>
public sealed partial class RuleRowViewModel : ObservableObject
{
    public RuleRowViewModel(
        RuleSource source,
        string parameterName,
        string expectedValue,
        string resultValue,
        string nameMarker,
        RoomsMatchMode matchMode,
        string baseResultFilter)
    {
        _source = source;
        _parameterName = parameterName;
        _expectedValue = expectedValue;
        _resultValue = resultValue;
        _nameMarker = nameMarker;
        _matchMode = matchMode;
        _baseResultFilter = baseResultFilter;
    }

    /// <summary>The row's 1-based position in the evaluation order, shown in the «№» column.</summary>
    [ObservableProperty] private int _number;

    [ObservableProperty] private RuleSource _source;

    [ObservableProperty] private string _parameterName;

    [ObservableProperty] private string _expectedValue;

    [ObservableProperty] private string _resultValue;

    [ObservableProperty] private string _nameMarker;

    [ObservableProperty] private RoomsMatchMode _matchMode;

    [ObservableProperty] private string _baseResultFilter;

    /// <summary>Whether the row reads a parameter: hatch and element name rules decide by the element itself.</summary>
    public bool IsParameterEditable => Source is not (RuleSource.Hatch or RuleSource.ElementName);

    /// <summary>Whether the row reads a marker text: the room names, the element names or the other room's value.</summary>
    public bool IsNameMarkerEditable => Source is RuleSource.RoomsNamed or RuleSource.ElementName or RuleSource.RoomsPair;

    /// <summary>Whether the row decides by a match mode: only the room sources do.</summary>
    public bool IsMatchModeEditable => Source is RuleSource.Rooms or RuleSource.RoomsNamed;

    partial void OnSourceChanged(RuleSource value)
    {
        OnPropertyChanged(nameof(IsParameterEditable));
        OnPropertyChanged(nameof(IsNameMarkerEditable));
        OnPropertyChanged(nameof(IsMatchModeEditable));

        // The source presets its own condition: the room name rule takes both rooms, a room rule any
        // room. The user can change the mode afterwards.
        MatchMode = PurposeRule.DefaultMatchModeFor(value);
    }
}
