using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Nice3point.Revit.Extensions;

namespace BimContour.Revit.SmartMarks.Services;

/// <summary>Loads the room tag types of the document for the settings combo box.</summary>
public sealed class RoomTagCatalog
{
    /// <summary>Returns every room tag type of the document, sorted by display name.</summary>
    public IReadOnlyList<Models.RoomTagTypeOption> Load(Document document)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));

        return document.CollectElements()
            .OfClass<RoomTagType>()
            .ToElements()
            .Cast<RoomTagType>()
            .Select(type => new Models.RoomTagTypeOption(type.Id, DisplayName(type)))
            .OrderBy(option => option.DisplayName, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    ///     The type to select when the stored name no longer exists: the first type, or null when the
    ///     document has no room tag types.
    /// </summary>
    public Models.RoomTagTypeOption? ResolveDefault(
        IReadOnlyList<Models.RoomTagTypeOption> options,
        string? preferredName)
    {
        if (options.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(preferredName))
        {
            var preferred = options.FirstOrDefault(option =>
                string.Equals(option.DisplayName, preferredName, StringComparison.Ordinal));
            if (preferred is not null) return preferred;
        }

        return options[0];
    }

    private static string DisplayName(RoomTagType type)
    {
        var family = type.FamilyName;
        return string.IsNullOrWhiteSpace(family) ? type.Name : $"{family}: {type.Name}";
    }
}
