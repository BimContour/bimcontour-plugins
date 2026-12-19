using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ElementArea.Localization;
using BimContour.Revit.ElementArea.Models;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.ElementArea.Services;

/// <summary>
///     The parameter half of the service: binds the area parameter to the categories of the counted
///     elements as an instance project parameter, creating the binding when it is missing.
/// </summary>
/// <remarks>
///     Revit creates a project parameter only from a shared parameter definition. The module therefore
///     gives the application an empty shared parameter file of its own for the duration of one
///     definition creation and binds the created definition to the document categories, so the
///     document's own shared parameter file (ФОП) is never opened for writing. The definition is stored
///     in the parameter binding, so the parameter keeps working without the temporary file. This is the
///     same pattern the ElementVolume module uses for the volume parameter.
/// </remarks>
public sealed partial class CladdingAreaService
{
    /// <summary>The name of the transaction that binds a created project parameter to the categories.</summary>
    public const string BindingTransactionName = "ElementArea: привязка параметра";

    /// <summary>
    ///     Ensures the area parameter is bound to the categories of the counted elements as an instance
    ///     project parameter. An existing binding is validated and extended with the missing categories;
    ///     a missing binding is created through the temporary definition file. The binding is its own
    ///     transaction, so the write run does not leave a half-created parameter behind.
    /// </summary>
    /// <param name="document">The document to modify.</param>
    /// <param name="settings">The run settings.</param>
    /// <param name="categories">The categories of the counted elements.</param>
    /// <param name="issue">The run-level problem, or <see cref="AreaWriteIssue.None" />.</param>
    /// <param name="detail">The API detail of the failure, or <see langword="null" />.</param>
    private bool EnsureProjectParameter(
        Document document,
        AreaSettings settings,
        IReadOnlyList<Category> categories,
        out AreaWriteIssue issue,
        out string? detail)
    {
        if (document is null) throw new ArgumentNullException(nameof(document));
        if (settings is null) throw new ArgumentNullException(nameof(settings));
        if (categories is null) throw new ArgumentNullException(nameof(categories));

        issue = AreaWriteIssue.None;
        detail = null;

        var name = settings.EffectiveParameterName;
        if (name.Length == 0)
        {
            issue = AreaWriteIssue.EmptyParameterName;
            detail = ElementAreaText.EmptyParameterNameText;
            return false;
        }

        try
        {
            var bindableCategories = categories.Where(category => category.AllowsBoundParameters).ToList();
            var bound = FindBoundDefinition(document, name);
            if (bound is not null)
                return EnsureExistingBinding(document, bound.Value.Definition, bound.Value.Binding, bindableCategories, out issue, out detail);

            return CreateProjectParameter(document, name, bindableCategories, out issue, out detail);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось подготовить параметр проекта «{Name}».", name);
            issue = AreaWriteIssue.ProjectParameterCreationFailed;
            detail = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Validates the binding the document already holds and adds the counted categories that the
    ///     binding misses. A binding that already covers the categories is left alone — the parameter is
    ///     usable without a transaction.
    /// </summary>
    private bool EnsureExistingBinding(
        Document document,
        Definition definition,
        Binding binding,
        IReadOnlyList<Category> categories,
        out AreaWriteIssue issue,
        out string? detail)
    {
        issue = AreaWriteIssue.None;
        detail = null;

        if (!IsAreaDefinition(definition))
        {
            issue = AreaWriteIssue.ProjectParameterWrongType;
            return false;
        }

        if (binding is TypeBinding)
        {
            issue = AreaWriteIssue.TypeParameterBinding;
            return false;
        }

        if (binding is not InstanceBinding instanceBinding)
        {
            issue = AreaWriteIssue.ProjectParameterBindingFailed;
            return false;
        }

        var extended = BuildCategorySet(document.Application, categories, instanceBinding.Categories);
        if (extended.Size == instanceBinding.Categories.Size) return true;

        try
        {
            using var transaction = new Transaction(document, BindingTransactionName);
            transaction.Start();

            var newBinding = document.Application.Create.NewInstanceBinding(extended);
            var updated = document.ParameterBindings.ReInsert(definition, newBinding, GroupTypeId.Geometry)
                          || document.ParameterBindings.Insert(definition, newBinding, GroupTypeId.Geometry);
            if (!updated)
            {
                Rollback(transaction);
                issue = AreaWriteIssue.ProjectParameterBindingFailed;
                return false;
            }

            transaction.Commit();
            if (transaction.GetStatus() != TransactionStatus.Committed)
            {
                issue = AreaWriteIssue.ProjectParameterBindingFailed;
                return false;
            }

            _logger.LogInformation(
                "ElementArea: привязка параметра «{Name}» дополнена категориями (экземпляр, {Count}).",
                definition.Name,
                categories.Count);
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось дополнить привязку параметра «{Name}».", definition.Name);
            issue = AreaWriteIssue.ProjectParameterBindingFailed;
            detail = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     Creates the project parameter: the module-owned empty definition file becomes the
    ///     application's shared parameter file for the duration of the creation, Revit writes the area
    ///     definition into it, the definition is bound to the categories in its own transaction, the
    ///     previous definition file is restored and the temporary file is deleted.
    /// </summary>
    private bool CreateProjectParameter(
        Document document,
        string name,
        IReadOnlyList<Category> categories,
        out AreaWriteIssue issue,
        out string? detail)
    {
        issue = AreaWriteIssue.None;
        detail = null;

        if (categories.Count == 0)
        {
            issue = AreaWriteIssue.ProjectParameterBindingFailed;
            detail = ElementAreaText.IssueNoBindableCategoriesDetailText;
            return false;
        }

        string path;
        try
        {
            path = _projectParameterFile.CreateTemporaryFile();
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось создать временный файл определений для «{Name}».", name);
            issue = AreaWriteIssue.ProjectParameterCreationFailed;
            detail = exception.Message;
            return false;
        }

        var application = document.Application;
        var previousFile = ReadSharedParametersFilename(application);
        try
        {
            application.SharedParametersFilename = path;
            var file = application.OpenSharedParameterFile();
            if (file is null)
            {
                issue = AreaWriteIssue.ProjectParameterCreationFailed;
                detail = ElementAreaText.IssueDefinitionFileNotOpenedDetailText;
                return false;
            }

            // Временный файл пуст: группа и определение создаются с нуля; GUID выдаёт Revit.
            var group = file.Groups.Create(ProjectParameterFileService.DefinitionGroup);
            var options = new ExternalDefinitionCreationOptions(name, SpecTypeId.Area);
            var definition = group.Definitions.Create(options);
            if (definition is null)
            {
                issue = AreaWriteIssue.ProjectParameterCreationFailed;
                detail = ElementAreaText.IssueDefinitionNotCreatedDetailText;
                return false;
            }

            if (!IsAreaDefinition(definition))
            {
                issue = AreaWriteIssue.ProjectParameterWrongType;
                return false;
            }

            return InsertBinding(document, application, definition, categories, out issue, out detail);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось создать параметр проекта «{Name}».", name);
            issue = AreaWriteIssue.ProjectParameterCreationFailed;
            detail = exception.Message;
            return false;
        }
        finally
        {
            RestoreSharedParametersFilename(application, previousFile);
            _projectParameterFile.TryDelete(path);
        }
    }

    /// <summary>
    ///     Inserts the instance binding of the definition to the categories in its own transaction.
    ///     Must run while the module-owned definition file is the application's shared parameter file.
    /// </summary>
    private bool InsertBinding(
        Document document,
        Application application,
        Definition definition,
        IReadOnlyList<Category> categories,
        out AreaWriteIssue issue,
        out string? detail)
    {
        issue = AreaWriteIssue.None;
        detail = null;

        try
        {
            using var transaction = new Transaction(document, BindingTransactionName);
            transaction.Start();

            var categorySet = application.Create.NewCategorySet();
            foreach (var category in categories) categorySet.Insert(category);

            var binding = application.Create.NewInstanceBinding(categorySet);
            if (!document.ParameterBindings.Insert(definition, binding, GroupTypeId.Geometry))
            {
                Rollback(transaction);
                issue = AreaWriteIssue.ProjectParameterBindingFailed;
                return false;
            }

            transaction.Commit();
            if (transaction.GetStatus() != TransactionStatus.Committed)
            {
                issue = AreaWriteIssue.ProjectParameterBindingFailed;
                return false;
            }

            _logger.LogInformation(
                "ElementArea: параметр «{Name}» создан как параметр проекта и привязан к категориям (экземпляр, {Count}).",
                definition.Name,
                categories.Count);
            return true;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "ElementArea: не удалось привязать параметр «{Name}» к категориям.", definition.Name);
            issue = AreaWriteIssue.ProjectParameterBindingFailed;
            detail = exception.Message;
            return false;
        }
    }

    /// <summary>
    ///     The union of the existing binding categories and the counted ones, limited to categories that
    ///     allow bound parameters.
    /// </summary>
    private static CategorySet BuildCategorySet(
        Application application,
        IReadOnlyList<Category> categories,
        CategorySet existing)
    {
        var set = application.Create.NewCategorySet();
        var ids = new HashSet<ElementId>();

        foreach (Category category in existing)
        {
            if (ids.Add(category.Id)) set.Insert(category);
        }

        foreach (var category in categories)
        {
            if (!category.AllowsBoundParameters) continue;
            if (ids.Add(category.Id)) set.Insert(category);
        }

        return set;
    }

    /// <summary>
    ///     The definition bound in the document under the given name — the key and the binding of the
    ///     first matching entry. The name is the document-level identity the plugin works with. A
    ///     document without parameter bindings (a family document) yields <see langword="null" />.
    /// </summary>
    private static (Definition Definition, Binding Binding)? FindBoundDefinition(Document document, string name)
    {
        try
        {
            foreach (var (definition, binding) in document.ParameterBindings.EnumerateEntries())
            {
                if (definition is null || binding is null) continue;
                if (!string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)) continue;

                return (definition, binding);
            }
        }
        catch (Exception)
        {
            // В семейном документе ParameterBindings нет; запуск считает, что привязанного параметра нет.
        }

        return null;
    }

    /// <summary>Whether the definition describes an area (<see cref="SpecTypeId.Area" />).</summary>
    private static bool IsAreaDefinition(Definition definition)
    {
        try
        {
            return definition.GetDataType().Equals(SpecTypeId.Area);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The application-level shared parameter file path, or <see langword="null" /> when it is not readable.</summary>
    private static string? ReadSharedParametersFilename(Application application)
    {
        try
        {
            return application.SharedParametersFilename;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    ///     Restores the application-level shared parameter file path the run replaced with the module
    ///     file. A failure here is logged: it must not turn a successful binding into a failed run.
    /// </summary>
    private void RestoreSharedParametersFilename(Application application, string? previousFile)
    {
        try
        {
            application.SharedParametersFilename = previousFile ?? string.Empty;
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "ElementArea: не удалось вернуть прежний файл общих параметров приложения.");
        }
    }
}
