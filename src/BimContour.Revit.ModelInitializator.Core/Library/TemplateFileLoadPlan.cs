using System;
using System.Collections.Generic;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     A resolved decision for one template file element: the element itself, the name its copy will
///     bear, and whether existing same-name elements are overwritten.
/// </summary>
public sealed class TemplateFileElementDecision
{
    public TemplateFileElementDecision(TemplateFileElement element, string name, bool overwrite)
    {
        Element = element;
        Name = name;
        Overwrite = overwrite;
    }

    public TemplateFileElement Element { get; }

    public string Name { get; }

    public bool Overwrite { get; }
}

/// <summary>
///     Aligns the resolved decisions to a template file's elements. Decisions are consumed in the
///     order they were made, so elements sharing a name — duplicate names inside a template file —
///     each take their own decision.
/// </summary>
public sealed class TemplateFileLoadPlan
{
    private readonly Dictionary<string, Queue<TemplateFileElementDecision>> _decisions;

    public TemplateFileLoadPlan(IReadOnlyList<TemplateFileElementDecision> decisions)
    {
        _decisions = new Dictionary<string, Queue<TemplateFileElementDecision>>(StringComparer.OrdinalIgnoreCase);
        foreach (var decision in decisions)
        {
            var key = Key(decision.Element.Kind, decision.Element.Name);
            if (!_decisions.TryGetValue(key, out var queue))
                _decisions[key] = queue = new Queue<TemplateFileElementDecision>();

            queue.Enqueue(decision);
        }
    }

    /// <summary>
    ///     The decisions that overwrite existing same-name elements.
    /// </summary>
    public IEnumerable<TemplateFileElementDecision> Overwrites
    {
        get
        {
            foreach (var queue in _decisions.Values)
                foreach (var decision in queue)
                    if (decision.Overwrite)
                        yield return decision;
        }
    }

    /// <summary>
    ///     Returns and consumes the next decision for the element with the given source name and
    ///     kind, or <see langword="null" /> when no decision was made for it.
    /// </summary>
    public TemplateFileElementDecision? Take(string name, TemplateFileElementKind kind)
    {
        var key = Key(kind, name);
        if (!_decisions.TryGetValue(key, out var queue)) return null;

        var decision = queue.Dequeue();
        if (queue.Count == 0) _decisions.Remove(key);
        return decision;
    }

    private static string Key(TemplateFileElementKind kind, string name)
        => (int)kind + "|" + name.ToLowerInvariant();
}
