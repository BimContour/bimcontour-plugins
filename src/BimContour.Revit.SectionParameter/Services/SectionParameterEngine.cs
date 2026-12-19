using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;
using BimContour.Revit.Ui.Progress;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Computes and applies the section fill: lists the document's forms and parameter names and,
///     for every included form, writes the form's name into the target parameter on each element
///     inside its solids — the lower form's name when several forms claim an element — then persists
///     the settings, all inside a single transaction.
/// </summary>
public sealed class SectionParameterEngine
{
    private readonly FormCatalogService _catalog = new();
    private readonly SectionFillApplier _applier;

    public SectionParameterEngine(ILogger<SectionParameterEngine> logger)
    {
        _applier = new SectionFillApplier(logger, _catalog);
    }

    /// <summary>
    ///     Lists the document's form elements, each with its stable unique key and default name.
    /// </summary>
    public IReadOnlyList<FormIdentity> ListForms(Document document) => _catalog.ListForms(document);

    /// <summary>
    ///     Lists the names of instance text/integer parameters available in the document.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document) => _catalog.ListParameterNames(document);

    /// <summary>
    ///     Applies the settings: writes each included form's name into the target parameter on the
    ///     elements inside the form — the lower form's name when several forms claim an element — and
    ///     saves the settings into the document, all in one transaction.
    /// </summary>
    public SectionFillSummary Apply(Document document, SectionParameterSettings settings, Action<ProgressReport>? progress = null) =>
        _applier.Apply(document, settings, progress);
}
