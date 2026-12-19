using System;

namespace BimContour.Revit.CodeSchedules.Core.SemanticModel;

/// <summary>How a report position is matched to Revit elements.</summary>
public enum ClassificationMethod
{
    /// <summary>The position is not recognized; it cannot be matched.</summary>
    Unknown,

    /// <summary>
    ///     By the classifier description parameter: the element's type parameter
    ///     «Описание по классификатору» (or the configured equivalent) equals one of the values.
    /// </summary>
    ClassifierDescription,

    /// <summary>By a set of element properties (parameters, name, category).</summary>
    Properties,

    /// <summary>By the element's Revit category plus category parameters (rooms).</summary>
    Category
}

/// <summary>Maps the report model's method names onto <see cref="ClassificationMethod" />.</summary>
public static class ClassificationMethods
{
    /// <summary>Parses a method name; an unknown name becomes <see cref="ClassificationMethod.Unknown" />.</summary>
    public static ClassificationMethod Parse(string? value)
    {
        var name = (value ?? string.Empty).Trim();
        return name.ToLowerInvariant() switch
        {
            "classifierdescription" => ClassificationMethod.ClassifierDescription,
            "properties" => ClassificationMethod.Properties,
            "category" => ClassificationMethod.Category,
            _ => ClassificationMethod.Unknown
        };
    }

    /// <summary>The Russian text of the method for the model view.</summary>
    public static string DisplayText(ClassificationMethod value) => value switch
    {
        ClassificationMethod.ClassifierDescription => "описание по классификатору",
        ClassificationMethod.Properties => "свойства элемента",
        ClassificationMethod.Category => "категория и параметры",
        _ => "неизвестно"
    };
}
