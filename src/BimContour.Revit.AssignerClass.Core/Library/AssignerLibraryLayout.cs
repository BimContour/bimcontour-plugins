namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>The on-disk layout of the assigner library.</summary>
public static class AssignerLibraryLayout
{
    /// <summary>The sub-directory holding classifier code library files.</summary>
    public const string CodesDirectory = "Коды";

    /// <summary>The sub-directory holding classifier position sets.</summary>
    public const string PositionsDirectory = "Контексты позиций";

    /// <summary>The sub-directory holding per-document project contexts.</summary>
    public const string ProjectsDirectory = "Проекты";

    /// <summary>
    ///     The sub-directory holding the model context files generated from the documents. Unlike the
    ///     per-document contexts under <see cref="ProjectsDirectory" />, it is shared by every document:
    ///     the rules generated in one model are attached to the others from here.
    /// </summary>
    public const string ModelContextsDirectory = "Контексты моделей";

    /// <summary>
    ///     The sub-directory holding the Revit classification files — the <c>.txt</c> a project loads
    ///     as its «Код по классификатору» list. One file per code set, named after the set.
    /// </summary>
    public const string ClassifiersDirectory = "Классификаторы";
}
