using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using BimContour.Revit.ModelInitializator.Core.Library;
using Microsoft.Extensions.Logging;
using CoreDefs = BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Services;

/// <summary>
///     Reads, loads and removes shared parameters in a document against a shared parameter file (ФОП).
/// </summary>
public sealed class SharedParameterService
{
    private readonly ILogger<SharedParameterService> _logger;
    private readonly ProjectIssueDetector _issueDetector = new();

    public SharedParameterService(ILogger<SharedParameterService> logger)
    {
        _logger = logger;
    }

    /// <summary>
    ///     Collects the names, data types and binding kinds of the parameters bound in the document.
    /// </summary>
    public IReadOnlyDictionary<string, ExistingSharedParameter> GetExisting(Document document)
    {
        var result = new Dictionary<string, ExistingSharedParameter>(StringComparer.OrdinalIgnoreCase);
        foreach (var (definition, binding) in document.ParameterBindings.EnumerateEntries())
        {
            var forgeTypeId = definition.GetDataType();
            var bindingKind = binding is TypeBinding ? "Тип" : "Экземпляр";
            result[definition.Name] = new ExistingSharedParameter(
                forgeTypeId.TypeId,
                forgeTypeId.ToSpecLabel(),
                bindingKind);
        }

        return result;
    }

    /// <summary>
    ///     Returns the names bound more than once in the document — for example, a shared parameter and a
    ///     project parameter that share the same name. Names compare case-insensitively.
    /// </summary>
    public ISet<string> GetDuplicateNames(Document document)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in document.ParameterBindings.EnumerateKeys())
        {
            var name = definition.Name;
            counts[name] = counts.TryGetValue(name, out var count) ? count + 1 : 1;
        }

        var duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in counts)
        {
            if (pair.Value > 1)
                duplicates.Add(pair.Key);
        }

        return duplicates;
    }

    /// <summary>
    ///     Finds how the shared parameters present in the document diverge from their ФОП definitions.
    ///     The document side is collected here; the comparison itself lives in
    ///     <see cref="ProjectIssueDetector" />.
    /// </summary>
    public IReadOnlyDictionary<Guid, ProjectParameterIssue> GetProjectIssues(
        Document document,
        IReadOnlyList<CoreDefs.SharedParameterDefinition> definitions)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));

        var projectNamesByGuid = new Dictionary<Guid, string>();
        foreach (var element in document.CollectElements().OfClass<SharedParameterElement>().Cast<SharedParameterElement>())
            projectNamesByGuid[element.GuidValue] = element.Name;

        return _issueDetector.Detect(definitions, projectNamesByGuid);
    }

    /// <summary>
    ///     Maps each ФОП parameter GUID to its data type key (<c>ForgeTypeId.TypeId</c>), so types compare
    ///     exactly against the document without a hand-maintained type table.
    /// </summary>
    public IReadOnlyDictionary<Guid, string> GetDefinitionDataTypes(Document document, string sharedParameterFilePath)
    {
        var application = document.Application;
        var previous = application.SharedParametersFilename;
        try
        {
            _logger.LogInformation("Устанавливаю SharedParametersFilename = {Path}", sharedParameterFilePath);
            application.SharedParametersFilename = sharedParameterFilePath;
            _logger.LogInformation("Открываю файл ФОП {Path}", sharedParameterFilePath);
            var file = application.OpenSharedParameterFile();
            _logger.LogInformation("Файл ФОП открыт (null={IsNull})", file is null);
            if (file is null)
            {
                _logger.LogWarning("OpenSharedParameterFile вернул null для {Path}", sharedParameterFilePath);
                return new Dictionary<Guid, string>();
            }

            var result = new Dictionary<Guid, string>();
            foreach (DefinitionGroup group in file.Groups)
            {
                foreach (Definition item in group.Definitions)
                {
                    if (item is ExternalDefinition definition)
                        result[definition.GUID] = definition.GetDataType().TypeId;
                }
            }

            return result;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Не удалось прочитать типы из ФОП {Path}", sharedParameterFilePath);
            throw;
        }
        finally
        {
            if (!string.IsNullOrEmpty(previous))
                application.SharedParametersFilename = previous;
        }
    }

    /// <summary>
    ///     Adds the shared parameter to the document and binds it to every category that allows bound parameters.
    /// </summary>
    public void Load(Document document, string sharedParameterFilePath, CoreDefs.SharedParameterDefinition parameter, CoreDefs.ParameterTargetGroup group)
    {
        _logger.LogInformation("Загрузка параметра «{Name}» ({Guid}) в группу {Group} из ФОП {Path}", parameter.Name, parameter.Guid, group, sharedParameterFilePath);
        var application = document.Application;
        var previous = application.SharedParametersFilename;
        try
        {
            application.SharedParametersFilename = sharedParameterFilePath;
            var definition = FindDefinition(application.OpenSharedParameterFile(), parameter.Guid)
                ?? throw new InvalidOperationException($"Параметр «{parameter.Name}» не найден в файле ФОП.");

            using var transaction = new Transaction(document, "ModelInitializator: Load shared parameter");
            transaction.Start();
            document.ParameterBindings.Insert(definition, NewInstanceBinding(document, application), ToGroupTypeId(group));
            transaction.Commit();
        }
        finally
        {
            if (!string.IsNullOrEmpty(previous))
                application.SharedParametersFilename = previous;
        }
    }

    private static ForgeTypeId ToGroupTypeId(CoreDefs.ParameterTargetGroup group) => group switch
    {
        CoreDefs.ParameterTargetGroup.IdentityData => GroupTypeId.IdentityData,
        CoreDefs.ParameterTargetGroup.Geometry => GroupTypeId.Geometry,
        CoreDefs.ParameterTargetGroup.Text => GroupTypeId.Text,
        CoreDefs.ParameterTargetGroup.Construction => GroupTypeId.Construction,
        CoreDefs.ParameterTargetGroup.Graphics => GroupTypeId.Graphics,
        CoreDefs.ParameterTargetGroup.Materials => GroupTypeId.Materials,
        CoreDefs.ParameterTargetGroup.Data => GroupTypeId.Data,
        CoreDefs.ParameterTargetGroup.Other => new ForgeTypeId(string.Empty),
        _ => new ForgeTypeId(string.Empty)
    };

    /// <summary>
    ///     Removes the shared parameter from the document. The ФОП file is left untouched. Returns
    ///     <see langword="false" /> when the document holds no shared parameter with the ФОП GUID.
    /// </summary>
    public bool Delete(Document document, CoreDefs.SharedParameterDefinition parameter)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (parameter is null) throw new ArgumentNullException(nameof(parameter));

        _logger.LogInformation("Удаление параметра «{Name}» ({Guid}) из документа", parameter.Name, parameter.Guid);
        var shared = FindSharedParameterElement(document, parameter.Guid);
        if (shared is null) return false;

        using var transaction = new Transaction(document, "ModelInitializator: Remove shared parameter");
        transaction.Start();

        // The document may hold the parameter under a damaged or renamed name; its binding is
        // keyed by the actual name, not by the ФОП name.
        RemoveBinding(document, shared.Name);

        if (shared.Id.ToElement(document) is not null)
            document.Delete(shared.Id);

        transaction.Commit();
        return true;
    }

    private static InstanceBinding NewInstanceBinding(Document document, Autodesk.Revit.ApplicationServices.Application application)
    {
        var categories = application.Create.NewCategorySet();
        foreach (var category in document.Settings.Categories.EnumerateValues())
        {
            if (category.AllowsBoundParameters)
                categories.Insert(category);
        }

        return application.Create.NewInstanceBinding(categories);
    }

    private static void RemoveBinding(Document document, string name)
    {
        Definition? key = null;
        foreach (var definition in document.ParameterBindings.EnumerateKeys())
        {
            if (string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                key = definition;
                break;
            }
        }

        if (key is not null)
            document.ParameterBindings.Remove(key);
    }

    private static ExternalDefinition? FindDefinition(DefinitionFile file, Guid guid)
    {
        foreach (DefinitionGroup group in file.Groups)
        {
            foreach (Definition item in group.Definitions)
            {
                if (item is ExternalDefinition definition && definition.GUID == guid)
                    return definition;
            }
        }

        return null;
    }

    private static SharedParameterElement? FindSharedParameterElement(Document document, Guid guid)
    {
        return document.CollectElements()
            .OfClass<SharedParameterElement>()
            .Cast<SharedParameterElement>()
            .FirstOrDefault(element => element.GuidValue == guid);
    }
}

/// <summary>
///     A parameter bound in the document: its data type key, a display label and its instance/type binding kind.
/// </summary>
public sealed class ExistingSharedParameter
{
    public ExistingSharedParameter(string typeId, string label, string bindingKind)
    {
        TypeId = typeId;
        Label = label;
        BindingKind = bindingKind;
    }

    public string TypeId { get; }

    public string Label { get; }

    public string BindingKind { get; }
}
