using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.SectionParameter.Core.Definitions;

namespace BimContour.Revit.SectionParameter.Services;

/// <summary>
///     Reads the document catalogs the fill is configured from: the form elements, the parameter
///     names and the candidate element set. A form is an in-place <see cref="FamilyInstance" /> of
///     the «Формы» category — the entity Revit's in-place form editor builds. The API does not expose
///     the individual <c>Form</c> objects inside an in-place family, so the in-place family instance
///     is the unit: one user-assigned name per form.
/// </summary>
public sealed class FormCatalogService
{
    /// <summary>
    ///     The category the in-place form editor builds into — «Формы» in the Russian Revit UI (mass).
    /// </summary>
    public const BuiltInCategory FormCategory = BuiltInCategory.OST_Mass;

    /// <summary>
    ///     The built-in noise categories that are never section geometry: linked files, grids, levels
    ///     and imported objects (DWG/IFC). They are skipped always, without a user-facing setting.
    /// </summary>
    private static readonly BuiltInCategory[] DefaultExcludedBuiltInCategories =
    [
        BuiltInCategory.OST_RvtLinks,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_ImportObjectStyles
    ];

    /// <summary>
    ///     Lists the document's forms ordered by name, each with its stable unique key and the name
    ///     read from the document — the form's family name, or «Форма &lt;Id&gt;» when it is empty.
    /// </summary>
    public IReadOnlyList<FormIdentity> ListForms(Document document)
    {
        return ResolveForms(document)
            .Select(form => new FormIdentity(form.UniqueId, GetFormName(form)))
            .OrderBy(identity => identity.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    ///     The document's forms: in-place family instances of the «Формы» category.
    /// </summary>
    public IReadOnlyList<FamilyInstance> ResolveForms(Document document)
    {
        return document.CollectElements()
            .OfCategories(FormCategory)
            .OfClass<FamilyInstance>()
            .ToElements()
            .Cast<FamilyInstance>()
            .Where(IsForm)
            .ToList();
    }

    /// <summary>
    ///     Whether the element is a form: an in-place family instance of the «Формы» category. A
    ///     conceptual mass family loaded from a file is not a form — the plugin builds forms in place.
    /// </summary>
    public bool IsForm(Element element) =>
        element is FamilyInstance form
        && form.Category is not null
        && form.Category.Id.ToLong() == (long)FormCategory
        && form.Symbol?.Family?.IsInPlace == true;

    /// <summary>
    ///     The form's name, read from the document: the family name the user assigns in Revit's form
    ///     editor, with the instance name and «Форма &lt;Id&gt;» as fallbacks.
    /// </summary>
    public string GetFormName(FamilyInstance form)
    {
        var familyName = form.Symbol?.Family?.Name;
        if (familyName is { Length: > 0 } && !string.IsNullOrWhiteSpace(familyName)) return familyName;

        var name = form.Name;
        return string.IsNullOrWhiteSpace(name) ? $"Форма {form.Id.ToLong()}" : name;
    }

    /// <summary>
    ///     Resolves a form by its stored unique key; null when the element is gone or no longer a form.
    /// </summary>
    public FamilyInstance? ResolveFormInstance(Document document, string key)
    {
        var element = document.GetElement(key);
        return element is FamilyInstance form && IsForm(form) ? form : null;
    }

    /// <summary>
    ///     Lists the names of instance text/integer parameters available in the document: the
    ///     project/shared parameters bound to instances plus the instance parameters gathered from
    ///     model instances.
    /// </summary>
    public IReadOnlyList<string> ListParameterNames(Document document)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (definition, binding) in document.ParameterBindings.EnumerateEntries())
        {
            // The fill writes instance parameters only: a type-bound parameter would change every
            // instance of the type, so it never belongs in the list.
            if (binding is not InstanceBinding) continue;
            if (definition is null || string.IsNullOrWhiteSpace(definition.Name)) continue;
            if (!IsTextOrInteger(definition.GetDataType())) continue;

            names.Add(definition.Name);
        }

        foreach (var element in ResolveModelInstances(document))
        {
            foreach (var parameter in element.GetOrderedParameters())
            {
                if (parameter.Definition is null || string.IsNullOrWhiteSpace(parameter.Definition.Name)) continue;
                if (parameter.StorageType is not (StorageType.String or StorageType.Integer)) continue;

                names.Add(parameter.Definition.Name);
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    ///     The elements the fill runs over: every instance of the model categories, except the
    ///     built-in noise categories and the form elements themselves — a form inside another form
    ///     is geometry, not a candidate.
    /// </summary>
    public IReadOnlyList<Element> ResolveCandidates(Document document)
    {
        var noiseIds = DefaultExcludedCategoryIds(document);
        var candidates = new List<Element>();
        foreach (var element in ResolveModelInstances(document))
        {
            if (element.Category is not null && noiseIds.Contains(element.Category.Id)) continue;
            if (IsForm(element)) continue;

            candidates.Add(element);
        }

        return candidates;
    }

    /// <summary>
    ///     Counts the noise-category instances among all model instances; the fill reports the count
    ///     as «исключено».
    /// </summary>
    public int CountNoiseElements(Document document)
    {
        var noiseIds = DefaultExcludedCategoryIds(document);
        return ResolveModelInstances(document)
            .Count(element => element.Category is not null && noiseIds.Contains(element.Category.Id));
    }

    private static bool IsTextOrInteger(ForgeTypeId dataType) =>
        dataType == SpecTypeId.String.Text
        || dataType == SpecTypeId.String.MultilineText
        || dataType == SpecTypeId.Int.Integer;

    private static IReadOnlyList<Element> ResolveModelInstances(Document document)
    {
        var modelCategoryIds = document.Settings.Categories
            .EnumerateValues()
            .Where(category => category.CategoryType == CategoryType.Model)
            .Select(category => category.Id)
            .ToList();

        if (modelCategoryIds.Count == 0) return Array.Empty<Element>();

        return document.CollectElements()
            .WherePasses(new ElementMulticategoryFilter(modelCategoryIds))
            .Instances()
            .ToElements()
            .ToList();
    }

    private static HashSet<ElementId> DefaultExcludedCategoryIds(Document document)
    {
        return new HashSet<ElementId>(DefaultExcludedBuiltInCategories
            .Select(builtInCategory => builtInCategory.ToCategory(document))
            .Where(category => category is not null)
            .Select(category => category!.Id));
    }
}
