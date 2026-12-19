using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using Microsoft.Extensions.Logging;
using ObjectType = Autodesk.Revit.UI.Selection.ObjectType;

namespace BimContour.Revit.LinkedElementFinder.Services;

/// <summary>
///     Reverse operation of the search: the user points at an element of a linked model in the active
///     view and the plugin reports its Id inside that link.
/// </summary>
public sealed class LinkedElementPicker : ILinkedElementPicker
{
    private readonly ILogger<LinkedElementPicker> _logger;

    /// <summary>Creates the picker.</summary>
    public LinkedElementPicker(ILogger<LinkedElementPicker> logger)
    {
        _logger = logger;
    }

    /// <inheritdoc />
    public PickedLinkedElement? Pick(UIApplication uiApplication)
    {
        var uiDocument = uiApplication.ActiveUIDocument;
        if (uiDocument is null) return null;

        Reference? reference;
        try
        {
            reference = uiDocument.Selection.PickObject(ObjectType.LinkedElement, "Укажите элемент в связанной модели");
        }
        catch (Exception exception) when (IsCancellation(exception))
        {
            return null;
        }

        if (reference is null) return null;

        var hostDocument = uiDocument.Document;
        if (hostDocument.GetElement(reference.ElementId) is not RevitLinkInstance instance) return null;

        var typeId = instance.GetTypeId();
        if (typeId is null || typeId == ElementId.InvalidElementId) return null;

        var linkedElementId = reference.LinkedElementId;
        var linkDocument = instance.GetLinkDocument();
        if (linkDocument is null || linkedElementId is null) return null;

        Element? element = null;
        try
        {
            element = linkDocument.GetElement(linkedElementId);
        }
        catch (Exception exception)
        {
            _logger.LogDebug(exception, "LinkedElementFinder: элемент {ElementId} связи не прочитан.", linkedElementId.ToLong());
        }

        // Revit 2022/2023 carries ids as int32; a 64-bit id is read back as a negative long there.
        // Reporting it would put an invalid id into the search field, so the operation fails loudly.
        var elementId = linkedElementId.ToLong();
        if (elementId <= 0)
            throw new InvalidOperationException(
                "Эта версия Revit не поддерживает 64-битные Id элементов — указанный элемент имеет Id вне диапазона.");

        var sourceName = hostDocument.GetElement(typeId)?.Name ?? instance.Name;
        return new PickedLinkedElement(
            LinkedElementLocator.LinkSourceKey(typeId.ToLong()),
            sourceName,
            elementId,
            SafeName(element),
            SafeCategory(element));
    }

    private static bool IsCancellation(Exception exception) =>
        exception is Autodesk.Revit.Exceptions.OperationCanceledException
        || exception is OperationCanceledException;

    private static string? SafeName(Element? element)
    {
        try
        {
            return element?.Name;
        }
        catch
        {
            return null;
        }
    }

    private static string? SafeCategory(Element? element)
    {
        try
        {
            return element?.Category?.Name;
        }
        catch
        {
            return null;
        }
    }
}
