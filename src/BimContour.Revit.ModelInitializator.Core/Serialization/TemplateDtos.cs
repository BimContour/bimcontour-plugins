using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Serialization;

/// <summary>
///     Wire representation of a schedule template. Mutable, anemic data — the boundary
///     between the JSON file and the immutable domain definitions.
/// </summary>
internal sealed class ScheduleTemplateDto
{
    public int SchemaVersion { get; set; } = 1;

    public string Type { get; set; } = "schedule";

    public string Name { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string ViewTemplate { get; set; } = string.Empty;

    public List<ScheduleFieldDto> Fields { get; set; } = new List<ScheduleFieldDto>();

    public List<ScheduleFilterDto> Filters { get; set; } = new List<ScheduleFilterDto>();

    public List<SortGroupDto> SortGroup { get; set; } = new List<SortGroupDto>();
}

/// <summary>
///     Wire representation of a view template.
/// </summary>
internal sealed class ViewTemplateDto
{
    public int SchemaVersion { get; set; } = 1;

    public string Type { get; set; } = "view";

    public string Name { get; set; } = string.Empty;

    public string ViewType { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Level { get; set; } = string.Empty;

    public string ViewTemplate { get; set; } = string.Empty;

    public int? Scale { get; set; }

    public string Discipline { get; set; } = string.Empty;

    public List<ViewFilterDto> Filters { get; set; } = new List<ViewFilterDto>();

    public List<CategoryVisibilityDto> CategoryVisibility { get; set; } = new List<CategoryVisibilityDto>();
}

internal sealed class ScheduleFieldDto
{
    public string Name { get; set; } = string.Empty;

    public string Parameter { get; set; } = string.Empty;
}

internal sealed class ScheduleFilterDto
{
    public string Field { get; set; } = string.Empty;

    public string Operator { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

internal sealed class SortGroupDto
{
    public string Field { get; set; } = string.Empty;

    public bool Ascending { get; set; }

    public bool Group { get; set; }
}

internal sealed class ViewFilterDto
{
    public string Name { get; set; } = string.Empty;
}

internal sealed class CategoryVisibilityDto
{
    public string Category { get; set; } = string.Empty;

    public bool Hidden { get; set; }
}
