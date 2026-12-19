using Autodesk.Revit.DB;

namespace BimContour.Revit.PanelToWall.Services;

/// <summary>A captured value of one writable parameter, copied to a newly created element.</summary>
internal sealed class ParamSnapshot
{
    public StorageType Type { get; init; }
    public string Text { get; init; } = string.Empty;
    public double Number { get; init; }
    public int Integer { get; init; }
    public ElementId? Element { get; init; }
}

/// <summary>
///     The parameter sets the plugin carries over: the project/shared fields of a wall-panel are
///     copied to the recreated glazing panel, the project fields of the removed insulation panel are
///     copied to the new walls.
/// </summary>
internal static class PanelToWallParameters
{
    /// <summary>Fields copied from the old wall-panel above the bottom row to its replacement.</summary>
    public static readonly string[] AboveWallPanel =
    {
        "ADSK_Номер корпуса", "ADSK_Номер секции", "KS_Номер корпуса", "KS_Описание", "KS_Номер этажа",
        "KS_Подземная часть (0 или 1)", "Стадия возведения", "RUS_MSSK_Element_Name", "RUS_MSSK_Element_Code",
        "RUS_MSSK_Material_Name", "RUS_MSSK_Material_Code", "IfcExportAs", "Отнести к категории"
    };

    /// <summary>Fields copied from the removed panel to each new wall (IfcExportAs is set separately).</summary>
    public static readonly string[] RemovedPanel =
    {
        "ADSK_Номер корпуса", "ADSK_Номер секции", "KS_Номер корпуса", "KS_Описание", "KS_Номер этажа",
        "KS_Подземная часть (0 или 1)", "Стадия возведения"
    };

    /// <summary>Reads the named parameters of <paramref name="source" />; missing or unreadable ones are skipped.</summary>
    public static Dictionary<string, ParamSnapshot> Capture(Element source, IReadOnlyList<string> names)
    {
        var result = new Dictionary<string, ParamSnapshot>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var parameter = source.LookupParameter(name);
            if (parameter is null) continue;

            try
            {
                switch (parameter.StorageType)
                {
                    case StorageType.String:
                        result[name] = new ParamSnapshot { Type = StorageType.String, Text = parameter.AsString() ?? string.Empty };
                        break;
                    case StorageType.Double:
                        result[name] = new ParamSnapshot { Type = StorageType.Double, Number = parameter.AsDouble() };
                        break;
                    case StorageType.Integer:
                        result[name] = new ParamSnapshot { Type = StorageType.Integer, Integer = parameter.AsInteger() };
                        break;
                    case StorageType.ElementId:
                        var elementId = parameter.AsElementId();
                        if (elementId is not null && elementId != ElementId.InvalidElementId)
                            result[name] = new ParamSnapshot { Type = StorageType.ElementId, Element = elementId };
                        break;
                }
            }
            catch (Exception)
            {
                // Нечитаемый параметр просто не переносится.
            }
        }

        return result;
    }

    /// <summary>Writes the captured values to <paramref name="target" /> where the parameter exists and is writable.</summary>
    public static void Apply(Element target, Dictionary<string, ParamSnapshot> values)
    {
        foreach (var pair in values)
        {
            var parameter = target.LookupParameter(pair.Key);
            if (parameter is null || parameter.IsReadOnly) continue;

            try
            {
                switch (pair.Value.Type)
                {
                    case StorageType.String:
                        parameter.Set(pair.Value.Text);
                        break;
                    case StorageType.Double:
                        parameter.Set(pair.Value.Number);
                        break;
                    case StorageType.Integer:
                        parameter.Set(pair.Value.Integer);
                        break;
                    case StorageType.ElementId:
                        if (pair.Value.Element is not null) parameter.Set(pair.Value.Element);
                        break;
                }
            }
            catch (Exception)
            {
                // Параметр мог стать несовместимым с новым типом элемента — перенос не критичен.
            }
        }
    }
}

/// <summary>The wall type the replacement walls get: reused when it already exists, otherwise created.</summary>
internal sealed class PanelToWallTypeSpec
{
    public required string TypeName { get; init; }
    public required string BaseTypeName { get; init; }
    public required string BaseTypeFallbackNames { get; init; }
    public required ElementId BaseTypeId { get; init; }
    public required double Thickness { get; init; }
    public required ElementId MaterialId { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public ElementId? ExistingTypeId { get; init; }
}

/// <summary>One bottom-row cell: the panel to remove, its geometry and the wall-panel above it.</summary>
internal sealed class PanelToWallColumnPlan
{
    public required Panel Panel { get; init; }
    public required long PanelId { get; init; }
    public required double Width { get; init; }
    public required double BaseZ { get; init; }
    public required double TopZ { get; init; }
    public required XYZ Center { get; init; }
    public required double AlongMin { get; init; }
    public required double AlongMax { get; init; }
    public required Wall AboveWall { get; init; }
    public required WallType AboveWallType { get; init; }
    public required double AboveTopZ { get; init; }
    public required Dictionary<string, ParamSnapshot> AboveWallParameters { get; init; }
    public required Dictionary<string, ParamSnapshot> PanelParameters { get; init; }
}

/// <summary>
///     The validated plan of one curtain wall. All geometry is in internal units (feet), the
///     tolerances are applied in millimetres inside the planner.
/// </summary>
internal sealed class PanelToWallPlan
{
    public required Wall Host { get; init; }
    public required Level Level { get; init; }
    public required double RowBaseZ { get; init; }
    public required double RowTopZ { get; init; }
    public required double Delta { get; init; }
    public required double Gap { get; init; }
    public required double HostTopZ { get; init; }
    public required double LevelElevation { get; init; }
    public required XYZ AxisOrigin { get; init; }
    public required XYZ AxisDirection { get; init; }
    public required XYZ ExteriorNormal { get; init; }
    public required IReadOnlyList<ElementId> ULineIds { get; init; }
    public required IReadOnlyList<double> ULineZ { get; init; }
    public required IReadOnlyList<PanelToWallColumnPlan> Columns { get; init; }
    public required PanelToWallTypeSpec WallType { get; init; }
    public required string TargetPanelTypeName { get; init; }
    public required WorksetId HostWorksetId { get; init; }
}
