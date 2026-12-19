using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.LevelParameter.Core.Definitions;

namespace BimContour.Revit.LevelParameter.Services;

public sealed partial class LevelViewService
{
    /// <summary>
    ///     The per-batch state shared by the row creation: the document, the chosen template (null
    ///     when none), the resolved level parameter, and the view names already taken.
    /// </summary>
    private sealed class CreationContext
    {
        public required Document Document { get; init; }

        public required LevelViewKind Kind { get; init; }

        public required View? Template { get; init; }

        /// <summary>Whether the template drives the V/G filters, so the filter needs a template copy.</summary>
        public required bool ControlsFilters { get; init; }

        /// <summary>Whether the level isolation filter is applied at all; off means template-only views.</summary>
        public required bool ApplyFilter { get; init; }

        public required string ParameterName { get; init; }

        public required CheckViewFilterBuilder.ResolvedFilterParameter? Parameter { get; init; }

        public required string ResolveReason { get; init; }

        public required HashSet<string> ExistingNames { get; init; }
    }
}
