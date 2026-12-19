using System;
using System.Collections.Generic;
using System.Text;
using BimContour.Revit.ModelInitializator.Core.Definitions;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     Serializes shared parameter definitions back into the tab-separated text format Revit expects
///     for a shared parameter file (ФОП). The output is the reverse of <see cref="SharedParameterFileReader"/>.
/// </summary>
public sealed class SharedParameterFileWriter
{
    /// <summary>
    ///     The group every newly created parameter is placed into.
    /// </summary>
    public const string DefaultGroup = "Прочее";

    /// <summary>
    ///     Writes the full shared parameter file text for the given definitions. Distinct groups are
    ///     discovered from the definitions (empty groups fall back to <see cref="DefaultGroup"/>) and
    ///     numbered in first-seen order.
    /// </summary>
    public string Write(IReadOnlyList<SharedParameterDefinition> definitions)
    {
        if (definitions is null) throw new ArgumentNullException(nameof(definitions));

        var groups = new List<string>();
        foreach (var definition in definitions)
        {
            var group = GroupOf(definition);
            if (!groups.Contains(group)) groups.Add(group);
        }

        var builder = new StringBuilder();
        builder.AppendLine("# This is a Revit shared parameter file.");
        builder.AppendLine("# Do not edit manually.");
        builder.AppendLine("*META\tVERSION\tMINVERSION");
        builder.AppendLine("META\t2\t1");
        builder.AppendLine("*GROUP\tID\tNAME");
        for (var i = 0; i < groups.Count; i++)
            builder.Append("GROUP\t").Append(i + 1).Append('\t').AppendLine(groups[i]);

        builder.AppendLine("*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE");
        foreach (var definition in definitions)
        {
            var group = GroupOf(definition);
            builder.Append("PARAM\t")
                .Append(definition.Guid.ToString("D")).Append('\t')
                .Append(definition.Name).Append('\t')
                .Append(definition.DataType).Append('\t')
                .Append(definition.DataCategory).Append('\t')
                .Append(groups.IndexOf(group) + 1).Append('\t')
                .Append(definition.Visible ? "1" : "0").Append('\t')
                .Append(definition.Description).Append('\t')
                .Append(definition.UserModifiable ? "1" : "0")
                .AppendLine();
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Writes a minimal empty shared parameter file that already declares the default group, so
    ///     Revit can open it without choking on a degenerate file.
    /// </summary>
    public string WriteEmpty()
    {
        var builder = new StringBuilder();
        builder.AppendLine("# This is a Revit shared parameter file.");
        builder.AppendLine("# Do not edit manually.");
        builder.AppendLine("*META\tVERSION\tMINVERSION");
        builder.AppendLine("META\t2\t1");
        builder.AppendLine("*GROUP\tID\tNAME");
        builder.Append("GROUP\t1\t").AppendLine(DefaultGroup);
        builder.AppendLine("*PARAM\tGUID\tNAME\tDATATYPE\tDATACATEGORY\tGROUP\tVISIBLE\tDESCRIPTION\tUSERMODIFIABLE");
        return builder.ToString();
    }

    private static string GroupOf(SharedParameterDefinition definition)
    {
        return string.IsNullOrWhiteSpace(definition.Group) ? DefaultGroup : definition.Group;
    }
}
