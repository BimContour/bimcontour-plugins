using Autodesk.Revit.Attributes;
using Nice3point.Revit.Toolkit.External;

namespace BimContour.Revit.SmartMarks;

/// <summary>
///     Provides the Revit external command entry point.
/// </summary>
[UsedImplicitly]
[Transaction(TransactionMode.Manual)]
public class StartupCommand : ExternalCommand
{
    /// <inheritdoc />
    public override void Execute()
    {

        Host.GetService<SmartMarksManager>().Run(Application);
    }
}
