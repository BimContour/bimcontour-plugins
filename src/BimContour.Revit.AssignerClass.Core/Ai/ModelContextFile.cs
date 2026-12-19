using System;

namespace BimContour.Revit.AssignerClass.Core.Ai;

/// <summary>
///     The model context file generated from the document's current parameterization: its text, the
///     name it is saved under and the counts the UI reports. The file goes to the shared
///     «Контексты моделей» folder and a copy is attached to the project context of the generating
///     document; both are regular context files — editable and deletable like any attached project
///     documentation.
/// </summary>
public sealed class ModelContextFile
{
    public ModelContextFile(
        string fileName,
        string content,
        int codeCount,
        int typeCount,
        int instanceCount,
        bool isComplete)
    {
        FileName = string.IsNullOrWhiteSpace(fileName) ? ModelContextOptions.DefaultFileName : fileName;
        Content = content ?? throw new ArgumentNullException(nameof(content));
        CodeCount = codeCount < 0 ? 0 : codeCount;
        TypeCount = typeCount < 0 ? 0 : typeCount;
        InstanceCount = instanceCount < 0 ? 0 : instanceCount;
        IsComplete = isComplete;
    }

    /// <summary>The name the file is saved under in the shared model context library and in the document's project context.</summary>
    public string FileName { get; }

    /// <summary>The markdown text of the file.</summary>
    public string Content { get; }

    /// <summary>How many codes the file documents.</summary>
    public int CodeCount { get; }

    /// <summary>How many element types the documented codes cover.</summary>
    public int TypeCount { get; }

    /// <summary>How many instances the documented types cover.</summary>
    public int InstanceCount { get; }

    /// <summary>
    ///     Whether the whole model fits the limits. <see langword="false" /> means the file documents
    ///     only part of the parameterization and says so.
    /// </summary>
    public bool IsComplete { get; }

    /// <summary>
    ///     The ready status-line text of a finished generation, for example
    ///     «кодов 12, типов 34, экземпляров 210».
    /// </summary>
    public string Summary
    {
        get
        {
            var text = $"кодов {CodeCount}, типов {TypeCount}, экземпляров {InstanceCount}";
            return IsComplete ? text : text + " (файл сокращён по лимиту)";
        }
    }
}
