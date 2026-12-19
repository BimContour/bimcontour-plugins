using System;
using System.Linq;
using Autodesk.Revit.DB;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Resolves portable template keys (category, view template, level names) into element ids
///     of the target document, and back to portable keys.
/// </summary>
public sealed class PortableKeyResolver
{
    /// <summary>
    ///     Resolves a built-in category key such as <c>OST_Rooms</c> into a category element id.
    /// </summary>
    public ElementId CategoryId(string categoryKey)
    {
        if (Enum.TryParse(categoryKey, true, out BuiltInCategory category))
            return category.ToElementId();

        throw new FormatException($"Unrecognized category: '{categoryKey}'");
    }

    /// <summary>
    ///     Resolves a category element id back into a built-in category key, or an empty string when it is not one.
    /// </summary>
    public string CategoryKey(ElementId categoryId)
    {
        if (categoryId == ElementId.InvalidElementId) return string.Empty;

        // BuiltInCategory is backed by Int64 from Revit 2024 on; Enum.IsDefined throws when the
        // value's type does not match the enum's underlying type. The older builds are Int32.
#if REVIT2024_OR_GREATER
        var value = categoryId.ToLong();
        return Enum.IsDefined(typeof(BuiltInCategory), value)
            ? ((BuiltInCategory) (object) value).ToString()
            : string.Empty;
#else
        var value = (int)categoryId.ToLong();
        return Enum.IsDefined(typeof(BuiltInCategory), value)
            ? ((BuiltInCategory)value).ToString()
            : string.Empty;
#endif
    }

    /// <summary>
    ///     Finds a view template by name. View templates are views with <see cref="View.IsTemplate" /> set.
    /// </summary>
    public ElementId ViewTemplateId(Document document, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return ElementId.InvalidElementId;

        var view = document.CollectElements()
            .OfClass<View>()
            .Cast<View>()
            .FirstOrDefault(candidate => candidate.IsTemplate && candidate.Name == name);

        return view?.Id ?? ElementId.InvalidElementId;
    }

    /// <summary>
    ///     Finds a level by name.
    /// </summary>
    public ElementId LevelId(Document document, string name)
    {
        return FirstId(document, typeof(Level), name);
    }

    private static ElementId FirstId(Document document, Type type, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return ElementId.InvalidElementId;

        var element = document.CollectElements()
            .OfClasses(type)
            .ToElements()
            .FirstOrDefault(candidate => candidate.Name == name);

        return element?.Id ?? ElementId.InvalidElementId;
    }
}
