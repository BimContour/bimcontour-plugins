using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.Ui.Services;

namespace BimContour.Revit.CodeSchedules.Services;

/// <summary>
///     Finds an open document by <see cref="DocumentIdentity" /> key. A specification belongs to the
///     document it was created in, so its tab must read that document even when another document is
///     active.
/// </summary>
public static class DocumentLookup
{
    /// <summary>
    ///     The active document when its key matches, otherwise the first open document with the key;
    ///     <see langword="null" /> when the document is closed.
    /// </summary>
    public static Document? Find(UIApplication? uiApplication, string? documentKey)
    {
        if (uiApplication is null || string.IsNullOrWhiteSpace(documentKey)) return null;

        try
        {
            var active = uiApplication.ActiveUIDocument?.Document;
            if (string.Equals(DocumentIdentity.Key(active), documentKey, StringComparison.Ordinal))
                return active;

            foreach (Document document in uiApplication.Application.Documents)
            {
                if (string.Equals(DocumentIdentity.Key(document), documentKey, StringComparison.Ordinal))
                    return document;
            }
        }
        catch (Exception)
        {
            // A document can be closed between the enumeration and the key read; the caller reports
            // that the document is not open.
        }

        return null;
    }
}
