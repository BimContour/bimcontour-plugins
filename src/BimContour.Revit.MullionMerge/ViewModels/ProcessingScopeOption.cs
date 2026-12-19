using BimContour.Revit.MullionMerge.Core.Definitions;

namespace BimContour.Revit.MullionMerge.ViewModels;

/// <summary>A selectable processing scope shown on the «Запуск» tab.</summary>
public sealed record ProcessingScopeOption(
    MergeProcessingScope Scope,
    string DisplayName,
    string Description);
